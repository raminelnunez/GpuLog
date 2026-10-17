namespace GpuLog.Core;

public static class GpuPaths
{
    public const string ServiceName = "GpuLog";
    public const string DisplayName = "GpuLog";
    public const string ServiceDescription = "Records which programs are using the GPU.";
    public const string ViewerFileName = "GpuLog.exe";
    public const string ServiceFileName = "GpuLogService.exe";
    public const string MissingCountersMessage =
        "This PC did not report GPU counters. Windows 10 1809 or newer is required.";

    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GpuLog");

    public static string DatabasePath => Path.Combine(DataDirectory, "gpulog.db");

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    public static string HeartbeatPath => Path.Combine(DataDirectory, "heartbeat.txt");

    public static string StatusPath => Path.Combine(DataDirectory, "status.txt");

    public static string LogPath => Path.Combine(DataDirectory, "service.log");

    public static string InstallLogPath => Path.Combine(DataDirectory, "install.log");

    public static string InstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GpuLog");

    public static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Microsoft",
        "Windows",
        "Start Menu",
        "Programs",
        "GpuLog.lnk");
}

public static class ServiceControlCommands
{
    public static string Create(string exePath) =>
        $"create {GpuPaths.ServiceName} binPath= \"{exePath}\" start= auto DisplayName= \"{GpuPaths.DisplayName}\"";

    public static string Config(string exePath) =>
        $"config {GpuPaths.ServiceName} binPath= \"{exePath}\" start= auto DisplayName= \"{GpuPaths.DisplayName}\"";

    public static string Description() =>
        $"description {GpuPaths.ServiceName} \"{GpuPaths.ServiceDescription}\"";

    public static string Failure() =>
        $"failure {GpuPaths.ServiceName} reset= 86400 actions= restart/5000/restart/5000/restart/5000";

    public static string Start() => $"start {GpuPaths.ServiceName}";

    public static string Stop() => $"stop {GpuPaths.ServiceName}";

    public static string Query() => $"query {GpuPaths.ServiceName}";

    public static string Delete() => $"delete {GpuPaths.ServiceName}";
}

public static class WatchFiles
{
    public const string OkStatus = "ok";

    public static void WriteHeartbeat(string path, DateTimeOffset at)
    {
        Write(path, at.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static DateTimeOffset? ReadHeartbeat(string path)
    {
        if (!File.Exists(path))
            return null;

        var text = File.ReadAllText(path).Trim();
        return long.TryParse(text, out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
    }

    public static void WriteStatus(string path, string status) => Write(path, status.Trim());

    public static string ReadStatus(string path)
    {
        if (!File.Exists(path))
            return OkStatus;

        var text = File.ReadAllText(path).Trim();
        return text.Length == 0 ? OkStatus : text;
    }

    public static void WriteInstallLog(string path, string message) => Write(path, message.Trim());

    public static string? ReadInstallLog(string path) =>
        File.Exists(path) ? File.ReadAllText(path).Trim() : null;

    private static void Write(string path, string text)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, text);
    }
}
