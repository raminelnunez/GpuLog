using System.Runtime.InteropServices;
using GpuLog.Core;

namespace GpuLog.Service;

internal sealed class PdhGpuSampler : IDisposable
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;
    private const uint PdhNoData = 0x800007D5;
    private const uint PdhInvalidData = 0xC0000BBA;

    private readonly nint _query;
    private readonly nint _engine;
    private readonly nint _dedicated;
    private readonly nint _shared;
    private bool _primed;

    private PdhGpuSampler(nint query, nint engine, nint dedicated, nint shared)
    {
        _query = query;
        _engine = engine;
        _dedicated = dedicated;
        _shared = shared;
    }

    public static PdhGpuSampler Create()
    {
        if (Marshal.SizeOf<PdhItem>() != 24)
            throw new InvalidOperationException("GPU counter layout is only supported on 64-bit Windows.");

        var status = PdhOpenQueryW(null, 0, out var query);
        if (status != 0)
            throw new InvalidOperationException($"Could not open GPU counters (0x{status:X8}).");

        try
        {
            Add(query, @"\GPU Engine(*)\Utilization Percentage", out var engine);
            var dedicated = TryAdd(query, @"\GPU Process Memory(*)\Dedicated Usage");
            var shared = TryAdd(query, @"\GPU Process Memory(*)\Shared Usage");
            return new PdhGpuSampler(query, engine, dedicated, shared);
        }
        catch
        {
            PdhCloseQuery(query);
            throw;
        }
    }

    public bool TryRead(out List<EngineReading> engines, out List<MemoryReading> memory, out string? error)
    {
        engines = [];
        memory = [];
        error = null;

        var status = PdhCollectQueryData(_query);
        if (!_primed)
        {
            _primed = true;
            Thread.Sleep(250);
            status = PdhCollectQueryData(_query);
        }

        if (status is PdhNoData or PdhInvalidData)
            return false;

        if (status != 0)
        {
            error = $"GPU counters did not return data (0x{status:X8}).";
            return false;
        }

        foreach (var item in ReadArray(_engine))
        {
            if (!GpuCounterInstance.TryParse(item.Name, out var parsed) || parsed.EngineType is null)
                continue;
            engines.Add(new EngineReading(parsed.Pid, parsed.Luid, parsed.EngineType, item.Value));
        }

        var dedicated = Sum(ReadArray(_dedicated));
        var shared = Sum(ReadArray(_shared));
        foreach (var key in dedicated.Keys.Union(shared.Keys))
        {
            dedicated.TryGetValue(key, out var dedicatedBytes);
            shared.TryGetValue(key, out var sharedBytes);
            memory.Add(new MemoryReading(key.Pid, key.Luid, dedicatedBytes, sharedBytes));
        }

        return true;
    }

    public void Dispose() => PdhCloseQuery(_query);

    private static Dictionary<(int Pid, string Luid), long> Sum(List<(string Name, double Value)> items)
    {
        var totals = new Dictionary<(int Pid, string Luid), long>();
        foreach (var item in items)
        {
            if (!GpuCounterInstance.TryParse(item.Name, out var parsed) || parsed.Pid <= 0)
                continue;
            var key = (parsed.Pid, parsed.Luid);
            var bytes = (long)Math.Max(0, item.Value);
            totals[key] = totals.GetValueOrDefault(key) + bytes;
        }

        return totals;
    }

    private static List<(string Name, double Value)> ReadArray(nint counter)
    {
        if (counter == 0)
            return [];

        uint size = 0;
        var status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out _, 0);
        if (status == PdhNoData || size == 0)
            return [];
        if (status != PdhMoreData && status != 0)
            return [];

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out var count, buffer);
                if (status == PdhMoreData)
                    continue;
                if (status != 0)
                    return [];
                return Parse(buffer, count);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return [];
    }

    private static List<(string Name, double Value)> Parse(nint buffer, uint count)
    {
        var items = new List<(string, double)>((int)count);
        var stride = Marshal.SizeOf<PdhItem>();
        for (var i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<PdhItem>(buffer + (i * stride));
            if ((item.CStatus & 0x80000000) != 0 || item.Name == 0)
                continue;
            var name = Marshal.PtrToStringUni(item.Name);
            if (string.IsNullOrEmpty(name) || !double.IsFinite(item.DoubleValue))
                continue;
            items.Add((name, item.DoubleValue));
        }

        return items;
    }

    private static void Add(nint query, string path, out nint counter)
    {
        var status = PdhAddEnglishCounterW(query, path, 0, out counter);
        if (status != 0)
            throw new InvalidOperationException($"{GpuPaths.MissingCountersMessage} (0x{status:X8})");
    }

    private static nint TryAdd(nint query, string path)
    {
        var status = PdhAddEnglishCounterW(query, path, 0, out var counter);
        return status == 0 ? counter : 0;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PdhItem
    {
        [FieldOffset(0)] public nint Name;
        [FieldOffset(8)] public uint CStatus;
        [FieldOffset(16)] public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, nuint userData, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nuint userData, out nint counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(
        nint counter,
        uint format,
        ref uint bufferSize,
        out uint itemCount,
        nint buffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);
}
