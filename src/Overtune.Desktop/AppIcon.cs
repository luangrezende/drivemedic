using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Overtune.Desktop;

/// <summary>Window icon: the brand mark (<c>BrandMark</c> in CleanerStyles.axaml) drawn into a bitmap.</summary>
internal static class AppIcon
{
    private const int Size = 64;

    public static WindowIcon? Create()
    {
        try
        {
            if (Application.Current?.TryGetResource("BrandMark", null, out var found) != true || found is not IImage mark)
            {
                return null;
            }
            var bitmap = new RenderTargetBitmap(new PixelSize(Size, Size), new Vector(96, 96));
            using (var ctx = bitmap.CreateDrawingContext())
            {
                ctx.DrawImage(mark, new Rect(0, 0, Size, Size));
            }
            return new WindowIcon(bitmap);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
