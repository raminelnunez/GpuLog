using System.Runtime.InteropServices;
using GpuLog.Core;

namespace GpuLog.Service;

internal sealed class ProcessInspector
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ProcessCommandLineInformation = 60;
    private readonly Dictionary<int, ProcessDetails> _cache = new();

    public IReadOnlyDictionary<int, ProcessDetails> Resolve(IEnumerable<int> pids)
    {
        var result = new Dictionary<int, ProcessDetails>();
        foreach (var pid in pids.Distinct())
        {
            if (pid <= 0)
                continue;

            var read = TryRead(pid, out var accessDenied);
            if (read is null && accessDenied && _cache.TryGetValue(pid, out var cached))
                read = cached;
            read ??= new ProcessDetails(pid, DateTimeOffset.UnixEpoch, $"pid {pid}", null, null);
            result[pid] = read;
        }

        _cache.Clear();
        foreach (var pair in result)
        {
            if (pair.Value.Path is not null || pair.Value.StartedAt != DateTimeOffset.UnixEpoch)
                _cache[pair.Key] = pair.Value;
        }

        return result;
    }

    private static ProcessDetails? TryRead(int pid, out bool accessDenied)
    {
        accessDenied = false;
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero)
        {
            accessDenied = Marshal.GetLastWin32Error() == 5;
            return null;
        }

        try
        {
            var path = ReadPath(handle);
            var started = ReadStart(handle) ?? DateTimeOffset.UnixEpoch;
            var command = ReadCommandLine(handle);
            var name = string.IsNullOrWhiteSpace(path) ? $"pid {pid}" : Path.GetFileName(path);
            return new ProcessDetails(pid, started, name, string.IsNullOrWhiteSpace(path) ? null : path, command);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string? ReadPath(IntPtr process)
    {
        var buffer = new char[32_768];
        var size = buffer.Length;
        return QueryFullProcessImageNameW(process, 0, buffer, ref size)
            ? new string(buffer, 0, size)
            : null;
    }

    private static DateTimeOffset? ReadStart(IntPtr process)
    {
        if (!GetProcessTimes(process, out var creation, out _, out _, out _) || creation <= 0)
            return null;
        try
        {
            return DateTimeOffset.FromFileTime(creation);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static string? ReadCommandLine(IntPtr process)
    {
        var length = 0;
        NtQueryInformationProcess(process, ProcessCommandLineInformation, IntPtr.Zero, 0, ref length);
        if (length <= 0)
            return null;

        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            var status = NtQueryInformationProcess(process, ProcessCommandLineInformation, buffer, length, ref length);
            if (status != 0)
                return null;

            var byteLength = Marshal.ReadInt16(buffer);
            if (byteLength <= 0)
                return null;

            var stringPtr = Marshal.ReadIntPtr(buffer, IntPtr.Size == 8 ? 8 : 4);
            if (stringPtr == IntPtr.Zero)
                return null;

            return Marshal.PtrToStringUni(stringPtr, byteLength / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, char[] buffer, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(
        IntPtr process,
        out long creation,
        out long exit,
        out long kernel,
        out long user);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr process,
        int processInformationClass,
        IntPtr processInformation,
        int processInformationLength,
        ref int returnLength);
}
