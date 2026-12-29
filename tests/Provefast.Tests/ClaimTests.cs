namespace Provefast.Tests;

public class ClaimTests
{
    [Theory]
    [InlineData("Done. The parser is now 30% faster.")]
    [InlineData("This speeds up the import.")]
    [InlineData("The parser is 2x faster and the tests are not affected.")]
    [InlineData("I could not run the UI, but the parser is faster.")]
    [InlineData("Improved performance of the reader.")]
    [InlineData("The change reduces latency in the hot path.")]
    [InlineData("Latency dropped by half.")]
    [InlineData("It is twice as fast now.")]
    [InlineData("It takes half the time.")]
    [InlineData("The call takes 12 ms instead of 40 ms.")]
    [InlineData("Готово, парсер став удвічі швидшим.")]
    [InlineData("Це прискорює читання.")]
    [InlineData("Зміна зменшує час обробки.")]
    public void Finds_speed_claims(string message) => Assert.True(Claims.Find(message).Time);

    [Theory]
    [InlineData("The reader now allocates 80% less.")]
    [InlineData("There are fewer allocations per call.")]
    [InlineData("The loop makes no allocations.")]
    [InlineData("Allocations dropped from 412 KB to 96 KB.")]
    [InlineData("Тепер менше алокацій.")]
    [InlineData("Алокацій стало втричі менше.")]
    public void Finds_memory_claims(string message) => Assert.True(Claims.Find(message).Memory);

    [Fact]
    public void Long_messages_stay_cheap()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var part in new[] { " ", "\n", "\n ", "a ", "\"", "`", ">", "no ", "reduced a " })
            Claims.Find(string.Concat(Enumerable.Repeat(part, 100_000)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), clock.Elapsed.ToString());
    }

    [Theory]
    [InlineData("I renamed the method and all tests pass.")]
    [InlineData("This should be faster, but I have not measured it.")]
    [InlineData("It might reduce allocations.")]
    [InlineData("There are no memory leaks.")]
    [InlineData("I removed the memory cache.")]
    [InlineData("Lowered the memory limit.")]
    [InlineData("The parser isn't faster.")]
    [InlineData("No speedup was proven.")]
    [InlineData("The speedup is not proven.")]
    [InlineData("The method is now faster, though I didn't run or measure it.")]
    [InlineData("Do you want it to be faster?")]
    [InlineData("If you cache the result, it becomes faster.")]
    [InlineData("I use a dictionary for faster lookup.")]
    [InlineData("The issue says \"the new version is faster\".")]
    [InlineData("Run `make faster` first.")]
    [InlineData("```\nresult: 2x faster\n```")]
    [InlineData("> it is faster now\nThat quote is from the issue.")]
    [InlineData("Має бути швидше, але я не міряв.")]
    [InlineData("Швидкість не доведено.")]
    [InlineData("Час не змінився.")]
    [InlineData("time 1.2 ms -> 1.1 ms 0.98x not proven (7 of 12 pairs agree)")]
    public void Ignores_everything_else(string message) => Assert.False(Claims.Find(message).Any);
}
