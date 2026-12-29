using System.Security.Cryptography;
using System.Text;

namespace Provefast;

public sealed class Git
{
    static readonly string[] BuildExtensions =
        [".cs", ".csproj", ".fs", ".fsproj", ".vb", ".vbproj", ".props", ".targets", ".json", ".resx", ".razor", ".cshtml", ".config"];

    static readonly string[] IgnoredFolders = [".claude/", ".github/", ".vscode/", ".idea/"];

    readonly CancellationToken cancel;

    Git(string root, CancellationToken cancel)
    {
        Root = root;
        this.cancel = cancel;
    }

    public string Root { get; }

    public static async Task<Git?> Find(string directory, CancellationToken cancel = default)
    {
        var result = await Shell.Run("git", ["rev-parse", "--show-toplevel"], directory, cancel: cancel);
        return result.ExitCode == 0 ? new Git(Path.GetFullPath(result.Output.Trim()), cancel) : null;
    }

    public async Task<string> Run(params string[] arguments) => await RunWith(null, arguments);

    async Task<string> RunWith(IReadOnlyDictionary<string, string?>? environment, params string[] arguments)
    {
        var result = await Shell.Run("git", arguments, Root, environment, cancel);
        return result.ExitCode == 0
            ? result.Output.Trim()
            : throw new ProvefastException($"git {string.Join(' ', arguments)} failed: {result.Error.Trim()}", 1);
    }

    async Task<string?> Try(params string[] arguments)
    {
        var result = await Shell.Run("git", arguments, Root, cancel: cancel);
        return result.ExitCode == 0 ? result.Output.Trim() : null;
    }

    public async Task<(string Name, string Commit)> ResolveBase(string? requested)
    {
        if (requested != null)
        {
            if (await Try("rev-parse", "--verify", "--quiet", "--end-of-options", requested + "^{commit}") == null)
                throw new ProvefastException($"The base '{requested}' is not a commit or a branch.");
            return (requested, await MergeBase(requested) ?? throw new ProvefastException($"'{requested}' and HEAD have no common commit."));
        }
        var remote = await Try("symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD");
        foreach (var name in new[] { remote, "origin/main", "origin/master", "main", "master" })
            if (!string.IsNullOrEmpty(name) && await MergeBase(name) is { } commit)
                return (name, commit);
        throw new ProvefastException("Could not find the base branch. Pass it with --base.");
    }

    async Task<string?> MergeBase(string name) => await Try("merge-base", name, "HEAD");

    public async Task<string> SnapshotTree(bool keepObjects)
    {
        var temporary = Directory.CreateTempSubdirectory("provefast-");
        try
        {
            var index = Path.Combine(temporary.FullName, "index");
            var original = Path.GetFullPath(await Run("rev-parse", "--git-path", "index"), Root);
            if (File.Exists(original)) File.Copy(original, index);
            var environment = new Dictionary<string, string?> { ["GIT_INDEX_FILE"] = index };
            if (!keepObjects)
            {
                environment["GIT_OBJECT_DIRECTORY"] = Path.Combine(temporary.FullName, "objects");
                environment["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = Path.GetFullPath(await Run("rev-parse", "--git-path", "objects"), Root);
                Directory.CreateDirectory(environment["GIT_OBJECT_DIRECTORY"]!);
            }
            await RunWith(environment, "-c", "core.safecrlf=false", "add", "-A");
            var tree = await RunWith(environment, "write-tree");
            SnapshotHash = await HashTree(tree, environment);
            return tree;
        }
        finally
        {
            DeleteFolder(temporary.FullName);
        }
    }

    public string? SnapshotHash { get; private set; }

    public async Task<string> SourceHash()
    {
        await SnapshotTree(keepObjects: false);
        return SnapshotHash!;
    }

    public Task<string> SourceHash(string commit) => HashTree(commit, null);

    async Task<string> HashTree(string tree, IReadOnlyDictionary<string, string?>? environment)
    {
        var lines = (await RunWith(environment, "ls-tree", "-r", "-z", "--full-tree", tree)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var relevant = lines.Where(line =>
        {
            var path = line[(line.IndexOf('\t') + 1)..];
            return BuildExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) && !IgnoredFolders.Any(folder => path.StartsWith(folder, StringComparison.Ordinal));
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', relevant))));
    }

    public async Task<string> CommitTree(string tree)
    {
        var identity = new Dictionary<string, string?>
        {
            ["GIT_AUTHOR_NAME"] = "provefast", ["GIT_AUTHOR_EMAIL"] = "provefast@localhost",
            ["GIT_COMMITTER_NAME"] = "provefast", ["GIT_COMMITTER_EMAIL"] = "provefast@localhost",
        };
        return await RunWith(identity, "-c", "commit.gpgsign=false", "commit-tree", tree, "-p", "HEAD", "-m", "provefast snapshot");
    }

    public Task AddWorktree(string directory, string commit) =>
        Run("-c", "core.longpaths=true", "-c", "core.hooksPath=" + Path.Combine(directory, "no-hooks"), "worktree", "add", "--detach", "--force", directory, commit);

    public async Task RemoveWorktree(string directory)
    {
        await Shell.Run("git", ["-c", "core.longpaths=true", "worktree", "remove", "--force", directory], Root, cancel: CancellationToken.None);
        DeleteFolder(directory);
        await Shell.Run("git", ["worktree", "prune"], Root, cancel: CancellationToken.None);
    }

    public async Task<string> RepositoryKey()
    {
        var common = Path.GetFullPath(await Run("rev-parse", "--git-common-dir"), Root);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(common)))[..12];
    }

    public async Task<bool> HasSubmodules() => !string.IsNullOrEmpty(await Try("config", "--file", ".gitmodules", "--list"));

    public static void DeleteFolder(string directory)
    {
        for (var attempt = 0; attempt < 5 && Directory.Exists(directory); attempt++)
        {
            try
            {
                foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
                    if (file.IsReadOnly) file.IsReadOnly = false;
                Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }
}
