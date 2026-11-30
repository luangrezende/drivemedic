using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Media;

namespace Overtune.Desktop.Views;

/// <summary>A tachometer dial for a percentage: a 270° track with the redline zone from <see cref="RedlineAt"/> to
/// 100, and the value drawn over it, in <see cref="HighBrush"/> once it reaches the redline.</summary>
public sealed class Gauge : Control
{
    public const double StartAngle = 135;
    public const double TotalSweep = 270;

    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<Gauge, double?>(nameof(Value));

    public static readonly StyledProperty<double> RedlineAtProperty = AvaloniaProperty.Register<Gauge, double>(nameof(RedlineAt), 90);

    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<Gauge, double>(nameof(Thickness), 7);

    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> ZoneBrushProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(ZoneBrush));

    public static readonly StyledProperty<IBrush?> ValueBrushProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(ValueBrush));

    public static readonly StyledProperty<IBrush?> HighBrushProperty = AvaloniaProperty.Register<Gauge, IBrush?>(nameof(HighBrush));

    static Gauge() => AffectsRender<Gauge>(ValueProperty, RedlineAtProperty, ThicknessProperty, TrackBrushProperty, ZoneBrushProperty,
        ValueBrushProperty, HighBrushProperty);

    public double? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double RedlineAt
    {
        get => GetValue(RedlineAtProperty);
        set => SetValue(RedlineAtProperty, value);
    }

    public double Thickness
    {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? ZoneBrush
    {
        get => GetValue(ZoneBrushProperty);
        set => SetValue(ZoneBrushProperty, value);
    }

    public IBrush? ValueBrush
    {
        get => GetValue(ValueBrushProperty);
        set => SetValue(ValueBrushProperty, value);
    }

    public IBrush? HighBrush
    {
        get => GetValue(HighBrushProperty);
        set => SetValue(HighBrushProperty, value);
    }

    /// <summary>How far round the dial a percentage goes, in degrees; out-of-range values stop at the ends.</summary>
    public static double SweepFor(double percent) => Math.Clamp(percent, 0, 100) / 100 * TotalSweep;

    /// <summary>Screen readers see a read-only progress bar from 0 to 100 with the reading as its value.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new GaugeAutomationPeer(this);

    /// <summary>The value's color: <see cref="HighBrush"/> once it reaches the redline.</summary>
    public IBrush? BrushFor(double percent) => percent >= RedlineAt ? HighBrush ?? ValueBrush : ValueBrush;

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= Thickness * 2)
        {
            return;
        }
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = (size - Thickness) / 2;
        Draw(context, TrackBrush, PenLineCap.Round, center, radius, 0, TotalSweep);
        Draw(context, ZoneBrush, PenLineCap.Flat, center, radius, SweepFor(RedlineAt), TotalSweep);
        if (Value is { } v && v > 0)
        {
            Draw(context, BrushFor(v), PenLineCap.Round, center, radius, 0, SweepFor(v));
        }
    }

    private void Draw(DrawingContext context, IBrush? brush, PenLineCap cap, Point center, double radius, double from, double to)
    {
        if (brush is null || to - from <= 0.01)
        {
            return;
        }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(center, radius, StartAngle + from), false);
            g.ArcTo(At(center, radius, StartAngle + to), new Size(radius, radius), 0, to - from > 180, SweepDirection.Clockwise);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(brush, Thickness, lineCap: cap), geometry);
    }

    private static Point At(Point center, double radius, double degrees)
    {
        var t = degrees * Math.PI / 180;
        return new Point(center.X + (radius * Math.Cos(t)), center.Y + (radius * Math.Sin(t)));
    }
}

/// <summary>Exposes a <see cref="Gauge"/> to UI Automation as a read-only range: the name comes from
/// <c>AutomationProperties.Name</c> and the value is the reading in percent.</summary>
public sealed class GaugeAutomationPeer(Gauge owner) : ControlAutomationPeer(owner), IRangeValueProvider
{
    private Gauge Gauge => (Gauge)Owner;

    public bool IsReadOnly => true;

    public double Minimum => 0;

    public double Maximum => 100;

    public double Value => Math.Clamp(Gauge.Value ?? 0, 0, 100);

    public double LargeChange => 10;

    public double SmallChange => 1;

    public void SetValue(double value) => throw new InvalidOperationException("A gauge is read only.");

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => true;
}
