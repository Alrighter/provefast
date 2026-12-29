using System.Security.Cryptography;
using System.Text;

namespace Provefast;

public sealed record Source(string Hash, IReadOnlyList<string> Files);

public sealed class Git
{
    static readonly string[] CodeExtensions =
        [".cs", ".csproj", ".fs", ".fsproj", ".vb", ".vbproj", ".props", ".targets", ".resx", ".razor", ".cshtml", ".xaml"];

    static readonly string[] BuildExtensions =
        [.. CodeExtensions, ".json", ".config", ".sql", ".proto", ".rsp", ".editorconfig"];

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
        (string Name, string Commit, int Distance)? nearest = null;
        foreach (var name in new[] { remote, "origin/main", "origin/master", "upstream/main", "upstream/master" })
            if (!string.IsNullOrEmpty(name) && await MergeBase(name) is { } commit)
            {
                var distance = int.Parse(await Run("rev-list", "--count", $"{commit}..HEAD"));
                if (nearest == null || distance < nearest.Value.Distance) nearest = (name, commit, distance);
            }
        if (nearest is { } found) return (found.Name, found.Commit);
        foreach (var name in new[] { "main", "master" })
            if (await MergeBase(name) is { } commit)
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
            Snapshot = await ReadSource(tree, environment);
            return tree;
        }
        finally
        {
            DeleteFolder(temporary.FullName);
        }
    }

    public Source? Snapshot { get; private set; }

    public async Task<Source> CurrentSource()
    {
        await SnapshotTree(keepObjects: false);
        return Snapshot!;
    }

    public Task<Source> SourceOf(string commit) => ReadSource(commit, null);

    async Task<Source> ReadSource(string tree, IReadOnlyDictionary<string, string?>? environment)
    {
        var lines = (await RunWith(environment, "ls-tree", "-r", "-z", "--full-tree", tree)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var relevant = lines.Where(line =>
        {
            var path = PathOf(line);
            return BuildExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()) && !IgnoredFolders.Any(folder => path.StartsWith(folder, StringComparison.Ordinal));
        }).ToArray();
        return new Source(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', relevant)))), relevant);
    }

    static string PathOf(string line) => line[(line.IndexOf('\t') + 1)..];

    public static bool CodeDiffers(Source one, Source other) =>
        one.Files.Except(other.Files).Concat(other.Files.Except(one.Files))
            .Any(line => CodeExtensions.Contains(Path.GetExtension(PathOf(line)).ToLowerInvariant()));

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
        await Shell.Run("git", ["-c", "core.longpaths=true", "worktree", "remove", "--force", "--force", directory], Root, cancel: CancellationToken.None);
        DeleteFolder(directory);
    }

    public async Task<string> RepositoryKey()
    {
        var common = Path.GetFullPath(await Run("rev-parse", "--git-common-dir"), Root);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(common)))[..12];
    }

    public async Task<bool> HasSubmodules() => !string.IsNullOrEmpty(await Try("config", "--file", ".gitmodules", "--list"));

    static void ClearReadOnly(DirectoryInfo directory)
    {
        if (directory.LinkTarget != null) return;
        foreach (var file in directory.EnumerateFiles())
            if (file.LinkTarget == null && file.IsReadOnly) file.IsReadOnly = false;
        foreach (var child in directory.EnumerateDirectories()) ClearReadOnly(child);
    }

    public static void DeleteFolder(string directory)
    {
        for (var attempt = 0; attempt < 5 && Directory.Exists(directory); attempt++)
        {
            try
            {
                ClearReadOnly(new DirectoryInfo(directory));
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
