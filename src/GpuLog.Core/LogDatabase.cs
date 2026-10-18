using Microsoft.Data.Sqlite;

namespace GpuLog.Core;

public sealed class LogDatabase : IDisposable
{
    private readonly SqliteConnection _connection;
    private SqliteTransaction? _transaction;

    public LogDatabase(string path, bool readOnly = false)
    {
        var directory = Path.GetDirectoryName(path);
        if (!readOnly && !string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = false
        };
        _connection = new SqliteConnection(builder.ConnectionString);
        _connection.Open();
        using var pragma = _connection.CreateCommand();
        // Viewers stay in query_only mode. A ReadOnly open cannot share a WAL file,
        // so the viewer opens the file normally and then refuses writes.
        pragma.CommandText = readOnly
            ? "PRAGMA query_only=ON; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;"
            : "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON; PRAGMA synchronous=NORMAL;";
        pragma.ExecuteNonQuery();
    }

    public void EnsureCreated()
    {
        Execute("""
            CREATE TABLE IF NOT EXISTS processes (
              id INTEGER PRIMARY KEY,
              pid INTEGER NOT NULL,
              started_at INTEGER NOT NULL,
              name TEXT NOT NULL,
              path TEXT,
              command_line TEXT,
              UNIQUE(pid, started_at)
            );
            CREATE TABLE IF NOT EXISTS samples (
              id INTEGER PRIMARY KEY,
              process_id INTEGER NOT NULL REFERENCES processes(id),
              at INTEGER NOT NULL,
              gpu_max REAL NOT NULL,
              compute REAL NOT NULL,
              three_d REAL NOT NULL,
              video REAL NOT NULL,
              copy REAL NOT NULL,
              other REAL NOT NULL,
              busiest TEXT NOT NULL,
              dedicated_bytes INTEGER NOT NULL,
              shared_bytes INTEGER NOT NULL,
              adapter TEXT
            );
            CREATE TABLE IF NOT EXISTS sessions (
              id INTEGER PRIMARY KEY,
              process_id INTEGER NOT NULL REFERENCES processes(id),
              started_at INTEGER NOT NULL,
              ended_at INTEGER,
              peak_gpu REAL NOT NULL,
              avg_gpu REAL NOT NULL,
              peak_compute REAL NOT NULL,
              busiest TEXT NOT NULL,
              sample_count INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_samples_process_at ON samples(process_id, at);
            CREATE INDEX IF NOT EXISTS ix_sessions_open ON sessions(ended_at);
            """);
    }

    public void Begin() => _transaction = _connection.BeginTransaction();

    public void Commit()
    {
        _transaction?.Commit();
        _transaction?.Dispose();
        _transaction = null;
    }

    public void Rollback()
    {
        _transaction?.Rollback();
        _transaction?.Dispose();
        _transaction = null;
    }

    public long UpsertProcess(ProcessDetails details)
    {
        var started = details.StartedAt.ToUnixTimeMilliseconds();
        using (var insert = Command("""
            INSERT INTO processes (pid, started_at, name, path, command_line)
            VALUES ($pid, $started, $name, $path, $cmd)
            ON CONFLICT(pid, started_at) DO UPDATE SET
              name = excluded.name,
              path = COALESCE(excluded.path, processes.path),
              command_line = COALESCE(excluded.command_line, processes.command_line);
            """))
        {
            insert.Parameters.AddWithValue("$pid", details.Pid);
            insert.Parameters.AddWithValue("$started", started);
            insert.Parameters.AddWithValue("$name", details.Name);
            insert.Parameters.AddWithValue("$path", (object?)details.Path ?? DBNull.Value);
            insert.Parameters.AddWithValue("$cmd", (object?)details.CommandLine ?? DBNull.Value);
            insert.ExecuteNonQuery();
        }

        using var find = Command("SELECT id FROM processes WHERE pid = $pid AND started_at = $started");
        find.Parameters.AddWithValue("$pid", details.Pid);
        find.Parameters.AddWithValue("$started", started);
        return (long)find.ExecuteScalar()!;
    }

    public long InsertSession(long processId, SessionStats stats)
    {
        using (var command = Command("""
            INSERT INTO sessions (process_id, started_at, ended_at, peak_gpu, avg_gpu, peak_compute, busiest, sample_count)
            VALUES ($process, $started, NULL, $peak, $avg, $peakCompute, $busiest, $count)
            """))
        {
            command.Parameters.AddWithValue("$process", processId);
            command.Parameters.AddWithValue("$started", stats.StartedAt.ToUnixTimeMilliseconds());
            command.Parameters.AddWithValue("$peak", stats.PeakGpu);
            command.Parameters.AddWithValue("$avg", stats.AverageGpu);
            command.Parameters.AddWithValue("$peakCompute", stats.PeakCompute);
            command.Parameters.AddWithValue("$busiest", stats.Busiest);
            command.Parameters.AddWithValue("$count", stats.SampleCount);
            command.ExecuteNonQuery();
        }

        using var id = Command("SELECT last_insert_rowid()");
        return (long)id.ExecuteScalar()!;
    }

    public void UpdateSession(long sessionId, SessionStats stats, DateTimeOffset? endedAt)
    {
        using var command = Command("""
            UPDATE sessions
            SET peak_gpu = $peak,
                avg_gpu = $avg,
                peak_compute = $peakCompute,
                busiest = $busiest,
                sample_count = $count,
                ended_at = $ended
            WHERE id = $id
            """);
        command.Parameters.AddWithValue("$id", sessionId);
        command.Parameters.AddWithValue("$peak", stats.PeakGpu);
        command.Parameters.AddWithValue("$avg", stats.AverageGpu);
        command.Parameters.AddWithValue("$peakCompute", stats.PeakCompute);
        command.Parameters.AddWithValue("$busiest", stats.Busiest);
        command.Parameters.AddWithValue("$count", stats.SampleCount);
        command.Parameters.AddWithValue("$ended", endedAt is null ? DBNull.Value : endedAt.Value.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    public void InsertSample(long processId, DateTimeOffset at, ProcessGpuSnapshot snapshot)
    {
        using var command = Command("""
            INSERT INTO samples (
              process_id, at, gpu_max, compute, three_d, video, copy, other, busiest,
              dedicated_bytes, shared_bytes, adapter)
            VALUES (
              $process, $at, $gpu, $compute, $threeD, $video, $copy, $other, $busiest,
              $dedicated, $shared, $adapter)
            """);
        command.Parameters.AddWithValue("$process", processId);
        command.Parameters.AddWithValue("$at", at.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$gpu", snapshot.GpuMax);
        command.Parameters.AddWithValue("$compute", snapshot.Compute);
        command.Parameters.AddWithValue("$threeD", snapshot.ThreeD);
        command.Parameters.AddWithValue("$video", snapshot.Video);
        command.Parameters.AddWithValue("$copy", snapshot.Copy);
        command.Parameters.AddWithValue("$other", snapshot.Other);
        command.Parameters.AddWithValue("$busiest", snapshot.Busiest);
        command.Parameters.AddWithValue("$dedicated", snapshot.DedicatedBytes);
        command.Parameters.AddWithValue("$shared", snapshot.SharedBytes);
        command.Parameters.AddWithValue("$adapter", snapshot.AdapterText);
        command.ExecuteNonQuery();
    }

    public void CloseOpenSessions(DateTimeOffset endedAt)
    {
        using var command = Command("UPDATE sessions SET ended_at = $at WHERE ended_at IS NULL");
        command.Parameters.AddWithValue("$at", endedAt.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    public void Purge(DateTimeOffset cutoff)
    {
        var ms = cutoff.ToUnixTimeMilliseconds();
        Execute("DELETE FROM samples WHERE at < $cutoff", ("$cutoff", ms));
        Execute("DELETE FROM sessions WHERE ended_at IS NOT NULL AND ended_at < $cutoff", ("$cutoff", ms));
        Execute("""
            DELETE FROM processes
            WHERE id NOT IN (SELECT process_id FROM samples)
              AND id NOT IN (SELECT process_id FROM sessions)
            """);
    }

    public long CountSamples() => Count("SELECT COUNT(*) FROM samples");

    public long CountSessions() => Count("SELECT COUNT(*) FROM sessions");

    public long CountProcesses() => Count("SELECT COUNT(*) FROM processes");

    public IReadOnlyList<LiveRow> QueryLive(DateTimeOffset now)
    {
        using var command = Command("""
            SELECT s.id, s.started_at, p.pid, p.name, p.path, p.command_line,
                   sm.at, sm.gpu_max, sm.busiest, sm.dedicated_bytes, sm.shared_bytes, sm.adapter
            FROM sessions s
            JOIN processes p ON p.id = s.process_id
            JOIN samples sm ON sm.id = (
                SELECT s2.id FROM samples s2
                WHERE s2.process_id = s.process_id AND s2.at >= s.started_at
                ORDER BY s2.at DESC
                LIMIT 1)
            WHERE s.ended_at IS NULL
            """);
        var rows = new List<LiveRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var started = FromMs(reader.GetInt64(1));
            var running = now - started;
            if (running < TimeSpan.Zero)
                running = TimeSpan.Zero;
            rows.Add(new LiveRow
            {
                SessionId = reader.GetInt64(0),
                StartedAt = started,
                Pid = reader.GetInt32(2),
                Name = reader.GetString(3),
                Path = ReadString(reader, 4),
                CommandLine = ReadString(reader, 5),
                SampledAt = FromMs(reader.GetInt64(6)),
                GpuPercent = reader.GetDouble(7),
                Engine = reader.GetString(8),
                DedicatedBytes = reader.GetInt64(9),
                SharedBytes = reader.GetInt64(10),
                Adapter = ReadString(reader, 11),
                RunningForDuration = running
            });
        }

        return rows;
    }

    public IReadOnlyList<HistoryRow> QueryHistory(DateTimeOffset now)
    {
        using var command = Command("""
            SELECT s.id, s.started_at, s.ended_at, s.peak_gpu, s.avg_gpu, s.busiest,
                   p.name, p.path, p.command_line
            FROM sessions s
            JOIN processes p ON p.id = s.process_id
            ORDER BY s.started_at DESC
            """);
        var rows = new List<HistoryRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var started = FromMs(reader.GetInt64(1));
            DateTimeOffset? ended = reader.IsDBNull(2) ? null : FromMs(reader.GetInt64(2));
            var length = (ended ?? now) - started;
            if (length < TimeSpan.Zero)
                length = TimeSpan.Zero;
            rows.Add(new HistoryRow
            {
                SessionId = reader.GetInt64(0),
                StartedAt = started,
                EndedAt = ended,
                PeakGpu = reader.GetDouble(3),
                AverageGpu = reader.GetDouble(4),
                Engine = reader.GetString(5),
                Name = reader.GetString(6),
                Path = ReadString(reader, 7),
                CommandLine = ReadString(reader, 8),
                Length = length
            });
        }

        return rows;
    }

    public IReadOnlyList<ChartPoint> QueryChart(long sessionId, int maxPoints = 400)
    {
        using var command = Command("""
            SELECT sm.at, sm.gpu_max, sm.compute
            FROM sessions s
            JOIN samples sm ON sm.process_id = s.process_id
             AND sm.at >= s.started_at
             AND (s.ended_at IS NULL OR sm.at <= s.ended_at)
            WHERE s.id = $id
            ORDER BY sm.at
            """);
        command.Parameters.AddWithValue("$id", sessionId);
        var points = new List<ChartPoint>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            points.Add(new ChartPoint(FromMs(reader.GetInt64(0)), reader.GetDouble(1), reader.GetDouble(2)));
        }

        return Bucket(points, maxPoints);
    }

    public IReadOnlyList<SustainedUse> ReadCurrentStreaks(double threshold, TimeSpan maxGap)
    {
        var sessions = OpenSessions();
        var uses = new List<SustainedUse>();
        foreach (var session in sessions)
        {
            AddStreak(uses, session, "compute", EngineClass.Compute, threshold, maxGap);
            AddStreak(uses, session, "three_d", EngineClass.ThreeD, threshold, maxGap);
        }

        return uses;
    }

    public void Dispose() => _connection.Dispose();

    private void AddStreak(
        List<SustainedUse> uses,
        OpenSessionRow session,
        string column,
        EngineClass engine,
        double threshold,
        TimeSpan maxGap)
    {
        if (column is not ("compute" or "three_d"))
            throw new ArgumentOutOfRangeException(nameof(column));

        long latestAt;
        double percent;
        using (var latest = Command($"""
            SELECT at, {column}
            FROM samples
            WHERE process_id = $pid AND at >= $start
            ORDER BY at DESC
            LIMIT 1
            """))
        {
            latest.Parameters.AddWithValue("$pid", session.ProcessId);
            latest.Parameters.AddWithValue("$start", session.StartedAtMs);
            using var latestReader = latest.ExecuteReader();
            if (!latestReader.Read())
                return;

            latestAt = latestReader.GetInt64(0);
            percent = latestReader.GetDouble(1);
        }

        if (percent < threshold)
            return;

        long? dip = Scalar($"""
            SELECT MAX(at) FROM samples
            WHERE process_id = $pid AND at >= $start AND {column} < $threshold
            """, session, threshold);
        long? gap = Scalar("""
            SELECT MAX(at) FROM (
                SELECT at, at - LAG(at) OVER (ORDER BY at) AS gap
                FROM samples
                WHERE process_id = $pid AND at >= $start
            ) q
            WHERE gap > $gap
            """, session, threshold, maxGap.TotalMilliseconds);

        long startInclusive;
        if (gap is not null && (dip is null || gap > dip))
            startInclusive = gap.Value;
        else if (dip is not null)
            startInclusive = dip.Value + 1;
        else
            startInclusive = session.StartedAtMs;

        var first = Scalar($"""
            SELECT MIN(at) FROM samples
            WHERE process_id = $pid AND at >= $start AND at >= $from AND {column} >= $threshold
            """, session, threshold, from: startInclusive);
        if (first is null)
            return;

        var duration = TimeSpan.FromMilliseconds(Math.Max(0, latestAt - first.Value));
        uses.Add(new SustainedUse(session.Name, session.Path, engine, percent, duration));
    }

    private List<OpenSessionRow> OpenSessions()
    {
        using var command = Command("""
            SELECT s.process_id, s.started_at, p.name, p.path
            FROM sessions s
            JOIN processes p ON p.id = s.process_id
            WHERE s.ended_at IS NULL
            """);
        var rows = new List<OpenSessionRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new OpenSessionRow(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        }

        return rows;
    }

    private long? Scalar(string sql, OpenSessionRow session, double threshold, double? gapMs = null, long? from = null)
    {
        using var command = Command(sql);
        command.Parameters.AddWithValue("$pid", session.ProcessId);
        command.Parameters.AddWithValue("$start", session.StartedAtMs);
        command.Parameters.AddWithValue("$threshold", threshold);
        command.Parameters.AddWithValue("$gap", gapMs ?? 0);
        command.Parameters.AddWithValue("$from", from ?? 0);
        var value = command.ExecuteScalar();
        if (value is null or DBNull)
            return null;
        return (long)value;
    }

    private long Count(string sql)
    {
        using var command = Command(sql);
        return (long)command.ExecuteScalar()!;
    }

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var command = Command(sql);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    private SqliteCommand Command(string sql)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = _transaction;
        return command;
    }

    private static string ReadString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);

    private static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    private static List<ChartPoint> Bucket(List<ChartPoint> points, int maxPoints)
    {
        if (points.Count <= maxPoints)
            return points;

        var size = (int)Math.Ceiling(points.Count / (double)maxPoints);
        var result = new List<ChartPoint>(maxPoints);
        for (var i = 0; i < points.Count; i += size)
        {
            var peak = points[i];
            var end = Math.Min(points.Count, i + size);
            for (var j = i + 1; j < end; j++)
            {
                if (points[j].GpuPercent > peak.GpuPercent)
                    peak = points[j];
            }

            result.Add(peak);
        }

        return result;
    }

    private readonly record struct OpenSessionRow(long ProcessId, long StartedAtMs, string Name, string? Path);
}
