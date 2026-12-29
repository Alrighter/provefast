using System.Text.Json;
using System.Text.RegularExpressions;

namespace Provefast;

public sealed partial class Workspace : IAsyncDisposable
{
    const string RunnerFolder = ".provefast-runner";
    const string Marker = "##provefast ";

    readonly Git git;
    readonly string folder;
    readonly string assembly;
    readonly CancellationToken cancel;

    Workspace(Git git, string folder, string assembly, CancellationToken cancel)
    {
        this.git = git;
        this.folder = folder;
        this.assembly = assembly;
        this.cancel = cancel;
    }

    string Side(bool candidate) => Path.Combine(folder, candidate ? "new" : "old");

    public static async Task<Workspace> Create(Git git, string project, string? framework, string baseCommit, string candidateTree, Action<string> progress, CancellationToken cancel)
    {
        var relativeProject = Path.GetRelativePath(git.Root, project);
        var relativeFolder = Path.GetDirectoryName(relativeProject)!;
        CheckLocation(relativeProject, relativeFolder);

        await RemoveOld(git);
        var folder = Path.Combine(Paths.Work, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var candidate = Path.Combine(folder, "new");
        var original = Path.Combine(folder, "old");
        try
        {
            await git.AddWorktree(candidate, await git.CommitTree(candidateTree));
            await git.AddWorktree(original, baseCommit);
            if (!File.Exists(Path.Combine(candidate, relativeProject)))
                throw new ProvefastException($"{relativeProject} is ignored by git, so it cannot be measured.");

            CheckFolder(candidate, original, relativeFolder);
            var (assembly, target) = await ReadProject(Path.Combine(candidate, relativeProject), framework, cancel);
            Git.DeleteFolder(Path.Combine(original, relativeFolder));
            CopyFolder(Path.Combine(candidate, relativeFolder), Path.Combine(original, relativeFolder));

            progress("Building your working copy");
            if (await Build(candidate, relativeProject, target, cancel) is { } own)
                throw new ProvefastException($"Your working copy does not build with this benchmark:\n{own}", 3);
            progress("Building the base");
            if (await Build(original, relativeProject, target, cancel) is { } error)
                throw new ProvefastException($"Cannot compare: the base does not build with this benchmark. Call only code that exists on both sides.\n{error}", 3);
            return new Workspace(git, folder, assembly, cancel);
        }
        catch
        {
            await Remove(git, folder);
            throw;
        }
    }

    static void CheckLocation(string relativeProject, string relativeFolder)
    {
        if (relativeProject.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relativeProject))
            throw new ProvefastException("The benchmark project is outside this repository.");
        if (relativeFolder.Length == 0)
            throw new ProvefastException("The benchmark project is at the repository root. Move it to its own folder: that folder is copied to the base.");
    }

    static void CheckFolder(string candidate, string original, string relativeFolder)
    {
        foreach (var side in new[] { candidate, original })
        {
            var path = side;
            foreach (var part in relativeFolder.Split(Path.DirectorySeparatorChar))
            {
                path = Path.Combine(path, part);
                if (new DirectoryInfo(path).LinkTarget != null) throw new ProvefastException($"{relativeFolder} is behind a symbolic link, provefast does not follow links.");
            }
        }
        var entries = new DirectoryInfo(Path.Combine(candidate, relativeFolder)).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).ToArray();
        var all = new DirectoryInfo(Path.Combine(candidate, relativeFolder)).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).Concat(entries);
        if (all.Any(entry => entry.LinkTarget != null)) throw new ProvefastException($"{relativeFolder} holds a symbolic link, provefast does not follow links.");
        if (entries.Count(entry => entry.Extension.EndsWith("proj", StringComparison.OrdinalIgnoreCase)) > 1)
            throw new ProvefastException($"The folder {relativeFolder} holds more than one project. The benchmark project needs its own folder: that folder is copied to the base.");
    }

    static async Task<(string Assembly, string Framework)> ReadProject(string project, string? framework, CancellationToken cancel)
    {
        var result = await Shell.Run("dotnet",
            ["msbuild", project, "-getProperty:AssemblyName", "-getProperty:TargetFramework", "-getProperty:TargetFrameworks", "-getItem:ProjectReference"],
            Path.GetDirectoryName(project)!, cancel: cancel);
        if (result.ExitCode != 0) throw new ProvefastException($"Could not read the benchmark project:\n{FirstErrors(result)}");
        using var json = JsonDocument.Parse(result.Output[result.Output.IndexOf('{')..]);
        var properties = json.RootElement.GetProperty("Properties");
        if (json.RootElement.GetProperty("Items").GetProperty("ProjectReference").GetArrayLength() == 0)
            throw new ProvefastException("The benchmark project references no other project, so both sides would run the same code. Put the measured code into its own project.");

        var frameworks = $"{properties.GetProperty("TargetFramework")};{properties.GetProperty("TargetFrameworks")}".Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var target = framework ?? frameworks
            .Where(f => ModernFramework().IsMatch(f))
            .OrderByDescending(f => int.Parse(ModernFramework().Match(f).Groups[1].Value))
            .FirstOrDefault();
        if (target == null) throw new ProvefastException($"The benchmark project targets {string.Join(", ", frameworks)}. provefast needs .NET 8 or later.");
        return (properties.GetProperty("AssemblyName").GetString()!, target);
    }

    static async Task<string?> Build(string side, string relativeProject, string framework, CancellationToken cancel)
    {
        var runner = Path.Combine(side, RunnerFolder);
        Directory.CreateDirectory(runner);
        await File.WriteAllTextAsync(Path.Combine(runner, "Directory.Build.props"), "<Project />", cancel);
        await File.WriteAllTextAsync(Path.Combine(runner, "Directory.Build.targets"), "<Project />", cancel);
        await File.WriteAllTextAsync(Path.Combine(runner, ".editorconfig"), "root = true\n", cancel);
        await File.WriteAllTextAsync(Path.Combine(runner, "Program.cs"), RunnerSource(), cancel);
        await File.WriteAllTextAsync(Path.Combine(runner, "provefast-runner.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{System.Security.SecurityElement.Escape(framework)}</TargetFramework>
                <OutDir>out/</OutDir>
                <UseAppHost>false</UseAppHost>
                <Optimize>true</Optimize>
                <NuGetAudit>false</NuGetAudit>
                <ValidateExecutableReferencesMatchSelfContained>false</ValidateExecutableReferencesMatchSelfContained>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{System.Security.SecurityElement.Escape(Path.Combine(side, relativeProject))}" />
              </ItemGroup>
            </Project>
            """, cancel);
        var environment = new Dictionary<string, string?> { ["DOTNET_CLI_UI_LANGUAGE"] = "en", ["MSBUILDDISABLENODEREUSE"] = "1" };
        var result = await Shell.Run("dotnet", ["build", "provefast-runner.csproj", "-c", "Release", "--nologo", "-v", "quiet"], runner, environment, cancel);
        return result.ExitCode == 0 ? null : FirstErrors(result);
    }

    static string RunnerSource()
    {
        using var stream = typeof(Workspace).Assembly.GetManifestResourceStream("Runner.cs")!;
        return new StreamReader(stream).ReadToEnd();
    }

    static string FirstErrors(ShellResult result)
    {
        var lines = (result.Output + "\n" + result.Error).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var errors = lines.Where(line => line.Contains("error", StringComparison.OrdinalIgnoreCase)).Distinct().Take(3).ToArray();
        return string.Join('\n', errors.Length > 0 ? errors : lines.TakeLast(5));
    }

    public string Runtime { get; private set; } = "";

    public async Task<IReadOnlyList<string>> List(string filter)
    {
        var lines = await Execute(candidate: true, "list", filter);
        Runtime = lines.Select(e => e.TryGetProperty("runtime", out var runtime) ? runtime.GetString() : null).FirstOrDefault(r => r != null) ?? "";
        return lines.Where(e => e.TryGetProperty("name", out _)).Select(e => e.GetProperty("name").GetString()!).ToArray();
    }

    public static IReadOnlyList<string> SettingsAbove(string root)
    {
        string[] names = ["global.json", "nuget.config", "NuGet.Config", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];
        var found = new List<string>();
        for (var folder = Directory.GetParent(root); folder != null; folder = folder.Parent)
            found.AddRange(names.Select(name => Path.Combine(folder.FullName, name)).Where(File.Exists));
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<IReadOnlyDictionary<string, Sample>> Measure(bool candidate, string filter) =>
        (await Execute(candidate, "run", filter)).ToDictionary(
            e => e.GetProperty("name").GetString()!,
            e => new Sample(e.GetProperty("ns").GetDouble(), e.GetProperty("bytes").GetDouble()));

    async Task<IReadOnlyList<JsonElement>> Execute(bool candidate, string mode, string filter)
    {
        var output = Path.Combine(Side(candidate), RunnerFolder, "out");
        var environment = new Dictionary<string, string?> { ["DOTNET_TC_CallCountingDelayMs"] = "0" };
        var result = await Shell.Run("dotnet", ["provefast-runner.dll", mode, assembly, filter, Path.Combine(folder, "artifacts")], output, environment, cancel);
        if (result.ExitCode != 0)
        {
            var text = (result.Error.Trim().Length > 0 ? result.Error : result.Output).Split('\n', StringSplitOptions.TrimEntries);
            var start = Array.FindIndex(text, line => line.Contains("Exception", StringComparison.Ordinal));
            throw new ProvefastException($"The benchmark failed on {(candidate ? "your working copy" : "the base")}:\n{string.Join('\n', text.Skip(Math.Max(start, 0)).Take(6))}", 3);
        }
        return result.Output.Split('\n')
            .Where(line => line.StartsWith(Marker, StringComparison.Ordinal))
            .Select(line => JsonDocument.Parse(line[Marker.Length..]).RootElement)
            .ToArray();
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        foreach (var directory in Directory.EnumerateDirectories(from))
            CopyFolder(directory, Path.Combine(to, Path.GetFileName(directory)));
    }

    static async Task RemoveOld(Git git)
    {
        if (!Directory.Exists(Paths.Work)) return;
        foreach (var directory in new DirectoryInfo(Paths.Work).EnumerateDirectories().Where(d => WorkFolder().IsMatch(d.Name) && d.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)))
            await Remove(git, directory.FullName);
    }

    static async Task Remove(Git git, string folder)
    {
        foreach (var side in new[] { "new", "old" }) await git.RemoveWorktree(Path.Combine(folder, side));
        Git.DeleteFolder(folder);
    }

    public async ValueTask DisposeAsync() => await Remove(git, folder);

    [GeneratedRegex("^[0-9a-f]{8}$")]
    private static partial Regex WorkFolder();

    [GeneratedRegex(@"^net([1-9]\d*)\.0")]
    private static partial Regex ModernFramework();
}
