using Avalonia.Controls;
using Avalonia.Threading;

namespace GpuLog.Viewer;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainWindowViewModel();
        _viewModel.ExitRequested += Close;
        _viewModel.ConfirmUninstall = () => Confirm.Ask(this, "Remove the GpuLog service? The GPU history stays on this PC.");
        DataContext = _viewModel;
        _viewModel.Refresh();
        ApplyBanner();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) =>
        {
            _viewModel.Refresh();
            ApplyBanner();
        };
        _timer.Start();
    }

    private void OnLiveSorting(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (!string.IsNullOrEmpty(e.Column.SortMemberPath))
            _viewModel.ToggleLiveSort(e.Column.SortMemberPath);
    }

    private void OnHistorySorting(object? sender, DataGridColumnEventArgs e)
    {
        e.Handled = true;
        if (!string.IsNullOrEmpty(e.Column.SortMemberPath))
            _viewModel.ToggleHistorySort(e.Column.SortMemberPath);
    }

    private void ApplyBanner()
    {
        foreach (var name in new[] { "quiet", "compute", "graphics", "error" })
            Banner.Classes.Remove(name);
        Banner.Classes.Add(_viewModel.BannerKind);
    }
}
