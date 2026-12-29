using System.Text.Json;

namespace Provefast;

public static class StopHook
{
    static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);
    static readonly TimeSpan CleanupTime = TimeSpan.FromSeconds(1.5);

    public static async Task<string?> Run(string input)
    {
        using var cancel = new CancellationTokenSource(Budget);
        try
        {
            return await Task.Run(() => Decide(input, cancel.Token)).WaitAsync(Budget + CleanupTime);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static async Task<string?> Decide(string input, CancellationToken cancel)
    {
        if (string.Equals(Environment.GetEnvironmentVariable("PROVEFAST_HOOK"), "off", StringComparison.OrdinalIgnoreCase)) return null;
        using var json = JsonDocument.Parse(input);
        var root = json.RootElement;
        if (root.TryGetProperty("stop_hook_active", out var active) && active.ValueKind == JsonValueKind.True) return null;
        if (MeasurementIsRunning(root)) return null;
        if (!root.TryGetProperty("last_assistant_message", out var message) || message.GetString() is not { Length: > 0 } text) return null;
        var claim = Claims.Find(text);
        if (!claim.Any) return null;

        var directory = root.TryGetProperty("cwd", out var cwd) ? cwd.GetString() : null;
        if (await Git.Find(directory ?? Environment.CurrentDirectory, cancel) is not { } git) return null;
        var (_, commit) = await git.ResolveBase(null);
        var source = await git.CurrentSource();
        if (!Git.CodeDiffers(source, await git.SourceOf(commit))) return null;

        var results = ReceiptStore.Latest(new ReceiptStore(await git.RepositoryKey()).For(source.Hash));
        return Reason(claim, results) is { } reason ? JsonSerializer.Serialize(new { decision = "block", reason }) : null;
    }

    static bool MeasurementIsRunning(JsonElement root) =>
        root.TryGetProperty("background_tasks", out var tasks) && tasks.ValueKind == JsonValueKind.Array
        && tasks.EnumerateArray().Any(task => task.TryGetProperty("command", out var command) && command.GetString()?.Contains("provefast", StringComparison.Ordinal) == true);

    internal static string? Reason(Claim claim, IReadOnlyList<BenchmarkVerdict> results)
    {
        var metric = claim switch { { Time: true, Memory: true } => "speed and memory", { Time: true } => "speed", _ => "memory" };
        if (results.Count == 0)
            return $"""
                provefast: your message claims a {metric} improvement, but the current code has no measurement.
                Measure it: provefast run --project <benchmark project> --filter "<glob>" (takes minutes, use a long timeout or the background).
                Or take the claim back and say that it was not measured. If the sentence is not about this change, finish again as is.
                """;
        var problems = new List<string>();
        if (claim.Time) Check("speed", results.Select(r => r.Time.Outcome).ToArray(), problems);
        if (claim.Memory) Check("memory", results.Select(r => r.Memory.Outcome).ToArray(), problems);
        return problems.Count == 0 ? null : $"""
            provefast: your message does not match the measurement of the current code. {string.Join(' ', problems)}
            {Report.Summary(results)}
            Correct the message so that it states these results.
            """;
    }

    static void Check(string metric, Outcome[] outcomes, List<string> problems)
    {
        if (!outcomes.Contains(Outcome.Better)) problems.Add($"No {metric} improvement was proven.");
        else if (outcomes.Contains(Outcome.Worse)) problems.Add($"The {metric} got better in one benchmark and worse in another, name both.");
    }
}
