using System.Text.RegularExpressions;

namespace Provefast;

public sealed record Claim(bool Time, bool Memory)
{
    public bool Any => Time || Memory;
}

public static partial class Claims
{
    const int MaximumLength = 20_000;

    public static Claim Find(string message)
    {
        var recent = message.Length > MaximumLength ? message[^MaximumLength..] : message;
        var text = Quoted().Replace(Code().Replace(Blanks().Replace(recent, " "), " "), " ");
        bool time = false, memory = false;
        foreach (var sentence in Sentences().Split(text))
        {
            if (sentence.TrimEnd().EndsWith('?') || Condition().IsMatch(sentence) || Unproven().IsMatch(sentence)) continue;
            foreach (var clause in Clauses().Split(sentence))
            {
                time |= Asserts(clause, Time());
                memory |= Asserts(clause, Memory());
            }
        }
        return new Claim(time, memory);
    }

    static bool Asserts(string clause, Regex claim) =>
        claim.Matches(clause).Any(match => !Hedge().IsMatch(clause[..match.Index]));

    [GeneratedRegex(@"[^\S\n]+")]
    private static partial Regex Blanks();

    [GeneratedRegex(@"```.*?(```|\z)|`[^`\n]*`", RegexOptions.Singleline)]
    private static partial Regex Code();

    [GeneratedRegex(@"^[ \t]*>.*$|""[^""\n]*""|“[^”\n]*”|«[^»\n]*»", RegexOptions.Multiline)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"(?<=[.!?…])\s+|\r?\n")]
    private static partial Regex Sentences();

    [GeneratedRegex(@"[;,]\s+|\s+(?:but|although|while|але|хоча|проте)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Clauses();

    [GeneratedRegex(@"^\W*(if|unless|when|once|якщо|коли)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Condition();

    [GeneratedRegex(@"(\b(not|never)|n['’]t)\s+(\w+\s+){0,3}(prov|measur|verif|benchmark)\w*|\bun(proven|measured|verified)\b|\bwithout\s+(measuring|a\s+measurement)|\bне\s+(доведен|вимір|перевір|міря)\w*|\bбез\s+вимір\w*", RegexOptions.IgnoreCase)]
    private static partial Regex Unproven();

    [GeneratedRegex("""
        \b(should|might|may|could|would|can|will|expect\w*|likely|probably|perhaps|possibly|whether|want|wants|goal|aim\w*|to\ make|to\ be|to\ get|try|trying|not|no|never|cannot|for)\b
        |n['’]t\b
        |\b(не|ні|немає|чи|щоб|може|можуть|можливо|мабуть|ймовірно|напевно|має|мають|повинн\w+|повинен|очіку\w+|хоч\w+|спробу\w+|буде|будуть)\b
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Hedge();

    [GeneratedRegex("""
        \b(faster|quicker|speedups?|sped\ up|speeds\ up|speeding\ up|speed-ups?)\b
        |\b(improv\w+|better|boost\w*|increas\w+|doubl\w+)\s+(\w+\s+){0,2}(performance|throughput|speed|latency)\b
        |\b(performance|throughput|speed|latency|run\s?time|execution\ time)\s+(\w+\s+){0,2}(improv\w+|doubled|dropped|fell|went\ down|reduced|cut|gains?)\b
        |\b(reduc\w+|lower\w*|cut\w*|halv\w+|drop\w*)\s+(\w+\s+){0,3}(latency|run\s?time|execution\ time|cpu\ time|duration)\b
        |\b(twice|\d+(\.\d+)?\s*(x|×|times))\s+as\s+(fast|quick)\b
        |\bhalf\ the\ time\b
        |\b\d+([.,]\d+)?\s*(ns|[uµμ]s|ms|s|seconds?)\s+instead\s+of\s+\d
        |\bшвидш\w*|\b(при|по)?(прискор|швидш)\w*
        |\b(зменш|скорот)\w+\s+(\w+\s+){0,2}(час\w*|затримк\w+|латентн\w+)
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Time();

    [GeneratedRegex("""
        \b(fewer|less|lower\w*|reduc\w+|cut\w*|halv\w+|drop\w*|eliminat\w+|remov\w+|zero|no)\s+(\w+\s+){0,3}(allocations?|allocated|garbage|heap|memory(?!\s+(leaks?|limits?|cache\w*|layout|model|barriers?|address\w*|errors?|safety|corruption)\b))\b
        |\b(allocations?|memory(\ usage|\ use)?|garbage)\s+(\w+\s+){0,2}(dropped|fell|went\ down|reduced|cut|halved|improved|down)\b
        |\ballocat\w+\s+(\w+\s+){0,2}(less|fewer|\d+(\.\d+)?\s*(%|x|×|times))
        |\ballocation-free\b
        |\b(менш\w*|зменш\w+|скорот\w+|нуль)\s+(\w+\s+){0,3}(алокац\w+|пам['’ʼ]?ят\w+)
        |\b(алокац\w+|пам['’ʼ]?ят\w+)\s+(\w+\s+){0,4}(менш\w*|зменш\w+|скорот\w+)
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Memory();
}
