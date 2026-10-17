using Microsoft.Extensions.Logging;

namespace GpuLog.Service;

internal sealed class RollingFileLoggerProvider : ILoggerProvider
{
    private readonly string _path;

    public RollingFileLoggerProvider(string path) => _path = path;

    public ILogger CreateLogger(string categoryName) => new RollingFileLogger(_path, categoryName);

    public void Dispose()
    {
    }
}

internal sealed class RollingFileLogger : ILogger
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();
    private readonly string _path;
    private readonly string _category;

    public RollingFileLogger(string path, string category)
    {
        _path = path;
        _category = category;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
            return;

        try
        {
            var line = $"{DateTimeOffset.UtcNow:O} [{logLevel}] {_category}: {formatter(state, exception)}";
            if (exception is not null)
                line += Environment.NewLine + exception;
            lock (Gate)
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
                    Rotate();
                File.AppendAllText(_path, line + Environment.NewLine);
            }
        }
        catch (IOException)
        {
            // A log failure must not stop the watcher.
        }
    }

    private void Rotate()
    {
        var third = _path + ".3";
        var second = _path + ".2";
        var first = _path + ".1";
        if (File.Exists(third))
            File.Delete(third);
        if (File.Exists(second))
            File.Move(second, third);
        if (File.Exists(first))
            File.Move(first, second);
        if (File.Exists(_path))
            File.Move(_path, first);
    }
}
