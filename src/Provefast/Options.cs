namespace Provefast;

public sealed class Options
{
    readonly Dictionary<string, string?> values = [];

    public string? this[string name] => values.GetValueOrDefault(name);

    public bool Has(string name) => values.ContainsKey(name);

    public static Options Parse(string[] arguments, string[] withValue, string[] flags)
    {
        var options = new Options();
        for (var i = 0; i < arguments.Length; i++)
        {
            var name = arguments[i].StartsWith("--", StringComparison.Ordinal) ? arguments[i][2..] : "";
            if (flags.Contains(name)) options.values[name] = null;
            else if (!withValue.Contains(name)) throw new ProvefastException($"Unknown argument '{arguments[i]}'. See provefast --help.");
            else if (++i == arguments.Length) throw new ProvefastException($"--{name} needs a value.");
            else options.values[name] = arguments[i];
        }
        return options;
    }
}

public static class Help
{
    public const string Text = """
        provefast: checks that a .NET change is really faster.

        provefast run [--base <branch>] [--project <benchmark project>] [--filter <glob>]
                      [--framework <tfm>] [--pairs <12 to 100>] [--markdown | --json]
            Builds the base and your working copy, runs the benchmarks alternately
            and gives a verdict on time and memory. Uncommitted changes count.
            20 pairs by default, about 3 minutes per benchmark, at most 5 benchmarks.
            More pairs find smaller changes and take longer.

        provefast show [--markdown | --json]
            Prints the last measurement of the current code.

        provefast hook stop
            Used by the Claude Code plugin.

        Exit codes: 0 measured, 1 failed, 2 wrong use, 3 the two sides cannot be compared.
        """;
}
