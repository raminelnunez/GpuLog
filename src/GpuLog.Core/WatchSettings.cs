using System.Text.Json;

namespace GpuLog.Core;

public sealed class WatchSettings
{
    public int SampleIntervalSeconds { get; set; } = 5;
    public int RetentionDays { get; set; } = 14;
    public double FlagGpuPercent { get; set; } = 70;
    public int FlagMinutes { get; set; } = 10;

    public static WatchSettings Default { get; } = new();

    public static WatchSettings Normalize(WatchSettings? settings)
    {
        settings ??= new WatchSettings();
        settings.SampleIntervalSeconds = Math.Clamp(settings.SampleIntervalSeconds, 1, 60);
        settings.RetentionDays = Math.Clamp(settings.RetentionDays, 1, 365);
        settings.FlagGpuPercent = Math.Clamp(settings.FlagGpuPercent, 1, 100);
        settings.FlagMinutes = Math.Clamp(settings.FlagMinutes, 1, 1440);
        return settings;
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string _path;
    private DateTime _lastWrite = DateTime.MinValue;

    public SettingsStore(string path) => _path = path;

    public WatchSettings Current { get; private set; } = new();

    public void Load()
    {
        if (!File.Exists(_path))
        {
            Current = new WatchSettings();
            return;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<WatchSettings>(File.ReadAllText(_path), JsonOptions);
            Current = WatchSettings.Normalize(parsed);
            _lastWrite = File.GetLastWriteTimeUtc(_path);
        }
        catch (JsonException)
        {
            _lastWrite = File.GetLastWriteTimeUtc(_path);
        }
        catch (IOException)
        {
            _lastWrite = File.GetLastWriteTimeUtc(_path);
        }
    }

    public void LoadIfChanged()
    {
        if (!File.Exists(_path))
            return;

        var write = File.GetLastWriteTimeUtc(_path);
        if (write != _lastWrite)
            Load();
    }

    public void Save(WatchSettings settings)
    {
        Current = WatchSettings.Normalize(settings);
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var copy = new WatchSettings
        {
            SampleIntervalSeconds = Current.SampleIntervalSeconds,
            RetentionDays = Current.RetentionDays,
            FlagGpuPercent = Current.FlagGpuPercent,
            FlagMinutes = Current.FlagMinutes
        };
        File.WriteAllText(_path, JsonSerializer.Serialize(copy, JsonOptions));
        _lastWrite = File.GetLastWriteTimeUtc(_path);
    }
}
