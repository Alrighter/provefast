using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using Perfolizer.Horology;

public static class ProvefastRunner
{
    const string Prefix = "##provefast ";
    static TextWriter output = TextWriter.Null;

    public static int Main(string[] args)
    {
        output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var listOnly = args[0] == "list";
        if (listOnly) Print(new { runtime = RuntimeInformation.FrameworkDescription });
        IFilter filter = new GlobFilter(new[] { args[2] });
        var log = new AccumulationLogger();
        var job = Job.Default
            .WithToolchain(InProcessEmitToolchain.Instance)
            .WithWarmupCount(10)
            .WithIterationCount(8)
            .WithIterationTime(TimeInterval.FromMilliseconds(50));
        var config = ManualConfig.CreateEmpty()
            .AddJob(job)
            .AddDiagnoser(MemoryDiagnoser.Default)
            .AddLogger(log)
            .AddColumnProvider(DefaultColumnProviders.Instance)
            .WithArtifactsPath(args[3]);

        var failed = false;
        foreach (var type in Assembly.Load(args[1]).GetExportedTypes().Where(IsBenchmark).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            var info = BenchmarkConverter.TypeToBenchmarks(type, config);
            var cases = info.BenchmarksCases
                .Where(c => c.Job.Infrastructure.Toolchain is InProcessEmitToolchain && filter.Predicate(c))
                .GroupBy(c => (c.Descriptor, c.Parameters))
                .Select(g => g.First())
                .ToArray();
            if (cases.Length == 0) continue;
            if (listOnly)
            {
                foreach (var benchmark in cases) Print(new { name = Name(benchmark) });
                continue;
            }
            var summary = BenchmarkRunner.Run(new BenchmarkRunInfo(cases, info.Type, info.Config));
            foreach (var benchmark in cases)
            {
                var report = summary.Reports.FirstOrDefault(r => r.BenchmarkCase == benchmark);
                if (report?.ResultStatistics == null)
                {
                    failed = true;
                    Print(new { name = Name(benchmark), error = "no result" });
                    continue;
                }
                var bytes = Convert.ToDouble(report.GcStats.GetBytesAllocatedPerOperation(benchmark), CultureInfo.InvariantCulture);
                Print(new { name = Name(benchmark), ns = report.ResultStatistics.Median, bytes });
            }
        }
        if (failed) Console.Error.WriteLine(log.GetLog());
        return failed ? 1 : 0;
    }

    static bool IsBenchmark(Type type) =>
        type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }
        && type.GetMethods().Any(m => m.GetCustomAttribute<BenchmarkAttribute>() != null);

    static string Name(BenchmarkCase benchmark) =>
        benchmark.Descriptor.GetFilterName() + (benchmark.HasParameters ? "(" + benchmark.Parameters.DisplayInfo.Trim('[', ']') + ")" : "");

    static void Print(object value) => output.WriteLine(Environment.NewLine + Prefix + JsonSerializer.Serialize(value));
}
