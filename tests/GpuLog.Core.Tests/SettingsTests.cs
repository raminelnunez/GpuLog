using GpuLog.Core;

namespace GpuLog.Core.Tests;

public class SettingsTests
{
    [Fact]
    public void Settings_RoundTripClampsAndReloads()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        var store = new SettingsStore(path);
        store.Save(new WatchSettings
        {
            SampleIntervalSeconds = 0,
            RetentionDays = 999,
            FlagGpuPercent = 150,
            FlagMinutes = 0
        });

        var json = File.ReadAllText(path);
        Assert.Contains("sampleIntervalSeconds", json, StringComparison.Ordinal);

        var loaded = new SettingsStore(path);
        loaded.Load();
        Assert.Equal(1, loaded.Current.SampleIntervalSeconds);
        Assert.Equal(365, loaded.Current.RetentionDays);
        Assert.Equal(100, loaded.Current.FlagGpuPercent);
        Assert.Equal(1, loaded.Current.FlagMinutes);

        File.WriteAllText(path, """
            {
              "sampleIntervalSeconds": 12,
              "retentionDays": 3,
              "flagGpuPercent": 80,
              "flagMinutes": 15
            }
            """);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        loaded.LoadIfChanged();
        Assert.Equal(12, loaded.Current.SampleIntervalSeconds);
        Assert.Equal(3, loaded.Current.RetentionDays);
        Assert.Equal(80, loaded.Current.FlagGpuPercent);
        Assert.Equal(15, loaded.Current.FlagMinutes);
    }

    [Fact]
    public void Settings_CorruptFileKeepsPreviousValues()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        var store = new SettingsStore(path);
        store.Load();
        Assert.Equal(5, store.Current.SampleIntervalSeconds);

        File.WriteAllText(path, "{");
        store.Load();
        Assert.Equal(5, store.Current.SampleIntervalSeconds);
        Assert.Equal(14, store.Current.RetentionDays);
    }

    [Fact]
    public void ServiceCommand_QuotesPathWithSpaces()
    {
        var args = ServiceControlCommands.Create(@"C:\Program Files\GpuLog\GpuLogService.exe");
        Assert.Contains(
            @"binPath= ""C:\Program Files\GpuLog\GpuLogService.exe""",
            args,
            StringComparison.Ordinal);
        Assert.StartsWith("create GpuLog ", args, StringComparison.Ordinal);
        Assert.Contains("GpuLog", ServiceControlCommands.Description(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heartbeat_RoundTrip()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "heartbeat.txt");
        var at = DateTimeOffset.UnixEpoch.AddHours(4);
        WatchFiles.WriteHeartbeat(path, at);
        Assert.Equal(at, WatchFiles.ReadHeartbeat(path));
        WatchFiles.WriteStatus(Path.Combine(dir.Path, "status.txt"), GpuPaths.MissingCountersMessage);
        Assert.Equal(GpuPaths.MissingCountersMessage, WatchFiles.ReadStatus(Path.Combine(dir.Path, "status.txt")));
        Assert.Equal(WatchFiles.OkStatus, WatchFiles.ReadStatus(Path.Combine(dir.Path, "missing.txt")));
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gpulog-tests", Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
