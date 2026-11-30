using Avalonia.Headless;
using Avalonia.Media;
using Overtune.Desktop;
using Overtune.Desktop.Views;

namespace Overtune.Tests;

public sealed class BrandTests
{
    [Fact]
    public void Half_load_fills_half_of_the_dial() => Assert.Equal(135, Gauge.SweepFor(50), 6);

    [Fact]
    public void Readings_outside_0_to_100_stop_at_the_ends_of_the_dial()
    {
        Assert.Equal(0, Gauge.SweepFor(-5));
        Assert.Equal(Gauge.TotalSweep, Gauge.SweepFor(130));
    }

    [Fact]
    public void A_reading_in_the_redline_turns_red()
    {
        var gauge = new Gauge { RedlineAt = 90, ValueBrush = Brushes.White, HighBrush = Brushes.Red };

        Assert.Same(Brushes.White, gauge.BrushFor(89.9));
        Assert.Same(Brushes.Red, gauge.BrushFor(90));
    }

    [Fact]
    public async Task The_window_icon_is_drawn_from_the_brand_mark()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));

        var icon = await session.Dispatch(AppIcon.Create, CancellationToken.None);

        Assert.NotNull(icon);
    }
}
