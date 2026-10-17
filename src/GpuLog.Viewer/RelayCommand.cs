using System.Windows.Input;

namespace GpuLog.Viewer;

internal sealed class RelayCommand : ICommand
{
    private readonly Action? _action;
    private readonly Func<Task>? _asyncAction;

    public RelayCommand(Action action) => _action = action;

    public RelayCommand(Func<Task> action) => _asyncAction = action;

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        if (_asyncAction is not null)
            _ = _asyncAction();
        else
            _action?.Invoke();
    }
}
