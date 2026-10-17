namespace GpuLog.Core;

public static class SampleAggregator
{
    public static IReadOnlyList<ProcessGpuSnapshot> Aggregate(
        IReadOnlyList<EngineReading> engines,
        IReadOnlyList<MemoryReading> memory,
        IReadOnlyDictionary<string, string>? adapterNames)
    {
        var perProcess = new Dictionary<int, Accumulator>();
        foreach (var engine in engines)
        {
            if (!double.IsFinite(engine.Utilization) || engine.Utilization <= 0)
                continue;

            if (!perProcess.TryGetValue(engine.Pid, out var acc))
            {
                acc = new Accumulator();
                perProcess.Add(engine.Pid, acc);
            }

            var kind = EngineClassInfo.Classify(engine.EngineType);
            var util = Math.Min(engine.Utilization, 100);
            acc.ClassSum[(int)kind] += util;
            if (util > acc.AdapterScore)
            {
                acc.AdapterScore = util;
                acc.Luid = engine.Luid;
            }
        }

        foreach (var group in memory.GroupBy(item => item.Pid))
        {
            if (!perProcess.TryGetValue(group.Key, out var acc))
                continue;
            acc.Dedicated = group.Sum(item => Math.Max(0, item.DedicatedBytes));
            acc.Shared = group.Sum(item => Math.Max(0, item.SharedBytes));
        }

        var list = new List<ProcessGpuSnapshot>(perProcess.Count);
        foreach (var (pid, acc) in perProcess)
        {
            for (var i = 0; i < acc.ClassSum.Length; i++)
                acc.ClassSum[i] = Math.Min(acc.ClassSum[i], 100);

            string? name = null;
            if (!string.IsNullOrEmpty(acc.Luid) && adapterNames is not null)
                adapterNames.TryGetValue(acc.Luid, out name);

            list.Add(new ProcessGpuSnapshot(
                pid,
                acc.Luid,
                name,
                acc.ClassSum[(int)EngineClass.Compute],
                acc.ClassSum[(int)EngineClass.ThreeD],
                acc.ClassSum[(int)EngineClass.Video],
                acc.ClassSum[(int)EngineClass.Copy],
                acc.ClassSum[(int)EngineClass.Other],
                acc.Dedicated,
                acc.Shared));
        }

        return list;
    }

    private sealed class Accumulator
    {
        public double[] ClassSum { get; } = new double[5];
        public double AdapterScore { get; set; } = double.NegativeInfinity;
        public string Luid { get; set; } = "";
        public long Dedicated { get; set; }
        public long Shared { get; set; }
    }
}
