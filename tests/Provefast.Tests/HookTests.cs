using System.Text.Json;

namespace Provefast.Tests;

public class HookTests
{
    static MetricVerdict Metric(Outcome outcome) => new(100, 50, 0.5, 12, 12, 0.0005, outcome);

    static BenchmarkVerdict Result(Outcome time, Outcome memory = Outcome.NoChange, string name = "B") => new(name, Metric(time), Metric(memory));

    static string Input(SampleRepository repository, string message, bool active = false, string? task = null) => JsonSerializer.Serialize(new
    {
        cwd = repository.Root,
        stop_hook_active = active,
        last_assistant_message = message,
        background_tasks = task == null ? [] : new[] { new { type = "shell", command = task } },
    });

    [Fact]
    public async Task Blocks_a_claim_about_unmeasured_code_once()
    {
        using var repository = new SampleRepository();
        Assert.Null(await StopHook.Decide(Input(repository, "It is 2x faster."), default));

        repository.Write("Lib/New.cs", "class New;");
        var status = repository.Git("status", "--porcelain");
        var decision = JsonDocument.Parse((await StopHook.Decide(Input(repository, "It is 2x faster."), default))!).RootElement;
        Assert.Equal("block", decision.GetProperty("decision").GetString());
        Assert.Contains("provefast run", decision.GetProperty("reason").GetString());
        Assert.Equal(status, repository.Git("status", "--porcelain"));

        Assert.Null(await StopHook.Decide(Input(repository, "It is 2x faster.", active: true), default));
        Assert.Null(await StopHook.Decide(Input(repository, "It is 2x faster.", task: "provefast run --base main"), default));
        Assert.Null(await StopHook.Decide(Input(repository, "Renamed a method."), default));
    }

    [Fact]
    public async Task Other_languages_are_not_its_business()
    {
        using var repository = new SampleRepository();
        repository.Write("package.json", "{}");
        repository.Write("page.js", "1");
        Assert.Null(await StopHook.Decide(Input(repository, "The page now loads 2x faster."), default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"last_assistant_message\":5}")]
    [InlineData("{\"cwd\":\"Z:/missing\",\"last_assistant_message\":\"It is faster.\"}")]
    public async Task Broken_input_never_blocks(string input) => Assert.Null(await StopHook.Run(input));

    [Fact]
    public void Matching_results_pass_and_others_block()
    {
        var time = new Claim(true, false);
        var memory = new Claim(false, true);
        Assert.Null(StopHook.Reason(time, [Result(Outcome.Better), Result(Outcome.NotProven)]));
        Assert.Contains("No speed improvement was proven", StopHook.Reason(time, [Result(Outcome.NotProven, Outcome.Better)]));
        Assert.Contains("name both", StopHook.Reason(time, [Result(Outcome.Better), Result(Outcome.Worse)]));
        Assert.Null(StopHook.Reason(memory, [Result(Outcome.NotProven, Outcome.Better)]));
        Assert.Contains("No memory improvement was proven", StopHook.Reason(new Claim(true, true), [Result(Outcome.Better)]));
    }
}
