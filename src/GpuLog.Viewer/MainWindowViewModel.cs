using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.ServiceProcess;
using System.Windows.Input;
using GpuLog.Core;

namespace GpuLog.Viewer;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly SettingsStore _settingsStore;
    private readonly ObservableCollection<LiveRow> _liveRows = new();
    private readonly ObservableCollection<HistoryRow> _historyRows = new();
    private bool _refreshing;
    private bool _loading;
    private bool _serviceInstalled;
    private bool _showLightUse;
    private int _selectedTab;
    private string _liveSort = nameof(LiveRow.GpuPercent);
    private bool _liveDescending = true;
    private string _historySort = nameof(HistoryRow.StartedSort);
    private bool _historyDescending = true;
    private DateTimeOffset _installClicked;
    private LiveRow? _selectedLive;
    private HistoryRow? _selectedHistory;
    private string _banner = "GpuLog";
    private string _bannerKind = SuspicionKind.Quiet;
    private string _statusLine = "";
    private string _serviceState = "Not installed";
    private string _installMessage = "";
    private string _settingsMessage = "";
    private string _liveEmptyText = "Nothing is using the GPU above 5% right now.";
    private string _detailHeading = "Select a program to see how its GPU use changed.";
    private string _detailPath = "";
    private string _detailCommand = "";
    private string _detailAdapter = "";
    private bool _showDetail;
    private bool _hasDetailPath;
    private IReadOnlyList<ChartPoint> _chartPoints = [];

    public MainWindowViewModel()
    {
        _settingsStore = new SettingsStore(GpuPaths.SettingsPath);
        _settingsStore.Load();
        FlagGpuPercent = (decimal)_settingsStore.Current.FlagGpuPercent;
        FlagMinutes = _settingsStore.Current.FlagMinutes;
        SampleIntervalSeconds = _settingsStore.Current.SampleIntervalSeconds;
        RetentionDays = _settingsStore.Current.RetentionDays;
        InstallCommand = new RelayCommand(Install);
        SaveSettingsCommand = new RelayCommand(SaveSettings);
        StartCommand = new RelayCommand(() => RunService("--start"));
        StopCommand = new RelayCommand(() => RunService("--stop"));
        UninstallCommand = new RelayCommand(UninstallAsync);
        OpenFolderCommand = new RelayCommand(OpenFolder);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event Action? ExitRequested;

    public Func<Task<bool>>? ConfirmUninstall { get; set; }

    public ObservableCollection<LiveRow> LiveRows => _liveRows;

    public ObservableCollection<HistoryRow> HistoryRows => _historyRows;

    public ICommand InstallCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand UninstallCommand { get; }
    public ICommand OpenFolderCommand { get; }

    public decimal FlagGpuPercent { get; set; }
    public decimal FlagMinutes { get; set; }
    public decimal SampleIntervalSeconds { get; set; }
    public decimal RetentionDays { get; set; }

    public bool ShowMain => _serviceInstalled;
    public bool ShowInstall => !_serviceInstalled;
    public bool HasLiveRows => _liveRows.Count > 0;
    public bool HasHistoryRows => _historyRows.Count > 0;

    public string Banner
    {
        get => _banner;
        private set => Set(ref _banner, value);
    }

    public string BannerKind
    {
        get => _bannerKind;
        private set => Set(ref _bannerKind, value);
    }

    public string StatusLine
    {
        get => _statusLine;
        private set => Set(ref _statusLine, value);
    }

    public string ServiceState
    {
        get => _serviceState;
        private set => Set(ref _serviceState, value);
    }

    public string InstallMessage
    {
        get => _installMessage;
        private set => Set(ref _installMessage, value);
    }

    public string SettingsMessage
    {
        get => _settingsMessage;
        private set => Set(ref _settingsMessage, value);
    }

    public string LiveEmptyText
    {
        get => _liveEmptyText;
        private set => Set(ref _liveEmptyText, value);
    }

    public string DetailHeading
    {
        get => _detailHeading;
        private set => Set(ref _detailHeading, value);
    }

    public string DetailPath
    {
        get => _detailPath;
        private set => Set(ref _detailPath, value);
    }

    public string DetailCommand
    {
        get => _detailCommand;
        private set => Set(ref _detailCommand, value);
    }

    public string DetailAdapter
    {
        get => _detailAdapter;
        private set => Set(ref _detailAdapter, value);
    }

    public bool ShowDetail
    {
        get => _showDetail;
        private set => Set(ref _showDetail, value);
    }

    public bool HasDetailPath
    {
        get => _hasDetailPath;
        private set => Set(ref _hasDetailPath, value);
    }

    public IReadOnlyList<ChartPoint> ChartPoints
    {
        get => _chartPoints;
        private set => Set(ref _chartPoints, value);
    }

    public bool ShowLightUse
    {
        get => _showLightUse;
        set
        {
            if (!Set(ref _showLightUse, value))
                return;
            Refresh();
        }
    }

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (!Set(ref _selectedTab, value) || _loading)
                return;
            UpdateDetail();
        }
    }

    public LiveRow? SelectedLive
    {
        get => _selectedLive;
        set
        {
            if (!Set(ref _selectedLive, value) || _loading || _selectedTab != 0)
                return;
            UpdateDetail();
        }
    }

    public HistoryRow? SelectedHistory
    {
        get => _selectedHistory;
        set
        {
            if (!Set(ref _selectedHistory, value) || _loading || _selectedTab != 1)
                return;
            UpdateDetail();
        }
    }

    public void ToggleLiveSort(string member)
    {
        if (_liveSort == member)
            _liveDescending = !_liveDescending;
        else
        {
            _liveSort = member;
            _liveDescending = member is nameof(LiveRow.GpuPercent) or nameof(LiveRow.DedicatedBytes) or nameof(LiveRow.RunningTicks);
        }

        Refresh();
    }

    public void ToggleHistorySort(string member)
    {
        if (_historySort == member)
            _historyDescending = !_historyDescending;
        else
        {
            _historySort = member;
            _historyDescending = member is nameof(HistoryRow.PeakGpu)
                or nameof(HistoryRow.AverageGpu)
                or nameof(HistoryRow.LengthTicks)
                or nameof(HistoryRow.StartedSort)
                or nameof(HistoryRow.EndedSort);
        }

        Refresh();
    }

    public void Refresh()
    {
        if (_refreshing)
            return;

        _refreshing = true;
        try
        {
            ProbeService();
            if (!_serviceInstalled)
            {
                UpdateInstallMessage();
                return;
            }

            LoadData();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusLine = "Could not read the GPU log. " + ex.Message;
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ProbeService()
    {
        if (!OperatingSystem.IsWindows())
        {
            SetInstalled(false, "Not installed");
            return;
        }

        try
        {
            using var controller = new ServiceController(GpuPaths.ServiceName);
            SetInstalled(true, Describe(controller.Status));
        }
        catch (InvalidOperationException)
        {
            SetInstalled(false, "Not installed");
        }
    }

    private void SetInstalled(bool installed, string state)
    {
        var changed = _serviceInstalled != installed;
        _serviceInstalled = installed;
        ServiceState = state;
        if (changed)
        {
            Raise(nameof(ShowMain));
            Raise(nameof(ShowInstall));
        }
    }

    private void LoadData()
    {
        var now = DateTimeOffset.UtcNow;
        var settings = _settingsStore.Current;
        IReadOnlyList<LiveRow> live = [];
        IReadOnlyList<HistoryRow> history = [];
        IReadOnlyList<SustainedUse> streaks = [];
        if (File.Exists(GpuPaths.DatabasePath))
        {
            using var database = new LogDatabase(GpuPaths.DatabasePath, readOnly: true);
            live = database.QueryLive(now);
            history = database.QueryHistory(now);
            streaks = database.ReadCurrentStreaks(
                settings.FlagGpuPercent,
                TimeSpan.FromSeconds(Math.Max(settings.SampleIntervalSeconds, 5) * 3));
        }

        if (!ShowLightUse)
            live = live.Where(row => row.GpuPercent >= WatchLimits.LightUsePercent).ToList();

        var liveId = _selectedLive?.SessionId;
        var historyId = _selectedHistory?.SessionId;
        _loading = true;
        try
        {
            Replace(_liveRows, SortLive(live));
            Replace(_historyRows, SortHistory(history));
            SelectedLive = _liveRows.FirstOrDefault(row => row.SessionId == liveId);
            SelectedHistory = _historyRows.FirstOrDefault(row => row.SessionId == historyId);
        }
        finally
        {
            _loading = false;
        }

        Raise(nameof(HasLiveRows));
        Raise(nameof(HasHistoryRows));
        LiveEmptyText = ShowLightUse
            ? "Nothing is using the GPU right now."
            : "Nothing is using the GPU above 5% right now.";

        var status = WatchFiles.ReadStatus(GpuPaths.StatusPath);
        var beat = WatchFiles.ReadHeartbeat(GpuPaths.HeartbeatPath);
        if (!string.Equals(status, WatchFiles.OkStatus, StringComparison.OrdinalIgnoreCase))
        {
            Banner = status;
            BannerKind = "error";
            StatusLine = ServiceState;
        }
        else if (beat is null)
        {
            Banner = "Watching the GPU. Programs show up here when they use it.";
            BannerKind = SuspicionKind.Quiet;
            StatusLine = ServiceState + " Waiting for the first sample.";
        }
        else
        {
            var report = SuspicionSummary.Describe(streaks, settings);
            Banner = report.Text;
            BannerKind = report.Kind;
            var age = now - beat.Value;
            var when = age < TimeSpan.FromSeconds(15)
                ? "Last sample just now."
                : $"Last sample {DurationFormat.Format(age)} ago.";
            StatusLine = ServiceState + " " + when;
        }

        UpdateDetail();
    }

    private void UpdateDetail()
    {
        if (_selectedTab == 0 && _selectedLive is { } live)
        {
            Show(live.SessionId, live.Name, live.Path, live.CommandLine, live.Adapter);
            return;
        }

        if (_selectedTab == 1 && _selectedHistory is { } history)
        {
            Show(history.SessionId, history.Name, history.Path, history.CommandLine, "");
            return;
        }

        ShowDetail = false;
        HasDetailPath = false;
        DetailHeading = "Select a program to see how its GPU use changed.";
        DetailPath = "";
        DetailCommand = "";
        DetailAdapter = "";
        ChartPoints = [];
    }

    private void Show(long sessionId, string name, string path, string commandLine, string adapter)
    {
        DetailHeading = name;
        DetailPath = string.IsNullOrWhiteSpace(path) ? "Path not available." : path;
        DetailCommand = string.IsNullOrWhiteSpace(commandLine) ? "Command line not available." : commandLine;
        DetailAdapter = string.IsNullOrWhiteSpace(adapter) ? "" : adapter;
        HasDetailPath = !string.IsNullOrWhiteSpace(path);
        ShowDetail = true;
        ChartPoints = LoadChart(sessionId);
    }

    private static IReadOnlyList<ChartPoint> LoadChart(long sessionId)
    {
        if (!File.Exists(GpuPaths.DatabasePath))
            return [];

        using var database = new LogDatabase(GpuPaths.DatabasePath, readOnly: true);
        return database.QueryChart(sessionId);
    }

    private void UpdateInstallMessage()
    {
        if (_installClicked == default)
            return;

        var path = GpuPaths.InstallLogPath;
        if (!File.Exists(path))
            return;

        if (File.GetLastWriteTimeUtc(path) >= _installClicked.UtcDateTime.AddSeconds(-2))
            InstallMessage = File.ReadAllText(path).Trim();
    }

    private void Install()
    {
        try
        {
            _installClicked = DateTimeOffset.UtcNow;
            Note("Approve the Windows prompt. This window will show GPU use when the service is installed.");
            using var process = ServiceLauncher.Launch("--install");
            process.WaitForExit();
            var log = WatchFiles.ReadInstallLog(GpuPaths.InstallLogPath);
            if (!string.IsNullOrWhiteSpace(log))
                Note(log);
            Refresh();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Note("The Windows approval was cancelled.");
        }
        catch (Exception ex)
        {
            Note(ex.Message);
        }
    }

    private void Note(string message)
    {
        InstallMessage = message;
        SettingsMessage = message;
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(new WatchSettings
            {
                FlagGpuPercent = (double)FlagGpuPercent,
                FlagMinutes = (int)FlagMinutes,
                SampleIntervalSeconds = (int)SampleIntervalSeconds,
                RetentionDays = (int)RetentionDays
            });
            FlagGpuPercent = (decimal)_settingsStore.Current.FlagGpuPercent;
            FlagMinutes = _settingsStore.Current.FlagMinutes;
            SampleIntervalSeconds = _settingsStore.Current.SampleIntervalSeconds;
            RetentionDays = _settingsStore.Current.RetentionDays;
            Raise(nameof(FlagGpuPercent));
            Raise(nameof(FlagMinutes));
            Raise(nameof(SampleIntervalSeconds));
            Raise(nameof(RetentionDays));
            SettingsMessage = "Saved. The watcher picks this up on its next check.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SettingsMessage = "Could not save settings. " + ex.Message;
        }
    }

    private void RunService(string arguments)
    {
        try
        {
            using var process = ServiceLauncher.Launch(arguments);
            process.WaitForExit();
            SettingsMessage = WatchFiles.ReadInstallLog(GpuPaths.InstallLogPath) ?? "";
            Refresh();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            SettingsMessage = "The Windows approval was cancelled.";
        }
        catch (Exception ex)
        {
            SettingsMessage = ex.Message;
        }
    }

    private async Task UninstallAsync()
    {
        if (ConfirmUninstall is not null && !await ConfirmUninstall())
            return;

        try
        {
            using var process = ServiceLauncher.Launch("--uninstall");
            await process.WaitForExitAsync();
            ExitRequested?.Invoke();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            SettingsMessage = "The Windows approval was cancelled.";
        }
        catch (Exception ex)
        {
            SettingsMessage = ex.Message;
        }
    }

    private void OpenFolder()
    {
        var path = _selectedTab == 1 ? _selectedHistory?.Path : _selectedLive?.Path;
        if (!string.IsNullOrWhiteSpace(path))
            ServiceLauncher.ShowInExplorer(path);
    }

    private IEnumerable<LiveRow> SortLive(IEnumerable<LiveRow> rows)
    {
        Func<LiveRow, object> key = _liveSort switch
        {
            nameof(LiveRow.Name) => row => row.Name,
            nameof(LiveRow.Engine) => row => row.Engine,
            nameof(LiveRow.DedicatedBytes) => row => row.DedicatedBytes,
            nameof(LiveRow.RunningTicks) => row => row.RunningTicks,
            nameof(LiveRow.Path) => row => row.Path,
            _ => row => row.GpuPercent
        };
        return _liveDescending ? rows.OrderByDescending(key) : rows.OrderBy(key);
    }

    private IEnumerable<HistoryRow> SortHistory(IEnumerable<HistoryRow> rows)
    {
        Func<HistoryRow, object> key = _historySort switch
        {
            nameof(HistoryRow.Name) => row => row.Name,
            nameof(HistoryRow.EndedSort) => row => row.EndedSort,
            nameof(HistoryRow.LengthTicks) => row => row.LengthTicks,
            nameof(HistoryRow.PeakGpu) => row => row.PeakGpu,
            nameof(HistoryRow.AverageGpu) => row => row.AverageGpu,
            nameof(HistoryRow.Engine) => row => row.Engine,
            nameof(HistoryRow.Path) => row => row.Path,
            _ => row => row.StartedSort
        };
        return _historyDescending ? rows.OrderByDescending(key) : rows.OrderBy(key);
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> rows)
    {
        target.Clear();
        foreach (var row in rows)
            target.Add(row);
    }

    private static string Describe(ServiceControllerStatus status) => status switch
    {
        ServiceControllerStatus.Running => "The watcher is running.",
        ServiceControllerStatus.Stopped => "The watcher is stopped.",
        ServiceControllerStatus.StartPending => "The watcher is starting.",
        ServiceControllerStatus.StopPending => "The watcher is stopping.",
        ServiceControllerStatus.Paused => "The watcher is paused.",
        _ => "The watcher is " + status.ToString().ToLowerInvariant() + "."
    };

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
