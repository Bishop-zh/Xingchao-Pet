using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DshWhale;

static class Preview
{
    public static void Save(FrameworkElement source, string name)
    {
        bool ico = name.EndsWith(".ico");
        var bitmap = new RenderTargetBitmap(ico ? 240 : (int)source.ActualWidth * 2, ico ? 240 : (int)source.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            var brush = new VisualBrush(source) { Stretch = Stretch.Uniform, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            ctx.DrawRectangle(brush, null, new Rect(0, 0, ico ? 120 : source.ActualWidth, ico ? 120 : source.ActualHeight));
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var data = new MemoryStream(); encoder.Save(data);
        using var bw = new BinaryWriter(File.Create(name));
        if (ico)
        {
            bw.Write(new byte[] { 0, 0, 1, 0, 1, 0, 240, 240, 0, 0, 1, 0, 32, 0 });
            bw.Write((int)data.Length); bw.Write(22);
        }
        bw.Write(data.ToArray());
    }
}
