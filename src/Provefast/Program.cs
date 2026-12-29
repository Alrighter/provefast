using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Provefast;

Console.OutputEncoding = new UTF8Encoding(false);
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
using var termination = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal => { signal.Cancel = true; cancel.Cancel(); });

try
{
    return args switch
    {
        ["run", .. var rest] => await RunCommand(Options.Parse(rest, ["base", "project", "filter", "framework", "pairs"], ["json", "markdown"])),
        ["show", .. var rest] => await ShowCommand(Options.Parse(rest, [], ["json", "markdown"])),
        ["hook", "stop"] => await HookCommand(),
        ["--version"] => Print(Version()),
        [] or ["--help"] or ["-h"] or ["help"] => Print(Help.Text),
        _ => throw new ProvefastException($"Unknown command '{args[0]}'. See provefast --help."),
    };
}
catch (ProvefastException e)
{
    Console.Error.WriteLine(e.Message);
    return e.ExitCode;
}
catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"{e.Message} provefast needs git and the .NET SDK on the PATH, and a writable folder {Paths.Home}.");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Stopped, nothing was recorded.");
    return 1;
}

async Task<int> RunCommand(Options options)
{
    var pairs = Measurement.PairCount(options["pairs"]);
    var git = await FindGit();
    var filter = options["filter"] ?? "*";
    var project = await FindProject(git, options["project"]);
    var (baseName, baseCommit) = await git.ResolveBase(options["base"]);
    if (await git.HasSubmodules()) Progress("Note: submodules are not part of the comparison.");
    if (Workspace.SettingsAbove(git.Root) is { Count: > 0 } settings) Progress($"Note: these files above the repository are not used: {string.Join(", ", settings)}");
    var tree = await git.SnapshotTree(keepObjects: true);
    var hash = git.Snapshot!.Hash;
    if (hash == (await git.SourceOf(baseCommit)).Hash) throw new ProvefastException($"No .NET change against {baseName} ({baseCommit[..8]}), nothing to compare.");

    MeasurementResult result;
    string runtime;
    await using (var workspace = await Workspace.Create(git, project, options["framework"], baseCommit, tree, Progress, cancel.Token))
    {
        result = await Measurement.Run(workspace, filter, pairs, Progress, cancel.Token);
        runtime = workspace.Runtime;
    }

    var store = new ReceiptStore(await git.RepositoryKey());
    var receipt = new Receipt(1, DateTimeOffset.UtcNow, hash, baseName, baseCommit,
        Path.GetRelativePath(git.Root, project).Replace('\\', '/'), filter,
        store.NextAttempt(hash, result.Verdicts.Select(v => v.Name)), result.CpuLoad, Version(),
        runtime, $"{RuntimeInformation.OSDescription.Trim()} {RuntimeInformation.OSArchitecture}",
        result.Verdicts, result.Pairs);
    store.Save(receipt);
    if ((await git.CurrentSource()).Hash != hash) Progress("Note: the code changed during the measurement, so this receipt covers the older version.");
    return Print(Format(receipt, options));
}

async Task<int> ShowCommand(Options options)
{
    var git = await FindGit();
    var receipts = new ReceiptStore(await git.RepositoryKey()).For((await git.CurrentSource()).Hash);
    return receipts.Count > 0
        ? Print(Format(receipts[^1], options))
        : throw new ProvefastException("The current code has no measurement. Start one with provefast run.");
}

async Task<int> HookCommand()
{
    using var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
    if (await StopHook.Run(await reader.ReadToEndAsync()) is { } decision) Console.WriteLine(decision);
    return 0;
}

static string Format(Receipt receipt, Options options) =>
    options.Has("json") ? JsonSerializer.Serialize(receipt, ReceiptStore.Json)
    : options.Has("markdown") ? Report.Markdown(receipt)
    : Report.Text(receipt);

async Task<Git> FindGit() =>
    await Git.Find(Environment.CurrentDirectory, cancel.Token) ?? throw new ProvefastException("This folder is not in a git repository.");

static async Task<string> FindProject(Git git, string? requested)
{
    if (requested != null)
    {
        var path = Path.GetFullPath(requested);
        if (Directory.Exists(path)) path = Directory.EnumerateFiles(path, "*.*proj").FirstOrDefault() ?? path;
        return File.Exists(path) ? path : throw new ProvefastException($"Project {requested} does not exist.");
    }
    var files = (await git.Run("ls-files", "-z", "--cached", "--others", "--exclude-standard", "*.csproj")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    var projects = files.Select(f => Path.GetFullPath(f, git.Root)).Where(f => File.Exists(f) && File.ReadAllText(f).Contains("\"BenchmarkDotNet\"", StringComparison.OrdinalIgnoreCase)).ToArray();
    return projects.Length switch
    {
        1 => projects[0],
        0 => throw new ProvefastException("No project with BenchmarkDotNet found. Create one or pass --project."),
        _ => throw new ProvefastException("Several projects use BenchmarkDotNet, pass one with --project:\n" + string.Join('\n', projects.Select(p => Path.GetRelativePath(git.Root, p)))),
    };
}

static string Version() => typeof(Git).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

static void Progress(string text) => Console.Error.WriteLine(text);

static int Print(string text)
{
    Console.WriteLine(text);
    return 0;
}
