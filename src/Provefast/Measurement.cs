namespace Provefast;

public sealed record MeasurementResult(IReadOnlyList<BenchmarkVerdict> Verdicts, IReadOnlyList<Pair> Pairs, double? CpuLoad);

public static class Measurement
{
    public const int JudgedPairs = 12;
    public const int MaximumBenchmarks = 5;

    public static async Task<MeasurementResult> Run(Workspace workspace, string filter, Action<string> progress, CancellationToken cancel)
    {
        var names = await workspace.List(filter);
        if (names.Count == 0) throw new ProvefastException($"No benchmark matches '{filter}'. The filter is matched against Namespace.Class.Method.");
        if (names.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1) is { } same)
            throw new ProvefastException($"Several benchmark cases are named '{same.Key}'. Give their parameters different ToString() results.");
        if (names.Count > MaximumBenchmarks)
            throw new ProvefastException($"{names.Count} benchmarks match, the limit is {MaximumBenchmarks}. Narrow --filter:\n{string.Join('\n', names.Take(20))}");

        var pairs = new List<Pair>();
        var loads = new List<double>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i <= JudgedPairs; i++)
        {
            if (await Cpu.Load(300, cancel) is { } load) loads.Add(load);
            var candidateFirst = i % 2 == 1;
            var first = await workspace.Measure(candidateFirst, filter);
            var second = await workspace.Measure(!candidateFirst, filter);
            var pair = candidateFirst ? new Pair(second, first) : new Pair(first, second);
            if (!names.ToHashSet().SetEquals(pair.Base.Keys) || !names.ToHashSet().SetEquals(pair.Candidate.Keys))
                throw new ProvefastException("The two sides ran different benchmarks, so they cannot be compared.", 3);
            if (i == 0)
            {
                progress($"{names.Count} benchmark(s), {JudgedPairs} pairs, about {Math.Ceiling(clock.Elapsed.TotalMinutes * JudgedPairs)} min");
                continue;
            }
            pairs.Add(pair);
            if (i % 4 == 0) progress($"{i} of {JudgedPairs} pairs");
        }
        return new MeasurementResult(Verdicts.Judge(pairs), pairs, loads.Count > 0 ? Verdicts.Median(loads) : null);
    }
}
