namespace Provefast.Tests;

public class ReceiptTests
{
    static Receipt Receipt(string hash, int attempt, Outcome time, int second)
    {
        var verdict = new BenchmarkVerdict("A|B", new MetricVerdict(2_000_000, 1_000_000, 0.5, 12, 12, 0.0005, time), new MetricVerdict(0, 24, null, 12, 12, 0.0005, Outcome.Worse));
        var side = new Dictionary<string, Sample> { ["A|B"] = new(1, 2) };
        return new Receipt(1, new DateTimeOffset(2026, 12, 30, 1, 2, second, default), hash, "main", new string('c', 40), "Bench/Bench.csproj", "*", attempt, 0.65, "0.1.0", ".NET 10", "Linux", [verdict], [new Pair(side, side)]);
    }

    [Fact]
    public void Keeps_every_attempt_and_reads_the_latest()
    {
        var hash = new string('a', 64);
        var key = "test-" + Guid.NewGuid().ToString("N");
        var store = new ReceiptStore(key);
        try
        {
            Assert.Equal(1, store.NextAttempt(hash, ["A|B"]));
            store.Save(Receipt(hash, 1, Outcome.NotProven, 1));
            store.Save(Receipt(hash, 2, Outcome.Better, 2));
            File.WriteAllText(Path.Combine(Paths.Receipts(key), $"0-{hash}.json"), "broken");

            Assert.Equal(3, store.NextAttempt(hash, ["A|B"]));
            Assert.Equal(1, store.NextAttempt(hash, ["other"]));
            Assert.Empty(store.For(new string('b', 64)));
            Assert.Equal(Outcome.Better, Assert.Single(ReceiptStore.Latest(store.For(hash))).Time.Outcome);
        }
        finally
        {
            Provefast.Git.DeleteFolder(Paths.Receipts(key));
        }
    }

    [Fact]
    public void Markdown_escapes_names_and_shows_the_attempt()
    {
        var text = Report.Markdown(Receipt(new string('a', 64), 3, Outcome.Better, 1));
        Assert.Contains(@"| A\|B | time | 2.0 ms | 1.0 ms | 0.50x | better (12 of 12 pairs) |", text);
        Assert.Contains("| 0 B | 24 B | n/a | WORSE (12 of 12 pairs) |", text);
        Assert.Contains("attempt 3, other CPU load 65% (BUSY)", text);
    }
}
