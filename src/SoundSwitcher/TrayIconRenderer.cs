using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SoundSwitcher;

/// <summary>Draws the tray icon: a rounded badge showing "A", "B" or "?".</summary>
internal static class TrayIconRenderer
{
    public static readonly Color ColorA = Color.FromArgb(0, 120, 212);   // Windows blue
    public static readonly Color ColorB = Color.FromArgb(202, 80, 16);   // orange
    public static readonly Color ColorOther = Color.FromArgb(110, 110, 110);

    public static Icon Create(string text, Color background)
    {
        int size = SystemInformation.SmallIconSize.Width;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float radius = size * 0.25f;
            using (var path = RoundedRect(new RectangleF(0, 0, size - 1, size - 1), radius))
            using (var brush = new SolidBrush(background))
            {
                g.FillPath(brush, path);
            }

            using var font = new Font("Segoe UI", size * 0.68f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
            };
            g.DrawString(text, font, Brushes.White, new RectangleF(0, size * 0.04f, size, size), format);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone(); // owns its own handle
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
