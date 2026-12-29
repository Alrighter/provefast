using System.Text;

namespace Provefast;

public static class Report
{
    public const string Reminder = "Speed measured, correctness not: run your tests.";

    public static string Text(Receipt receipt)
    {
        var text = new StringBuilder();
        foreach (var benchmark in receipt.Benchmarks)
        {
            text.AppendLine(benchmark.Name);
            text.AppendLine($"  time    {Line(benchmark.Time, Time)}");
            text.AppendLine($"  memory  {Line(benchmark.Memory, Memory)}");
        }
        text.AppendLine($"{Conditions(receipt)}.");
        text.AppendLine(Reminder);
        text.Append($"Receipt {receipt.Id}, base {receipt.BaseName} ({receipt.BaseCommit[..8]})");
        return text.ToString();
    }

    public static string Markdown(Receipt receipt)
    {
        var text = new StringBuilder();
        text.AppendLine("| Benchmark | Metric | Base | This change | Ratio | Verdict |");
        text.AppendLine("|---|---|---:|---:|---:|---|");
        foreach (var benchmark in receipt.Benchmarks)
        {
            var name = benchmark.Name.Replace("|", "\\|");
            text.AppendLine(Row(name, "time", benchmark.Time, Time));
            text.AppendLine(Row(name, "memory", benchmark.Memory, Memory));
        }
        text.AppendLine();
        text.Append($"{Conditions(receipt)}. Base: `{receipt.BaseCommit[..8]}`. {receipt.Runtime}, {receipt.OperatingSystem}. Measured with [provefast](https://github.com/Alrighter/provefast) {receipt.ToolVersion}.");
        return text.ToString();
    }

    public static string Summary(IEnumerable<BenchmarkVerdict> benchmarks) =>
        string.Join('\n', benchmarks.Select(b => $"{b.Name}: time {Line(b.Time, Time)}; memory {Line(b.Memory, Memory)}"));

    static string Row(string name, string metric, MetricVerdict verdict, Func<double, string> unit) =>
        $"| {name} | {metric} | {unit(verdict.Base)} | {unit(verdict.Candidate)} | {Ratio(verdict)} | {Words(verdict)} |";

    static string Line(MetricVerdict verdict, Func<double, string> unit) =>
        $"{unit(verdict.Base)} -> {unit(verdict.Candidate)}  {Ratio(verdict)}  {Words(verdict)}";

    static string Ratio(MetricVerdict verdict) => verdict.Ratio is { } ratio ? $"{ratio:0.00}x" : "n/a";

    static string Words(MetricVerdict verdict) => verdict.Outcome switch
    {
        Outcome.NoChange => "no change",
        Outcome.NotProven => $"not proven ({verdict.Agreeing} of {verdict.Pairs} pairs agree)",
        Outcome.Better => $"better ({verdict.Agreeing} of {verdict.Pairs} pairs)",
        _ => $"WORSE ({verdict.Agreeing} of {verdict.Pairs} pairs)",
    };

    static string Conditions(Receipt receipt)
    {
        var text = $"{receipt.Pairs.Count} alternating pairs, attempt {receipt.Attempt}";
        if (receipt.CpuLoad is not { } load) return text;
        return $"{text}, other CPU load {load:P0}".Replace(" %", "%") + (load > 0.5 ? " (BUSY)" : "");
    }

    static string Time(double nanoseconds) => nanoseconds switch
    {
        < 1_000 => $"{nanoseconds:0.0} ns",
        < 1_000_000 => $"{nanoseconds / 1_000:0.0} us",
        < 1_000_000_000 => $"{nanoseconds / 1_000_000:0.0} ms",
        _ => $"{nanoseconds / 1_000_000_000:0.00} s",
    };

    static string Memory(double bytes) => bytes switch
    {
        < 1024 => $"{bytes:0} B",
        < 1024 * 1024 => $"{bytes / 1024:0.0} KB",
        _ => $"{bytes / 1024 / 1024:0.0} MB",
    };
}
