using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameFreeze.App.Assets;

internal static class IconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(nint hIcon);

    public static Icon CreateTrayIcon(bool activeFreeze)
    {
        using var bmp = RenderBitmap(32, activeFreeze);
        var hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static ImageSource CreateWindowImageSource()
    {
        using var bmp = RenderBitmap(64, activeFreeze: true);
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Position = 0;
        var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }

    private static Bitmap RenderBitmap(int size, bool activeFreeze)
    {
        var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.Transparent);

        var bgColor = activeFreeze
            ? System.Drawing.Color.FromArgb(255, 14, 165, 233)
            : System.Drawing.Color.FromArgb(255, 30, 41, 59);
        var borderColor = activeFreeze
            ? System.Drawing.Color.FromArgb(255, 186, 230, 253)
            : System.Drawing.Color.FromArgb(255, 56, 189, 248);

        var margin = Math.Max(1f, size * 0.06f);
        var radius = size * 0.24f;
        using (var path = RoundedRect(new RectangleF(margin, margin, size - margin * 2, size - margin * 2), radius))
        using (var fill = new SolidBrush(bgColor))
        using (var stroke = new System.Drawing.Pen(borderColor, Math.Max(1.5f, size * 0.06f)))
        {
            g.FillPath(fill, path);
            g.DrawPath(stroke, path);
        }

        // Draw crisp 6-branch snowflake star.
        var cx = size / 2f;
        var cy = size / 2f;
        var r = size * 0.30f;
        using var crystalPen = new System.Drawing.Pen(System.Drawing.Color.White, Math.Max(1.8f, size * 0.075f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        for (var i = 0; i < 3; i++)
        {
            var rad = (i * 60.0) * Math.PI / 180.0;
            var dx = (float)(Math.Cos(rad) * r);
            var dy = (float)(Math.Sin(rad) * r);
            g.DrawLine(crystalPen, cx - dx, cy - dy, cx + dx, cy + dy);
        }

        return bmp;
    }

    private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
