using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GpuLog.Core;

namespace GpuLog.Viewer.Controls;

public sealed class UsageChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ChartPoint>> PointsProperty =
        AvaloniaProperty.Register<UsageChart, IReadOnlyList<ChartPoint>>(nameof(Points), Array.Empty<ChartPoint>());

    static UsageChart()
    {
        AffectsRender<UsageChart>(PointsProperty);
    }

    public UsageChart()
    {
        ClipToBounds = true;
    }

    public IReadOnlyList<ChartPoint> Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        if (rect.Width <= 1 || rect.Height <= 1)
            return;

        context.FillRectangle(Brush("#F8FAFC"), rect);
        var plot = rect.Deflate(8);
        context.DrawLine(Pen("#E2E8F0"), new Point(plot.Left, plot.Top), new Point(plot.Right, plot.Top));
        context.DrawLine(Pen("#E2E8F0"), new Point(plot.Left, plot.Center.Y), new Point(plot.Right, plot.Center.Y));
        context.DrawLine(Pen("#E2E8F0"), new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

        var points = Points;
        if (points.Count == 0)
            return;

        DrawSeries(context, plot, points, point => point.GpuPercent, "#1F6FEB");
        DrawSeries(context, plot, points, point => point.ComputePercent, "#C2410C");
    }

    private static void DrawSeries(
        DrawingContext context,
        Rect plot,
        IReadOnlyList<ChartPoint> points,
        Func<ChartPoint, double> value,
        string color)
    {
        if (points.Count == 1)
        {
            context.DrawEllipse(Brush(color), null, Map(plot, 0, points.Count, value(points[0])), 3, 3);
            return;
        }

        var pen = Pen(color, 2);
        for (var i = 1; i < points.Count; i++)
        {
            context.DrawLine(
                pen,
                Map(plot, i - 1, points.Count, value(points[i - 1])),
                Map(plot, i, points.Count, value(points[i])));
        }
    }

    private static Point Map(Rect plot, int index, int count, double percent)
    {
        var x = count <= 1 ? plot.Left : plot.Left + (plot.Width * index / (count - 1));
        var clamped = Math.Clamp(percent, 0, 100);
        var y = plot.Bottom - (plot.Height * clamped / 100);
        return new Point(x, y);
    }

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));

    private static Pen Pen(string color, double thickness = 1) => new(Brush(color), thickness);
}
