namespace Provefast;

public static class Paths
{
    public static string Home =>
        Environment.GetEnvironmentVariable("PROVEFAST_HOME") is { Length: > 0 } home
            ? Path.GetFullPath(home)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "provefast");

    public static string Work => Path.Combine(Home, "work");

    public static string Receipts(string repositoryKey) => Path.Combine(Home, "receipts", repositoryKey);
}
