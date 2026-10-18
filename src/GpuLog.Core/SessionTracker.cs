namespace GpuLog.Core;

public static class WatchLimits
{
    public const double SessionNoisePercent = 3;
    public const int QuietSamplesToClose = 3;
    public const double LightUsePercent = 5;
}

public sealed record SessionStats(
    DateTimeOffset StartedAt,
    double PeakGpu,
    double AverageGpu,
    double PeakCompute,
    double PeakThreeD,
    int SampleCount,
    string Busiest);

public abstract record SessionChange(int Pid, SessionStats Stats);

public sealed record SessionStarted(int Pid, SessionStats Stats) : SessionChange(Pid, Stats);

public sealed record SessionUpdated(int Pid, SessionStats Stats) : SessionChange(Pid, Stats);

public sealed record SessionClosed(int Pid, DateTimeOffset EndedAt, SessionStats Stats) : SessionChange(Pid, Stats);

public readonly record struct SampleToStore(int Pid, ProcessGpuSnapshot Snapshot);

public readonly record struct TrackerResult(
    IReadOnlyList<SampleToStore> Samples,
    IReadOnlyList<SessionChange> Changes);

public sealed class SessionTracker
{
    private readonly Dictionary<int, OpenSession> _open = new();

    public TrackerResult Apply(DateTimeOffset at, IReadOnlyList<ProcessGpuSnapshot> snapshots)
    {
        var seen = new HashSet<int>();
        var samples = new List<SampleToStore>();
        var changes = new List<SessionChange>();

        foreach (var snapshot in snapshots)
        {
            seen.Add(snapshot.Pid);
            if (snapshot.GpuMax < WatchLimits.SessionNoisePercent)
                continue;

            if (!_open.TryGetValue(snapshot.Pid, out var session))
            {
                session = OpenSession.Start(at, snapshot);
                _open[snapshot.Pid] = session;
                changes.Add(new SessionStarted(snapshot.Pid, session.ToStats()));
            }
            else
            {
                session.QuietSamples = 0;
                session.Add(snapshot);
                changes.Add(new SessionUpdated(snapshot.Pid, session.ToStats()));
            }

            samples.Add(new SampleToStore(snapshot.Pid, snapshot));
        }

        foreach (var pid in _open.Keys.ToList())
        {
            if (seen.Contains(pid) && snapshots.First(item => item.Pid == pid).GpuMax >= WatchLimits.SessionNoisePercent)
                continue;

            var session = _open[pid];
            session.QuietSamples++;
            if (session.QuietSamples < WatchLimits.QuietSamplesToClose)
                continue;

            _open.Remove(pid);
            changes.Add(new SessionClosed(pid, at, session.ToStats()));
        }

        return new TrackerResult(samples, changes);
    }

    public SessionClosed? ForceClose(int pid, DateTimeOffset at)
    {
        if (!_open.Remove(pid, out var session))
            return null;

        return new SessionClosed(pid, at, session.ToStats());
    }

    private sealed class OpenSession
    {
        private OpenSession(DateTimeOffset startedAt) => StartedAt = startedAt;

        public DateTimeOffset StartedAt { get; }
        public int QuietSamples { get; set; }
        public double PeakGpu { get; private set; }
        public double SumGpu { get; private set; }
        public int SampleCount { get; private set; }
        public double PeakCompute { get; private set; }
        public double PeakThreeD { get; private set; }
        public double PeakVideo { get; private set; }
        public double PeakCopy { get; private set; }
        public double PeakOther { get; private set; }

        public static OpenSession Start(DateTimeOffset at, ProcessGpuSnapshot snapshot)
        {
            var session = new OpenSession(at);
            session.Add(snapshot);
            return session;
        }

        public void Add(ProcessGpuSnapshot snapshot)
        {
            SampleCount++;
            SumGpu += snapshot.GpuMax;
            PeakGpu = Math.Max(PeakGpu, snapshot.GpuMax);
            PeakCompute = Math.Max(PeakCompute, snapshot.Compute);
            PeakThreeD = Math.Max(PeakThreeD, snapshot.ThreeD);
            PeakVideo = Math.Max(PeakVideo, snapshot.Video);
            PeakCopy = Math.Max(PeakCopy, snapshot.Copy);
            PeakOther = Math.Max(PeakOther, snapshot.Other);
        }

        public SessionStats ToStats() => new(
            StartedAt,
            PeakGpu,
            SampleCount == 0 ? 0 : SumGpu / SampleCount,
            PeakCompute,
            PeakThreeD,
            SampleCount,
            EngineClassInfo.Busiest(PeakCompute, PeakThreeD, PeakVideo, PeakCopy, PeakOther));
    }
}
