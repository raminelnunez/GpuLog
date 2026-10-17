using GpuLog.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GpuLog.Service;

internal sealed class SamplerWorker : BackgroundService
{
    private readonly ILogger<SamplerWorker> _logger;

    public SamplerWorker(ILogger<SamplerWorker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(GpuPaths.DataDirectory);
        var settings = new SettingsStore(GpuPaths.SettingsPath);
        settings.Load();
        using var database = new LogDatabase(GpuPaths.DatabasePath);
        database.EnsureCreated();
        database.CloseOpenSessions(DateTimeOffset.UtcNow);
        var recorder = new GpuLogRecorder(database);
        var inspector = new ProcessInspector();
        PdhGpuSampler? sampler = null;
        var openFailures = 0;
        IReadOnlyDictionary<string, string> adapters = new Dictionary<string, string>();
        var adaptersReadAt = DateTimeOffset.MinValue;
        _logger.LogInformation("GpuLog watcher started.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                settings.LoadIfChanged();
                var interval = TimeSpan.FromSeconds(settings.Current.SampleIntervalSeconds);
                try
                {
                    if (sampler is null)
                    {
                        try
                        {
                            sampler = PdhGpuSampler.Create();
                            openFailures = 0;
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
                        {
                            openFailures++;
                            if (openFailures == 1 || openFailures % 12 == 0)
                                _logger.LogWarning(ex, "GPU counters are not available.");
                            WatchFiles.WriteStatus(GpuPaths.StatusPath, GpuPaths.MissingCountersMessage);
                        }
                    }

                    if (sampler is not null)
                    {
                        if (!sampler.TryRead(out var engines, out var memory, out var readError))
                        {
                            if (readError is not null)
                            {
                                _logger.LogWarning("GPU read failed: {Error}", readError);
                                WatchFiles.WriteStatus(GpuPaths.StatusPath, readError);
                                sampler.Dispose();
                                sampler = null;
                            }
                        }
                        else
                        {
                            var now = DateTimeOffset.UtcNow;
                            if (now - adaptersReadAt > TimeSpan.FromMinutes(1))
                            {
                                adapters = AdapterCatalog.Read();
                                adaptersReadAt = now;
                            }

                            var snapshots = SampleAggregator.Aggregate(engines, memory, adapters);
                            var details = inspector.Resolve(snapshots.Select(snapshot => snapshot.Pid));
                            recorder.Record(now, snapshots, details, settings.Current);
                            WatchFiles.WriteHeartbeat(GpuPaths.HeartbeatPath, now);
                            WatchFiles.WriteStatus(GpuPaths.StatusPath, WatchFiles.OkStatus);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "GPU sample failed.");
                    WatchFiles.WriteStatus(GpuPaths.StatusPath, "The watcher hit an error and will try again.");
                    sampler?.Dispose();
                    sampler = null;
                }

                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The service is stopping.
        }
        finally
        {
            sampler?.Dispose();
        }
    }
}
