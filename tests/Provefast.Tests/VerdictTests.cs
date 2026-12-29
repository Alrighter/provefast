namespace Provefast.Tests;

public class VerdictTests
{
    static IReadOnlyList<Pair> Pairs(int better, int worse, double effect, int benchmarks = 1, double baseBytes = 100, double newBytes = 100) =>
        Enumerable.Range(0, better + worse).Select(i =>
        {
            var factor = i < better ? 1 - effect : 1 + effect;
            Dictionary<string, Sample> Side(double ns, double bytes) => Enumerable.Range(0, benchmarks).ToDictionary(b => $"B{b}", _ => new Sample(ns, bytes));
            return new Pair(Side(1000 + i, baseBytes), Side((1000 + i) * factor, newBytes));
        }).ToArray();

    static BenchmarkVerdict First(IReadOnlyList<Pair> pairs) => Verdicts.Judge(pairs)[0];

    [Theory]
    [InlineData(12, 0, 0.000488)]
    [InlineData(11, 1, 0.00635)]
    [InlineData(10, 2, 0.0386)]
    [InlineData(9, 3, 0.146)]
    [InlineData(6, 6, 1)]
    [InlineData(0, 0, 1)]
    public void Sign_test_is_two_sided(int lower, int higher, double expected)
    {
        Assert.Equal(expected, Verdicts.SignTest(lower, higher), 3);
        Assert.Equal(expected, Verdicts.SignTest(higher, lower), 3);
    }

    [Theory]
    [InlineData(10, 2, 0.1, Outcome.Better)]
    [InlineData(2, 10, 0.1, Outcome.Worse)]
    [InlineData(9, 3, 0.1, Outcome.NotProven)]
    [InlineData(12, 0, 0.02, Outcome.NotProven)]
    public void Time_needs_agreement_and_size(int better, int worse, double effect, Outcome expected) =>
        Assert.Equal(expected, First(Pairs(better, worse, effect)).Time.Outcome);

    [Theory]
    [InlineData(11, 1, Outcome.Better)]
    [InlineData(10, 2, Outcome.NotProven)]
    public void Five_benchmarks_need_eleven_pairs(int better, int worse, Outcome expected) =>
        Assert.All(Verdicts.Judge(Pairs(better, worse, 0.1, benchmarks: 5)), v => Assert.Equal(expected, v.Time.Outcome));

    [Fact]
    public void Pair_count_has_a_default_and_limits()
    {
        Assert.Equal(20, Measurement.PairCount(null));
        Assert.Equal(40, Measurement.PairCount("40"));
        foreach (var wrong in new[] { "11", "101", "-20", "many", "" })
            Assert.Equal(2, Assert.Throws<ProvefastException>(() => Measurement.PairCount(wrong)).ExitCode);
    }

    [Fact]
    public void One_zero_does_not_hide_the_size_of_the_change()
    {
        var pairs = Enumerable.Range(0, 12).Select(i => new Pair(
            new Dictionary<string, Sample> { ["B"] = new(1000, i == 0 ? 0 : 1000) },
            new Dictionary<string, Sample> { ["B"] = new(1000, i == 0 ? 0 : 999) })).ToArray();
        Assert.Equal(Outcome.NoChange, First(pairs).Memory.Outcome);
    }

    [Theory]
    [InlineData(100, 100, Outcome.NoChange)]
    [InlineData(0, 0, Outcome.NoChange)]
    [InlineData(1000, 995, Outcome.NoChange)]
    [InlineData(1000, 900, Outcome.Better)]
    [InlineData(0, 24, Outcome.Worse)]
    [InlineData(24, 0, Outcome.Better)]
    public void Memory_handles_zero_and_small_changes(double before, double after, Outcome expected) =>
        Assert.Equal(expected, First(Pairs(6, 6, 0.1, baseBytes: before, newBytes: after)).Memory.Outcome);
}
