using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Media;

namespace Overtune.Desktop.Views;

/// <summary>A flat bar for a percentage: the track, the redline zone from <see cref="RedlineAt"/> to 100, and the
/// value drawn over it from the left, in <see cref="HighBrush"/> once it reaches the redline.</summary>
public sealed class Meter : Control
{
    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<Meter, double?>(nameof(Value));

    public static readonly StyledProperty<double> RedlineAtProperty = AvaloniaProperty.Register<Meter, double>(nameof(RedlineAt), 90);

    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<IBrush?> ZoneBrushProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(ZoneBrush));

    public static readonly StyledProperty<IBrush?> ValueBrushProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(ValueBrush));

    public static readonly StyledProperty<IBrush?> HighBrushProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(HighBrush));

    static Meter() => AffectsRender<Meter>(ValueProperty, RedlineAtProperty, TrackBrushProperty, ZoneBrushProperty,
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

    /// <summary>How much of the bar a percentage fills, from 0 to 1; out-of-range values stop at the ends.</summary>
    public static double FractionFor(double percent) => Math.Clamp(percent, 0, 100) / 100;

    /// <summary>Screen readers see a read-only progress bar from 0 to 100 with the reading as its value.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new MeterAutomationPeer(this);

    /// <summary>The value's color: <see cref="HighBrush"/> once it reaches the redline.</summary>
    public IBrush? BrushFor(double percent) => percent >= RedlineAt ? HighBrush ?? ValueBrush : ValueBrush;

    public override void Render(DrawingContext context)
    {
        var (width, height) = (Bounds.Width, Bounds.Height);
        if (width <= 0 || height <= 0)
        {
            return;
        }
        Fill(context, TrackBrush, 0, width, height);
        Fill(context, ZoneBrush, FractionFor(RedlineAt) * width, width, height);
        if (Value is { } v && v > 0)
        {
            Fill(context, BrushFor(v), 0, FractionFor(v) * width, height);
        }
    }

    private static void Fill(DrawingContext context, IBrush? brush, double from, double to, double height)
    {
        if (brush is not null && to - from > 0.01)
        {
            context.FillRectangle(brush, new Rect(from, 0, to - from, height));
        }
    }
}

/// <summary>Exposes a <see cref="Meter"/> to UI Automation as a read-only range: the name comes from
/// <c>AutomationProperties.Name</c> and the value is the reading in percent.</summary>
public sealed class MeterAutomationPeer(Meter owner) : ControlAutomationPeer(owner), IRangeValueProvider
{
    private Meter Meter => (Meter)Owner;

    public bool IsReadOnly => true;

    public double Minimum => 0;

    public double Maximum => 100;

    public double Value => Math.Clamp(Meter.Value ?? 0, 0, 100);

    public double LargeChange => 10;

    public double SmallChange => 1;

    public void SetValue(double value) => throw new InvalidOperationException("A meter is read only.");

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;

    protected override bool IsContentElementCore() => true;

    protected override bool IsControlElementCore() => true;
}
