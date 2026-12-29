namespace Provefast.Tests;

public sealed class SampleRepository : IDisposable
{
    readonly DirectoryInfo temporary = Directory.CreateTempSubdirectory("provefast tests ї ");

    public SampleRepository()
    {
        Root = Path.Combine(temporary.FullName, "repo");
        Home = Path.Combine(temporary.FullName, "home");
        Directory.CreateDirectory(Root);
        Write(".gitignore", "bin/\nobj/\n");
        Write("README.md", "sample");
        Write("Lib/Lib.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        Write("Lib/Work.cs", Work(rounds: 2000, buffer: 4096));
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "test");
        Git("config", "user.email", "test@localhost");
        Git("config", "commit.gpgsign", "false");
        Commit();
    }

    public string Root { get; }
    public string Home { get; }

    public static string Work(int rounds, int buffer, string extra = "") => $$"""
        namespace Lib;
        public static class Work
        {
            public static int Run()
            {
                var data = new byte[{{buffer}}];
                var sum = 0;
                for (var i = 0; i < {{rounds}}; i++) sum = unchecked(sum * 31 + data[i % data.Length] + i);
                return sum;
            }
            {{extra}}
        }
        """;

    public void AddBenchmark(string body = "[Benchmark] public int Run() => Lib.Work.Run();", string reference = """<ProjectReference Include="../Lib/Lib.csproj" />""", string folder = "Bench")
    {
        Write($"{folder}/Bench.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="BenchmarkDotNet" Version="0.15.8" />{reference}</ItemGroup>
            </Project>
            """);
        Write($"{folder}/Program.cs", $$"""
            using BenchmarkDotNet.Attributes;
            System.Console.WriteLine("not used by provefast");
            [SimpleJob(warmupCount: 1, iterationCount: 1)]
            public class WorkBench
            {
                {{body}}
            }
            """);
    }

    public void Write(string path, string text)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    public string Git(params string[] arguments)
    {
        var result = Shell.Run("git", arguments, Root).GetAwaiter().GetResult();
        Assert.True(result.ExitCode == 0, result.Error);
        return result.Output;
    }

    public void Commit()
    {
        Git("add", "-A");
        Git("commit", "-q", "-m", "change");
    }

    public Task<ShellResult> Tool(params string[] arguments) =>
        Shell.Run("dotnet", [typeof(Git).Assembly.Location, .. arguments], Root, new Dictionary<string, string?> { ["PROVEFAST_HOME"] = Home });

    public void Dispose() => Provefast.Git.DeleteFolder(temporary.FullName);
}
