namespace Provefast;

public sealed record Sample(double Nanoseconds, double Bytes);

public sealed record Pair(IReadOnlyDictionary<string, Sample> Base, IReadOnlyDictionary<string, Sample> Candidate);

public enum Outcome { NotProven, NoChange, Better, Worse }

public sealed record MetricVerdict(double Base, double Candidate, double? Ratio, int Agreeing, int Pairs, double P, Outcome Outcome);

public sealed record BenchmarkVerdict(string Name, MetricVerdict Time, MetricVerdict Memory);

public static class Verdicts
{
    public const double Alpha = 0.05;
    public const double MinimumTimeEffect = 0.03;
    public const double MinimumMemoryEffect = 0.01;

    public static IReadOnlyList<BenchmarkVerdict> Judge(IReadOnlyList<Pair> pairs)
    {
        var names = pairs[0].Base.Keys.Order(StringComparer.Ordinal).ToArray();
        var time = JudgeMetric(names, pairs, s => s.Nanoseconds, MinimumTimeEffect, Outcome.NotProven);
        var memory = JudgeMetric(names, pairs, s => s.Bytes, MinimumMemoryEffect, Outcome.NoChange);
        return names.Select((name, i) => new BenchmarkVerdict(name, time[i], memory[i])).ToArray();
    }

    static MetricVerdict[] JudgeMetric(string[] names, IReadOnlyList<Pair> pairs, Func<Sample, double> metric, double minimumEffect, Outcome smallEffect)
    {
        var raw = names.Select(name => Measure(pairs.Select(p => (metric(p.Base[name]), metric(p.Candidate[name]))).ToArray())).ToArray();
        var significant = Holm(raw.Select(r => r.P).ToArray());
        return raw.Select((r, i) =>
        {
            var effect = r.Ratio is { } ratio ? Math.Abs(ratio - 1) : r.Candidate == r.Base ? 0 : double.PositiveInfinity;
            var outcome = effect < minimumEffect ? smallEffect
                : !significant[i] ? Outcome.NotProven
                : (r.Ratio ?? (r.Candidate < r.Base ? 0 : 2)) < 1 ? Outcome.Better : Outcome.Worse;
            return r with { Outcome = outcome };
        }).ToArray();
    }

    static MetricVerdict Measure((double Base, double Candidate)[] values)
    {
        var lower = values.Count(v => v.Candidate < v.Base);
        var higher = values.Count(v => v.Candidate > v.Base);
        var ratios = values.Where(v => v.Base > 0).Select(v => v.Candidate / v.Base).ToArray();
        var before = Median(values.Select(v => v.Base));
        var after = Median(values.Select(v => v.Candidate));
        double? ratio = ratios.Length == values.Length ? Median(ratios) : before > 0 ? after / before : null;
        return new MetricVerdict(before, after, ratio, Math.Max(lower, higher), values.Length, SignTest(lower, higher), Outcome.NotProven);
    }

    public static double SignTest(int lower, int higher)
    {
        var n = lower + higher;
        if (n == 0) return 1;
        double tail = 0, combinations = 1;
        for (var i = 0; i <= Math.Min(lower, higher); i++)
        {
            tail += combinations;
            combinations = combinations * (n - i) / (i + 1);
        }
        return Math.Min(1, 2 * tail / Math.Pow(2, n));
    }

    public static bool[] Holm(IReadOnlyList<double> p)
    {
        var result = new bool[p.Count];
        var order = Enumerable.Range(0, p.Count).OrderBy(i => p[i]).ToArray();
        for (var rank = 0; rank < order.Length && p[order[rank]] < Alpha / (order.Length - rank); rank++)
            result[order[rank]] = true;
        return result;
    }

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
