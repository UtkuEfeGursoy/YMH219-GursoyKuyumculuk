using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace KuyumcuAI.Desktop.Theme;

public enum AtelierIconKind
{
    Pos,
    Dashboard,
    Inventory,
    Accounts,
    Custodial,
    Ai,
    Reports,
    Screen,
    Refresh,
    Nisa
}

public static class AtelierIcons
{
    public static Bitmap CreateNisaIcon(Color color, int size = 20)
        => Create(AtelierIconKind.Nisa, color, size);

    public static Bitmap Create(AtelierIconKind kind, Color color, int size = 20)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using var pen = new Pen(color, Math.Max(1.6f, size / 11f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        float s = size / 20f;
        switch (kind)
        {
            case AtelierIconKind.Pos:
                // Ring/gem + balance mark
                g.DrawEllipse(pen, 4 * s, 6 * s, 12 * s, 11 * s);
                g.DrawPolygon(pen, new[] { new PointF(7 * s, 6 * s), new PointF(10 * s, 2.5f * s), new PointF(13 * s, 6 * s) });
                break;

            case AtelierIconKind.Dashboard:
                g.DrawLine(pen, 3 * s, 17 * s, 17 * s, 17 * s);
                g.DrawRectangle(pen, 4.5f * s, 10 * s, 3 * s, 7 * s);
                g.DrawRectangle(pen, 9 * s, 5 * s, 3 * s, 12 * s);
                g.DrawRectangle(pen, 13.5f * s, 8 * s, 3 * s, 9 * s);
                break;

            case AtelierIconKind.Inventory:
                g.DrawRectangle(pen, 3 * s, 5 * s, 14 * s, 12 * s);
                g.DrawLine(pen, 3 * s, 9 * s, 17 * s, 9 * s);
                g.DrawLine(pen, 8 * s, 13 * s, 12 * s, 13 * s);
                break;

            case AtelierIconKind.Accounts:
                g.DrawEllipse(pen, 7 * s, 3.5f * s, 6 * s, 6 * s);
                g.DrawArc(pen, 3.8f * s, 11.2f * s, 12.4f * s, 7.6f * s, 185, 170);
                break;

            case AtelierIconKind.Custodial:
                g.DrawRectangle(pen, 4 * s, 9 * s, 12 * s, 8.5f * s);
                g.DrawArc(pen, 6.5f * s, 3.8f * s, 7 * s, 9.6f * s, 180, 180);
                break;

            case AtelierIconKind.Ai:
                // 4-point crisp AI star
                g.DrawPolygon(pen, new[]
                {
                    new PointF(10 * s, 2.5f * s),
                    new PointF(12.2f * s, 7.8f * s),
                    new PointF(17.5f * s, 10 * s),
                    new PointF(12.2f * s, 12.2f * s),
                    new PointF(10 * s, 17.5f * s),
                    new PointF(7.8f * s, 12.2f * s),
                    new PointF(2.5f * s, 10 * s),
                    new PointF(7.8f * s, 7.8f * s)
                });
                break;

            case AtelierIconKind.Reports:
                g.DrawRectangle(pen, 4.5f * s, 3 * s, 11 * s, 14 * s);
                g.DrawLine(pen, 7 * s, 7 * s, 13 * s, 7 * s);
                g.DrawLine(pen, 7 * s, 10.5f * s, 13 * s, 10.5f * s);
                g.DrawLine(pen, 7 * s, 14 * s, 11 * s, 14 * s);
                break;

            case AtelierIconKind.Screen:
                g.DrawRectangle(pen, 2.5f * s, 4 * s, 15 * s, 10 * s);
                g.DrawLine(pen, 7 * s, 16.5f * s, 13 * s, 16.5f * s);
                g.DrawLine(pen, 10 * s, 14 * s, 10 * s, 16.5f * s);
                break;

            case AtelierIconKind.Refresh:
                g.DrawArc(pen, 3.5f * s, 3.5f * s, 13 * s, 13 * s, -45, 290);
                g.DrawLine(pen, 14 * s, 3.5f * s, 16.5f * s, 6.5f * s);
                g.DrawLine(pen, 16.5f * s, 6.5f * s, 12.5f * s, 7.2f * s);
                break;

            case AtelierIconKind.Nisa:
                // Minimal symmetrical voice-wave emblem
                g.DrawLine(pen, 4f * s, 8.2f * s, 4f * s, 11.8f * s);
                g.DrawLine(pen, 7f * s, 5.5f * s, 7f * s, 14.5f * s);
                g.DrawLine(pen, 10f * s, 3f * s, 10f * s, 17f * s);
                g.DrawLine(pen, 13f * s, 5.5f * s, 13f * s, 14.5f * s);
                g.DrawLine(pen, 16f * s, 8.2f * s, 16f * s, 11.8f * s);
                break;
        }

        return bmp;
    }

    public static Bitmap LoadBrandLogo(int size = 40)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "gursoy_logo.png");
        if (File.Exists(path))
        {
            try
            {
                using var src = Image.FromFile(path);
                var dst = new Bitmap(size, size);
                using var g = Graphics.FromImage(dst);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using var clip = new GraphicsPath();
                clip.AddEllipse(0, 0, size, size);
                g.SetClip(clip);
                using var bg = new SolidBrush(Color.FromArgb(13, 11, 9));
                g.FillEllipse(bg, 0, 0, size, size);
                float scale = Math.Min((float)size / Math.Max(1, src.Width), (float)size / Math.Max(1, src.Height));
                float drawW = src.Width * scale;
                float drawH = src.Height * scale;
                float drawX = (size - drawW) * 0.5f;
                float drawY = (size - drawH) * 0.5f;
                g.DrawImage(src, drawX, drawY, drawW, drawH);
                g.ResetClip();
                return dst;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AtelierIcons.LoadBrandLogo] Failed to load '{path}': {ex.Message}");
            }
        }

        var fallback = new Bitmap(size, size);
        using (var g = Graphics.FromImage(fallback))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bg = new SolidBrush(Color.FromArgb(13, 11, 9));
            g.FillEllipse(bg, 0, 0, size, size);
            using var ring = new Pen(AtelierTheme.GoldHover, Math.Max(1.5f, size / 22f));
            g.DrawEllipse(ring, 2, 2, size - 4, size - 4);
            using var f = new Font("Georgia", size * 0.44f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var b = new SolidBrush(AtelierTheme.GoldHover);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("G", f, b, new RectangleF(0, 0, size, size), sf);
        }
        return fallback;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateBrandIcon()
    {
        using var bmp = LoadBrandLogo(32);
        var hIcon = bmp.GetHicon();
        try
        {
            using var tmpIcon = Icon.FromHandle(hIcon);
            return (Icon)tmpIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
