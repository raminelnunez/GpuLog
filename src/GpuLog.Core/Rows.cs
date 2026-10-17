using System.Globalization;

namespace GpuLog.Core;

public sealed class LiveRow
{
    public long SessionId { get; init; }
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string CommandLine { get; init; } = "";
    public double GpuPercent { get; init; }
    public string Engine { get; init; } = "";
    public long DedicatedBytes { get; init; }
    public long SharedBytes { get; init; }
    public string Adapter { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset SampledAt { get; init; }
    public TimeSpan RunningForDuration { get; init; }

    public string GpuText => DurationFormat.Percent(GpuPercent);
    public string Memory => ByteFormat.Format(DedicatedBytes);
    public string RunningFor => DurationFormat.Format(RunningForDuration);
    public long RunningTicks => RunningForDuration.Ticks;
}

public sealed class HistoryRow
{
    public long SessionId { get; init; }
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public string CommandLine { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public double PeakGpu { get; init; }
    public double AverageGpu { get; init; }
    public string Engine { get; init; } = "";
    public TimeSpan Length { get; init; }

    public string PeakText => DurationFormat.Percent(PeakGpu);
    public string AverageText => DurationFormat.Percent(AverageGpu);
    public string LengthText => DurationFormat.Format(Length);
    public long LengthTicks => Length.Ticks;
    public long StartedSort => StartedAt.UtcTicks;
    public long EndedSort => EndedAt?.UtcTicks ?? long.MaxValue;

    public string StartedText => FormatTime(StartedAt);

    public string EndedText => EndedAt is null ? "Still running" : FormatTime(EndedAt.Value);

    private static string FormatTime(DateTimeOffset at) =>
        at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

public readonly record struct ChartPoint(DateTimeOffset At, double GpuPercent, double ComputePercent);

public sealed record ProcessDetails(int Pid, DateTimeOffset StartedAt, string Name, string? Path, string? CommandLine);
