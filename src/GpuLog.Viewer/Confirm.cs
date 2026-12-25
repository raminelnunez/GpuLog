using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace GpuLog.Viewer;

internal static class Confirm
{
    public static async Task<bool> Ask(Window owner, string message)
    {
        var result = false;
        var remove = new Button { Content = "Remove", MinWidth = 100, IsDefault = true };
        var cancel = new Button { Content = "Cancel", MinWidth = 100, IsCancel = true };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, remove }
        };
        var window = new Window
        {
            Title = "GpuLog",
            Icon = owner.Icon,
            Width = 460,
            Height = 190,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 14 },
                    buttons
                }
            }
        };
        remove.Click += (_, _) =>
        {
            result = true;
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();
        await window.ShowDialog(owner);
        return result;
    }
}
