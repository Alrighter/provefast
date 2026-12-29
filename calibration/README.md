# Calibration data

Each row is one new process that measured the same unchanged benchmark (deserialize 200 orders from JSON and group them) with the settings provefast uses: BenchmarkDotNet 0.15.8 in process, 10 warmup and 8 measured iterations of 50 ms.

| Column | Meaning |
|---|---|
| `t` | start or end time, Unix seconds |
| `ns` | median time of one operation |
| `bytes` | allocated bytes of one operation |
| `process_ms` | duration of the whole process |
| `cpu` | load of the whole machine during the run, percent |

`busy-laptop.csv`: Windows 11 laptop, .NET 10, other builds and work running at the same time.
`quiet-server.csv`: Linux container with 8 cores on an idle server, .NET 10.

```sh
python judge.py 20 busy-laptop.csv quiet-server.csv
```

The script cuts the series into comparisons of 20 against 20 runs (the first argument) and counts how often identical code is called different. The planted speedups multiply one side by a factor.
