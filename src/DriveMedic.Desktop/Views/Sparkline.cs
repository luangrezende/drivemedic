using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DriveMedic.Desktop.Views;

/// <summary>A line of the last values, from 0 to <see cref="Maximum"/>, newest on the right. Fewer values than
/// <see cref="Capacity"/> fill from the right, so the line grows in as readings arrive.</summary>
public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<Sparkline, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<IBrush?> BaselineProperty = AvaloniaProperty.Register<Sparkline, IBrush?>(nameof(Baseline));

    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<Sparkline, double>(nameof(Maximum), 100);

    public static readonly StyledProperty<int> CapacityProperty = AvaloniaProperty.Register<Sparkline, int>(nameof(Capacity), 60);

    static Sparkline() => AffectsRender<Sparkline>(ValuesProperty, StrokeProperty, BaselineProperty, MaximumProperty, CapacityProperty);

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public IBrush? Baseline
    {
        get => GetValue(BaselineProperty);
        set => SetValue(BaselineProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int Capacity
    {
        get => GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (Baseline is { } baseline)
        {
            context.DrawLine(new Pen(baseline, 1), new Point(0, h - 0.5), new Point(w, h - 0.5));
        }
        if (Values is not { Count: >= 2 } values || Stroke is null || w <= 0 || h <= 0)
        {
            return;
        }
        var step = w / Math.Max(1, Capacity - 1);
        var x = w - ((values.Count - 1) * step);
        double Y(double v) => h - 1 - (Math.Clamp(v / Maximum, 0, 1) * (h - 2));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(x, Y(values[0])), false);
            for (var i = 1; i < values.Count; i++)
            {
                g.LineTo(new Point(x + (i * step), Y(values[i])));
            }
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(Stroke, 1.5, lineJoin: PenLineJoin.Round), geometry);
    }
}
