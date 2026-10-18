using GpuLog.Core;

namespace GpuLog.Core.Tests;

public class DatabaseTests
{
    [Fact]
    public void Recorder_WritesLiveRowWithPath()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var at = DateTimeOffset.UnixEpoch.AddHours(1);
        recorder.Record(
            at,
            [Snap(8, compute: 40, dedicated: 4096)],
            Map(Details(8, "editor.exe", @"C:\Tools\editor.exe", "editor.exe --project")),
            new WatchSettings());

        var live = Assert.Single(db.QueryLive(at));
        Assert.Equal("editor.exe", live.Name);
        Assert.Equal(@"C:\Tools\editor.exe", live.Path);
        Assert.Equal("editor.exe --project", live.CommandLine);
        Assert.Equal(40, live.GpuPercent);
        Assert.Equal("Compute", live.Engine);
        Assert.Equal(4096, live.DedicatedBytes);
        var point = Assert.Single(db.QueryChart(live.SessionId));
        Assert.Equal(40, point.GpuPercent);
        Assert.Equal(40, point.ComputePercent);

        using var viewer = new LogDatabase(Path.Combine(dir.Path, "gpulog.db"), readOnly: true);
        Assert.Equal("editor.exe", Assert.Single(viewer.QueryLive(at)).Name);
        Assert.ThrowsAny<Exception>(() => viewer.InsertSample(1, at, Snap(1, compute: 10)));
    }

    [Fact]
    public void Recorder_PidReuseStartsANewSession()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var settings = new WatchSettings();
        var first = DateTimeOffset.UnixEpoch.AddHours(2);
        var second = first.AddMinutes(1);
        recorder.Record(first, [Snap(4, compute: 80)], Map(Details(4, "old.exe", @"C:\old.exe", null, 1)), settings);
        recorder.Record(second, [Snap(4, compute: 70)], Map(Details(4, "new.exe", @"C:\new.exe", null, 2)), settings);

        Assert.Equal(2, db.CountProcesses());
        Assert.Equal(2, db.CountSamples());
        var history = db.QueryHistory(second);
        Assert.Contains(history, row => row.Name == "old.exe" && row.EndedAt == second);
        Assert.Contains(history, row => row.Name == "new.exe" && row.EndedAt is null);
        Assert.Equal("new.exe", Assert.Single(db.QueryLive(second)).Name);
    }

    [Fact]
    public void Streak_FlagsTenMinutesOfCompute()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var settings = new WatchSettings();
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var details = Map(Details(3, "xmrig.exe", @"C:\Temp\xmrig.exe", null));
        for (var minute = 0; minute <= 10; minute++)
            recorder.Record(start.AddMinutes(minute), [Snap(3, compute: 90)], details, settings);

        var now = start.AddMinutes(10);
        var text = SuspicionSummary.Describe(db.ReadCurrentStreaks(70, TimeSpan.FromMinutes(3)), settings).Text;
        Assert.Contains("xmrig.exe has held GPU Compute at about 90% for 10 minutes", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Streak_ResetsAfterADipAndAfterAGap()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var settings = new WatchSettings();
        var start = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        var details = Map(Details(3, "xmrig.exe", @"C:\Temp\xmrig.exe", null));
        for (var minute = 0; minute <= 10; minute++)
            recorder.Record(start.AddMinutes(minute), [Snap(3, compute: 90)], details, settings);
        recorder.Record(start.AddMinutes(11), [Snap(3, compute: 40)], details, settings);
        recorder.Record(start.AddMinutes(12), [Snap(3, compute: 95)], details, settings);
        recorder.Record(start.AddMinutes(13), [Snap(3, compute: 95)], details, settings);

        var dipped = SuspicionSummary.Describe(
            db.ReadCurrentStreaks(70, TimeSpan.FromMinutes(3)),
            settings);
        Assert.Equal(SuspicionKind.Quiet, dipped.Kind);

        recorder.Record(start.AddHours(2), [Snap(3, compute: 99)], details, settings);
        var gapped = SuspicionSummary.Describe(
            db.ReadCurrentStreaks(70, TimeSpan.FromMinutes(3)),
            settings);
        Assert.Equal(SuspicionKind.Quiet, gapped.Kind);
    }

    [Fact]
    public void Streak_ReportsLongGraphicsUse()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var settings = new WatchSettings();
        var start = new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero);
        var details = Map(Details(9, "game.exe", @"D:\Games\game.exe", null));
        for (var minute = 0; minute <= 10; minute++)
            recorder.Record(start.AddMinutes(minute), [Snap(9, threeD: 92)], details, settings);

        var report = SuspicionSummary.Describe(
            db.ReadCurrentStreaks(70, TimeSpan.FromMinutes(3)),
            settings);
        Assert.Equal(SuspicionKind.Graphics, report.Kind);
        Assert.Contains("game.exe", report.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Retention_DeletesOldSamplesAndClosedSessions()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var settings = new WatchSettings { RetentionDays = 14 };
        var old = DateTimeOffset.UtcNow.AddDays(-20);
        var details = Map(Details(5, "old.exe", @"C:\old.exe", null));
        recorder.Record(old, [Snap(5, compute: 80)], details, settings);
        recorder.Record(old.AddSeconds(5), [], details, settings);
        recorder.Record(old.AddSeconds(10), [], details, settings);
        recorder.Record(old.AddSeconds(15), [], details, settings);
        Assert.Equal(1, db.CountSamples());
        Assert.Equal(1, db.CountSessions());

        db.Purge(DateTimeOffset.UtcNow.AddDays(-14));

        Assert.Equal(0, db.CountSamples());
        Assert.Equal(0, db.CountSessions());
        Assert.Equal(0, db.CountProcesses());
    }

    [Fact]
    public void StartupClose_EndsSessionsLeftOpen()
    {
        using var dir = new TempDir();
        using var db = Open(dir);
        var recorder = new GpuLogRecorder(db);
        var at = DateTimeOffset.UnixEpoch.AddDays(1);
        recorder.Record(at, [Snap(2, compute: 20)], Map(Details(2, "app.exe", @"C:\app.exe", null)), new WatchSettings());
        db.CloseOpenSessions(at.AddMinutes(5));

        var row = Assert.Single(db.QueryHistory(at.AddMinutes(5)));
        Assert.Equal(at.AddMinutes(5), row.EndedAt);
        Assert.Empty(db.QueryLive(at.AddMinutes(5)));
    }

    private static LogDatabase Open(TempDir dir)
    {
        var db = new LogDatabase(Path.Combine(dir.Path, "gpulog.db"));
        db.EnsureCreated();
        return db;
    }

    private static ProcessGpuSnapshot Snap(int pid, double compute = 0, double threeD = 0, long dedicated = 0) =>
        new(pid, "0x00000000_0x00000001", "GPU", compute, threeD, 0, 0, 0, dedicated, 0);

    private static ProcessDetails Details(int pid, string name, string path, string? commandLine, long startMs = 1000) =>
        new(pid, DateTimeOffset.FromUnixTimeMilliseconds(startMs), name, path, commandLine);

    private static Dictionary<int, ProcessDetails> Map(ProcessDetails details) =>
        new() { [details.Pid] = details };

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gpulog-tests", Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // The next test uses its own directory. A locked WAL file is not a product failure.
            }
        }
    }
}
