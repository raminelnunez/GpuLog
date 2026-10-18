namespace GpuLog.Core;

public readonly record struct EngineReading(int Pid, string Luid, string EngineType, double Utilization);

public readonly record struct MemoryReading(int Pid, string Luid, long DedicatedBytes, long SharedBytes);

public sealed record ProcessGpuSnapshot(
    int Pid,
    string AdapterLuid,
    string? AdapterName,
    double Compute,
    double ThreeD,
    double Video,
    double Copy,
    double Other,
    long DedicatedBytes,
    long SharedBytes)
{
    public double GpuMax => Math.Max(Compute, Math.Max(ThreeD, Math.Max(Video, Math.Max(Copy, Other))));

    public string Busiest => EngineClassInfo.Busiest(Compute, ThreeD, Video, Copy, Other);

    public string AdapterText => string.IsNullOrWhiteSpace(AdapterName) ? AdapterLuid : AdapterName;
}
