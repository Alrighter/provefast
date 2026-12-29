using System.Runtime.InteropServices;

namespace Provefast;

public static partial class Cpu
{
    public static async Task<double?> Load(int milliseconds, CancellationToken cancel)
    {
        if (Times() is not { } before) return null;
        await Task.Delay(milliseconds, cancel);
        if (Times() is not { } after || after.Total <= before.Total) return null;
        return 1 - (double)(after.Idle - before.Idle) / (after.Total - before.Total);
    }

    static (ulong Idle, ulong Total)? Times()
    {
        if (OperatingSystem.IsWindows())
            return GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel + user) : null;
        if (!OperatingSystem.IsLinux()) return null;
        var values = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(ulong.Parse).ToArray();
        return (values[3] + values[4], values.Aggregate((sum, value) => sum + value));
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
}
