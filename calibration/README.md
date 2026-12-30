# Calibration data

Each row is one new process that measured the same unchanged benchmark (deserialize 200 orders from JSON and group them) with the settings provefast uses: BenchmarkDotNet 0.15.8 in process, 10 warmup and 8 measured iterations of 50 ms.

| Column | Meaning |
|---|---|
| `t` | start or end time, Unix seconds |
| `ns` | median time of one operation |
| `bytes` | allocated bytes of one operation |
| `process_ms` | duration of the whole process |
| `cpu` | load of the whole machine during the run, percent |

| File | Runs | Conditions |
|---|---:|---|
| `quiet-server-long.csv` | 8000 | Linux container with 8 cores on an idle server, .NET 10 |
| `loaded-server-long.csv` | 6717 | the same container with `load.sh` beside it; planned for 8000, but the server went down before the end |
| `busy-laptop.csv` | 829 | Windows 11 laptop, .NET 10, other builds and work at the same time |
| `quiet-server.csv` | 960 | an earlier short series on the same server; 0 false verdicts in 24 comparisons |

```sh
python judge.py 20 quiet-server-long.csv loaded-server-long.csv busy-laptop.csv quiet-server.csv
```

The script cuts each series into comparisons of 20 against 20 runs (the first argument) and counts how often identical code is called different. The planted speedups multiply one side by a factor.
