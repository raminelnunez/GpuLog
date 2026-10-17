namespace GpuLog.Core;

public sealed class GpuLogRecorder
{
    private readonly LogDatabase _database;
    private readonly SessionTracker _tracker = new();
    private readonly Dictionary<int, TrackedProcess> _tracked = new();
    private DateTimeOffset _lastRetention = DateTimeOffset.MinValue;

    public GpuLogRecorder(LogDatabase database) => _database = database;

    public void Record(
        DateTimeOffset at,
        IReadOnlyList<ProcessGpuSnapshot> snapshots,
        IReadOnlyDictionary<int, ProcessDetails> details,
        WatchSettings settings)
    {
        _database.Begin();
        try
        {
            foreach (var snapshot in snapshots)
            {
                var startedMs = details.TryGetValue(snapshot.Pid, out var detail)
                    ? detail.StartedAt.ToUnixTimeMilliseconds()
                    : 0;
                if (_tracked.TryGetValue(snapshot.Pid, out var tracked) && tracked.ProcessStartedAtMs != startedMs)
                {
                    var closed = _tracker.ForceClose(snapshot.Pid, at);
                    if (closed is not null)
                        Apply(closed, details);
                    else
                        _tracked.Remove(snapshot.Pid);
                }
            }

            var result = _tracker.Apply(at, snapshots);
            foreach (var change in result.Changes)
                Apply(change, details);

            foreach (var sample in result.Samples)
            {
                if (!_tracked.TryGetValue(sample.Pid, out var tracked))
                    continue;
                _database.InsertSample(tracked.ProcessId, at, sample.Snapshot);
            }

            if (at - _lastRetention >= TimeSpan.FromHours(1))
            {
                _database.Purge(at - TimeSpan.FromDays(settings.RetentionDays));
                _lastRetention = at;
            }

            _database.Commit();
        }
        catch
        {
            _database.Rollback();
            throw;
        }
    }

    private void Apply(SessionChange change, IReadOnlyDictionary<int, ProcessDetails> details)
    {
        details.TryGetValue(change.Pid, out var detail);
        switch (change)
        {
            case SessionStarted:
                var processId = _database.UpsertProcess(detail ?? Placeholder(change.Pid));
                var sessionId = _database.InsertSession(processId, change.Stats);
                _tracked[change.Pid] = new TrackedProcess(
                    processId,
                    sessionId,
                    detail?.StartedAt.ToUnixTimeMilliseconds() ?? 0);
                break;
            case SessionUpdated:
                if (detail is not null)
                    _database.UpsertProcess(detail);
                if (_tracked.TryGetValue(change.Pid, out var updated))
                    _database.UpdateSession(updated.SessionId, change.Stats, endedAt: null);
                break;
            case SessionClosed closed:
                if (_tracked.TryGetValue(change.Pid, out var ending))
                {
                    _database.UpdateSession(ending.SessionId, change.Stats, closed.EndedAt);
                    _tracked.Remove(change.Pid);
                }
                break;
        }
    }

    private static ProcessDetails Placeholder(int pid) =>
        new(pid, DateTimeOffset.UnixEpoch, $"pid {pid}", null, null);

    private readonly record struct TrackedProcess(long ProcessId, long SessionId, long ProcessStartedAtMs);
}
