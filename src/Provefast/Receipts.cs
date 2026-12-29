using System.Text.Json;
using System.Text.Json.Serialization;

namespace Provefast;

public sealed record Receipt(
    int Schema,
    DateTimeOffset MeasuredAt,
    string SourceHash,
    string BaseName,
    string BaseCommit,
    string Project,
    string Filter,
    int Attempt,
    double? CpuLoad,
    string ToolVersion,
    string Runtime,
    string OperatingSystem,
    IReadOnlyList<BenchmarkVerdict> Benchmarks,
    IReadOnlyList<Pair> Pairs)
{
    [JsonIgnore] public string Id => SourceHash[..8];
}

public sealed class ReceiptStore(string repositoryKey)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    readonly string folder = Paths.Receipts(repositoryKey);

    public void Save(Receipt receipt)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, $"{receipt.MeasuredAt.UtcDateTime:yyyyMMdd-HHmmssfff}-{receipt.SourceHash}.json");
        File.WriteAllText(target + ".tmp", JsonSerializer.Serialize(receipt, Json));
        File.Move(target + ".tmp", target);
    }

    public IReadOnlyList<Receipt> For(string sourceHash) =>
        !Directory.Exists(folder) ? [] : Directory.EnumerateFiles(folder, $"*-{sourceHash}.json")
            .Order(StringComparer.Ordinal)
            .Select(Read)
            .OfType<Receipt>()
            .ToArray();

    static Receipt? Read(string file)
    {
        try { return JsonSerializer.Deserialize<Receipt>(File.ReadAllText(file), Json) is { Schema: 1 } receipt ? receipt : null; }
        catch (JsonException) { return null; }
    }

    public int NextAttempt(string sourceHash, IEnumerable<string> benchmarks)
    {
        var names = benchmarks.ToHashSet();
        return 1 + For(sourceHash).Count(receipt => receipt.Benchmarks.Any(b => names.Contains(b.Name)));
    }

    public static IReadOnlyList<BenchmarkVerdict> Latest(IEnumerable<Receipt> receipts) =>
        receipts.SelectMany(r => r.Benchmarks).GroupBy(b => b.Name).Select(g => g.Last()).ToArray();
}
