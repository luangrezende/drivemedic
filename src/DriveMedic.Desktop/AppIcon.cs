using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace DriveMedic.Desktop;

/// <summary>Window icon drawn in code: a lime-green square with the broom.</summary>
internal static class AppIcon
{
    public static WindowIcon? Create()
    {
        try
        {
            var bitmap = new RenderTargetBitmap(new PixelSize(64, 64), new Vector(96, 96));
            using (var ctx = bitmap.CreateDrawingContext())
            {
                ctx.FillRectangle(new SolidColorBrush(Color.Parse("#A3E635")), new Rect(0, 0, 64, 64));
                var broom = Geometry.Parse("M13.5 2.5L9 7M6 7.25l2.75 2.75L7.5 14H2v-4.5zM4.25 14l0.75-2.5M6.25 14l0.5-1.5");
                var pen = new Pen(new SolidColorBrush(Color.Parse("#14230A")), 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                using (ctx.PushTransform(Matrix.CreateScale(3.2, 3.2) * Matrix.CreateTranslation(6.4, 6.4)))
                {
                    ctx.DrawGeometry(null, pen, broom);
                }
            }
            return new WindowIcon(bitmap);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
