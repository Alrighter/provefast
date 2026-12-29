---
name: provefast
description: Use when a .NET (C#, F#, VB) change is meant to be faster or to allocate less, before saying "faster", "speedup", "fewer allocations" or a number about it, when writing a performance PR, or when the provefast hook asks for a measurement. Compares the working copy with the base branch through BenchmarkDotNet, in alternating runs.
---

# provefast

One run before the change and one after it compare two moments of a busy machine, not two versions of the code. `provefast` runs both versions alternately and says whether the difference is real.

## Steps

1. Check the tool: `provefast --version`. If it is missing, ask the user before installing it. The install command is in https://github.com/Alrighter/provefast#install.
2. Find the benchmark project, or write one (below).
3. Run it. It takes about 3 minutes per benchmark, so run it in the background (five benchmarks take about 18 minutes):

   ```
   provefast run --project bench/My.Bench --filter "*Parser*"
   ```

   The base is the common commit with the default branch. Pass `--base <branch>` for another one. Uncommitted and new files are included. The default is 20 pairs. If you expect a change under 20% on a busy machine, start with `--pairs 40`, which takes twice as long. Choose the number before the run, not after a `not proven`.
4. Run the tests of the repository. provefast does not check that the answers are still right.
5. Report the verdict as it is printed.

`provefast show --markdown` prints a table for a pull request.

## A benchmark that works on both sides

The folder of the benchmark project is copied to the base, so a benchmark written a minute ago works there too. For that:

- The benchmark project has its own folder and references the project with the measured code. It holds no measured code itself.
- It calls only methods that exist in the base with the same signature. For a new method, measure the caller that exists on both sides.
- The input is the size and shape of real data, made in `[GlobalSetup]`.
- The result of the work is returned, so that the compiler cannot drop it.

```csharp
public class ParserBench
{
    private string _text = "";

    [GlobalSetup]
    public void Setup() => _text = File.ReadAllText("orders.json");

    [Benchmark]
    public int Parse() => OrderParser.Parse(_text).Count;
}
```

At most 5 benchmarks count in one run. Narrow `--filter` to what the change touches, and include the case that could get slower.

## Reading the verdict

| Verdict | What to say |
|---|---|
| `better` | The metric improved. Give the ratio and the benchmark. |
| `WORSE` | It got worse. Say it, also when another benchmark got better. |
| `not proven` | No difference was shown. Do not call it faster, and do not call it equal. |
| `no change` | Allocations are the same within 1%. |

- `memory` is what the managed heap allocates per operation. Pooled and native memory are not in it.
- A result describes this machine and this input. Do not extend it to the whole application.
- Do not repeat a run until it says `better`. The number of attempts is printed in the table.
- If nothing was proven, say so and let the user decide whether the change stays.

## When the hook stops you

It found a claim about speed or memory without a matching measurement of the current code. Measure, correct the claim, or, if the sentence is not about this change, finish again. Changing the code makes older measurements invalid.
