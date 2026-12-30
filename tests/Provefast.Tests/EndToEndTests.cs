using System.Text.Json;

namespace Provefast.Tests;

[Trait("Category", "EndToEnd")]
public class RefusalTests
{
    static async Task Refuses(SampleRepository repository, int exitCode, string message, params string[] arguments)
    {
        var status = repository.Git("status", "--porcelain");
        var result = await repository.Tool(["run", .. arguments]);
        Assert.True(result.ExitCode == exitCode, result.Output + result.Error);
        Assert.Contains(message, result.Error);
        Assert.Equal(status, repository.Git("status", "--porcelain"));
        Assert.Single(repository.Git("worktree", "list").Trim().Split('\n'));
        Assert.False(Directory.Exists(Path.Combine(repository.Home, "receipts")));
    }

    [Fact]
    public async Task Nothing_changed()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark();
        repository.Commit();
        await Refuses(repository, 2, "nothing to compare");
    }

    [Fact]
    public async Task Measured_code_inside_the_benchmark_project()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark(reference: "");
        await Refuses(repository, 2, "references no other project");
    }

    [Fact]
    public async Task Project_at_the_root()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark(folder: ".");
        await Refuses(repository, 2, "at the repository root");
    }

    [Fact]
    public async Task Base_without_the_called_method()
    {
        using var repository = new SampleRepository();
        repository.Write("Lib/Work.cs", SampleRepository.Work(2000, 4096, "public static int Added() => 1;"));
        repository.AddBenchmark("[Benchmark] public int Run() => Lib.Work.Added();");
        await Refuses(repository, 3, "the base does not build with this benchmark");
    }

    [Fact]
    public async Task Failing_benchmark()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark("[Benchmark] public int Run() => throw new System.InvalidOperationException(\"broken on purpose\");");
        await Refuses(repository, 3, "broken on purpose");
    }

    [Fact]
    public async Task Cases_with_the_same_name()
    {
        using var repository = new SampleRepository();
        repository.Write("Lib/New.cs", "class New;");
        repository.AddBenchmark("""
            public class Size { public int N; public override string ToString() => "size"; }
            public System.Collections.Generic.IEnumerable<Size> Sizes => new[] { new Size { N = 1 }, new Size { N = 2 } };
            [ParamsSource(nameof(Sizes))] public Size Value;
            [Benchmark] public int Run() => Lib.Work.Run() + Value.N;
            """);
        await Refuses(repository, 2, "Several benchmark cases are named");
    }

    [Fact]
    public async Task Benchmark_folder_behind_a_link()
    {
        if (OperatingSystem.IsWindows()) return;
        using var repository = new SampleRepository();
        var real = Path.Combine(repository.Home, "real");
        repository.AddBenchmark(folder: "tests/Bench");
        Directory.CreateDirectory(repository.Home);
        Directory.Move(Path.Combine(repository.Root, "tests"), real);
        Directory.CreateSymbolicLink(Path.Combine(repository.Root, "tests"), real);
        repository.Commit();
        repository.Git("rm", "-q", "--cached", "tests");
        File.Delete(Path.Combine(repository.Root, "tests"));
        repository.AddBenchmark(folder: "tests/Bench");
        await Refuses(repository, 2, "behind a symbolic link", "--base", "HEAD");
        Assert.True(File.Exists(Path.Combine(real, "Bench", "Program.cs")));
    }

    [Fact]
    public async Task Filter_without_a_match()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark();
        await Refuses(repository, 2, "No benchmark matches", "--filter", "*Missing*");
    }
}

[CollectionDefinition("Measurements", DisableParallelization = true)]
public class Measurements;

[Trait("Category", "EndToEnd")]
[Collection("Measurements")]
public class SlowerWithFewerAllocationsTest
{
    [Fact]
    public async Task Gets_both_verdicts_a_receipt_and_an_honest_hook()
    {
        using var repository = new SampleRepository();
        repository.Write("Lib/Work.cs", SampleRepository.Work(rounds: 6000, buffer: 1024));
        repository.AddBenchmark("""
            [GlobalSetup] public void Setup() => System.Console.WriteLine("noise");
            [Benchmark] public int Run() => Lib.Work.Run();
            """);
        var status = repository.Git("status", "--porcelain");

        var run = await repository.Tool("run", "--json", "--pairs", "12");
        Assert.True(run.ExitCode == 0, run.Error);
        var receipt = JsonSerializer.Deserialize<Receipt>(run.Output, ReceiptStore.Json)!;
        var verdict = Assert.Single(receipt.Benchmarks);
        Assert.Equal("WorkBench.Run", verdict.Name);
        Assert.True(verdict.Time.Outcome == Outcome.Worse, run.Output);
        Assert.True(verdict.Memory.Outcome == Outcome.Better, run.Output);
        Assert.Equal(12, receipt.Pairs.Count);
        Assert.Equal(status, repository.Git("status", "--porcelain"));
        Assert.Single(repository.Git("worktree", "list").Trim().Split('\n'));

        Assert.Contains("attempt 1", (await repository.Tool("show")).Output);
        repository.Write("Lib/Work.cs", SampleRepository.Work(1, 1));
        Assert.Equal(2, (await repository.Tool("show")).ExitCode);
    }
}

[Trait("Category", "EndToEnd")]
[Collection("Measurements")]
public class SameCodeTest
{
    [Fact]
    public async Task Is_never_called_an_allocation_change()
    {
        using var repository = new SampleRepository();
        repository.AddBenchmark("""
            [GlobalSetup] public void Setup() => System.Console.SetOut(System.IO.TextWriter.Null);
            [Benchmark] public int Run() => Lib.Work.Run();
            """);
        var run = await repository.Tool("run", "--json", "--pairs", "12");
        Assert.True(run.ExitCode == 0, run.Error);
        var receipt = JsonSerializer.Deserialize<Receipt>(run.Output, ReceiptStore.Json)!;
        Assert.StartsWith(".NET 10", receipt.Runtime);
        var verdict = Assert.Single(receipt.Benchmarks);
        Assert.Equal(Outcome.NoChange, verdict.Memory.Outcome);
    }
}
