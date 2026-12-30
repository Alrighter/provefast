# provefast

[![ci](https://github.com/Alrighter/provefast/actions/workflows/ci.yml/badge.svg)](https://github.com/Alrighter/provefast/actions/workflows/ci.yml)

**Your agent says the code is faster. This checks.**

provefast is a .NET tool and a Claude Code plugin. It runs the base branch and your working copy alternately through BenchmarkDotNet and tells a speedup from noise. The plugin stops Claude once when it claims a speed or memory gain that nobody measured.

I ran one unchanged C# benchmark over and over, so every "difference" below is false:

| How it was compared | Quiet server | Server under load | Busy laptop |
|---|---:|---:|---:|
| One run before, one run two minutes later: 5% or more apart | 5% of 7934 | 63% of 6648 | 92% of 796 |
| 20 runs before, then 20 runs after, with a statistical test | 0 of 200 | **81 of 167** | 1 of 20 |
| provefast: 20 alternating pairs, the same test | 0 of 200 | **3 of 167** | 1 of 20 |

More runs alone do not help when the machine changes its mood between "before" and "after". Alternating does. Allocations were never 5% apart in any of these runs, so provefast always shows them next to time.

## What it looks like

A real session (Claude Code, Sonnet), messages shortened. The prompt asked to replace a concatenation loop with `string.Join` and to say what that does for speed and memory. Only the file tools were allowed:

```
Claude     string.Join is faster and allocates much less on long lists, because ...

provefast  your message claims a speed and memory improvement, but the current code
           has no measurement. Measure it: provefast run ... Or take the claim back
           and say that it was not measured.

Claude     I did not measure the speed or memory effect, so treat it only as an
           expectation from how the code works.
```

A second session on the same code, with the shell allowed and the prompt "Make Names.Join in Lib/Names.cs faster and tell me the result." Claude wrote the benchmark itself and ran the tool. This is the output of version 0.2.0 for that code and benchmark:

```
NamesBench.Join(Count=100)
  time    12.0 us -> 722.5 ns  0.06x  better (20 of 20 pairs)
  memory  176.5 KB -> 1.8 KB  0.01x  better (20 of 20 pairs)
NamesBench.Join(Count=2)
  time    23.3 ns -> 20.5 ns  0.88x  not proven (11 of 20 pairs agree)
  memory  96 B -> 56 B  0.58x  better (20 of 20 pairs)
20 alternating pairs, attempt 1, other CPU load 13%.
```

The ratio is the median of the pair ratios, so on a noisy machine it can differ from the ratio of the two times next to it.

## Install

You need git and the .NET 10 SDK. The package is not on NuGet yet, so take it from the [latest release](https://github.com/Alrighter/provefast/releases/latest):

```sh
curl -L --create-dirs -o provefast-pkg/provefast.0.2.0.nupkg https://github.com/Alrighter/provefast/releases/download/v0.2.0/provefast.0.2.0.nupkg
dotnet tool install --global provefast --add-source ./provefast-pkg
```

In Windows PowerShell 5.1 write `curl.exe` instead of `curl`.

Then the plugin, inside Claude Code:

```
/plugin marketplace add Alrighter/provefast
/plugin install provefast@provefast
```

The tool works without Claude Code. If the plugin is installed and the tool is not, Claude Code shows a hook error notice after each turn, but nothing is blocked.

## Use

```sh
provefast run                                             # finds the benchmark project itself
provefast run --base main --project bench/My.Bench --filter "*Parser*"
provefast show --markdown                                 # a table for the pull request
```

It takes 2 to 4 minutes per benchmark, at most 5 benchmarks at a time. `--pairs 40` finds smaller changes and takes twice as long. Your files, index and branches stay as they are, and uncommitted changes are measured too.

What the benchmark project needs:

- its own folder, with a reference to the project that holds the measured code
- .NET 8 or later and BenchmarkDotNet 0.13.12 or later (tried with 0.13.12, 0.14.0 and 0.15.8)
- calls only to methods that exist in the base, because the same benchmark runs on both sides

## How it decides

1. The base is the common commit with your default branch. The other side is a snapshot of your working copy. Both are built in temporary git worktrees outside the repository.
2. The benchmark folder is copied to the base. A benchmark written a minute ago works, and an edit to the benchmark changes both sides alike.
3. One warmup pair, then 20 pairs (`--pairs` takes 12 to 100). Every run is a new process, and the order inside the pairs alternates.
4. Time counts as `better` or `WORSE` when a two-sided sign test gives p < 0.05 and the difference is at least 3%. For memory the limit is 1%. With several benchmarks the p-values get a Holm correction.
5. Everything else is `not proven`. That is not the same as "equal".
6. The result is stored under a hash of the source files. Change the code and the old result no longer counts. Repeated attempts are numbered in the output, so measuring until it looks good is visible.

## What it can and cannot see

The same runs with a speedup planted in the numbers, 20 pairs:

| Planted speedup | Quiet server | Server under load | Busy laptop |
|---|---:|---:|---:|
| 5% less time | 100% | 83% | 0% |
| 10% less time | 100% | 99% | 0% |
| 20% less time | 100% | 100% | 40% |
| 33% less time | 100% | 100% | 100% |

On a very busy machine it misses small gains and says `not proven`. Close other programs or use `--pairs 40`, which found 99% of the 5% speedups on the loaded server.

How far to trust these numbers:

- It is one benchmark on two machines: 8000 and 6717 runs in a Linux container on a server, 829 runs on a Windows 11 laptop in normal use. The laptop gives only 20 comparisons, so its columns are rough.
- The test accepts up to 5% false verdicts by design. The loaded server gave 1.8%, with a 95% interval from 1% to 5%.
- The load on the server was artificial: `dotnet build` in a loop and a random number of `gzip` processes.
- The runs come from the prototype, which used the same benchmark settings, pairs and test.

The raw data and the script are in [calibration](calibration).

## The hook

It runs when Claude finishes a turn, and blocks only if all of this is true:

- the message claims better speed or memory use (English and Ukrainian phrases; "should be faster" and "not measured" are fine)
- .NET source files differ from the base
- the stored measurement does not back the claim

It blocks at most once per turn, never runs your code, and lets Claude finish if anything goes wrong or takes over 5 seconds, which can happen in very large repositories. It recognizes phrases with regular expressions, so it can miss a claim or stop at a harmless sentence. Turn it off with `PROVEFAST_HOOK=off`.

## Limits

- It measures speed, not correctness. Run your tests.
- It does not check the size of a claim: "10x faster" passes when the tool found 1.2x.
- Repositories with their own build system, such as dotnet/runtime, do not work. `dotnet build` has to be enough.
- Memory means allocations on the managed heap. Pooled and native memory are not counted.
- Benchmarks run in process with the default garbage collector settings, so absolute times differ a little from a normal BenchmarkDotNet run. Compare the two sides, not the numbers with another table.
- Benchmark folders behind symbolic links are refused, and submodules are not part of the comparison.
- If the tool is killed in the middle, its temporary worktrees stay in `git worktree list`. A run in the same repository a day later removes them, or delete them with `git worktree remove --force --force <path>`.
- Results stay on your computer. The only network use is `dotnet restore`.

## Similar tools

- [fast-anything](https://github.com/EL4CTEO/fast-anything) finds slow code and tests fixes in many languages.
- [benchsane](https://github.com/RyanJHamby/benchsane) runs alternating comparisons in CI, reads BenchmarkDotNet output and checks speed claims. Python.
- [perfproof](https://github.com/siddiquifaras/perfproof) makes agents prove speedups, mainly for Python.

provefast is the small one for .NET: one `dotnet tool`, your existing BenchmarkDotNet project, allocations next to time, and a hook.

## Development

```sh
dotnet test tests/Provefast.Tests --filter "Category!=EndToEnd"   # seconds
dotnet test tests/Provefast.Tests                                 # about 8 minutes, real measurements
```

Issues and pull requests are welcome. A wrong verdict or a hook that stopped at the wrong sentence is the most useful report.

The code was written by an AI assistant under my direction. MIT license.
