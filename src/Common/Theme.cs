using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;

namespace AC
{
    static class Theme
    {
        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static float SF(float v) { return v * Scale; }

        public static readonly Color Bg = Color.FromArgb(16, 17, 23);
        public static readonly Color Card = Color.FromArgb(26, 28, 37);
        public static readonly Color CardBorder = Color.FromArgb(38, 41, 54);
        public static readonly Color Track = Color.FromArgb(18, 19, 26);
        public static readonly Color TrackHover = Color.FromArgb(38, 41, 55);
        public static readonly Color SwitchOff = Color.FromArgb(52, 55, 72);
        public static readonly Color Text = Color.FromArgb(238, 240, 246);
        public static readonly Color Muted = Color.FromArgb(140, 146, 168);
        public static readonly Color Faint = Color.FromArgb(88, 93, 114);
        public static Color Accent1 = Color.FromArgb(124, 92, 255);
        public static Color Accent2 = Color.FromArgb(34, 193, 238);

        public struct AccentSet { public string Name; public Color A, B; }
        public static readonly AccentSet[] Accents =
        {
            new AccentSet { Name = "Purple", A = Color.FromArgb(124, 92, 255), B = Color.FromArgb(34, 193, 238) },
            new AccentSet { Name = "Blue",   A = Color.FromArgb(37, 99, 235),  B = Color.FromArgb(34, 211, 238) },
            new AccentSet { Name = "Green",  A = Color.FromArgb(16, 163, 107), B = Color.FromArgb(132, 220, 60) },
            new AccentSet { Name = "Red",    A = Color.FromArgb(200, 30, 60),  B = Color.FromArgb(255, 105, 140) },
            new AccentSet { Name = "Orange", A = Color.FromArgb(234, 88, 12),  B = Color.FromArgb(250, 204, 21) },
        };

        public static void UseAccent(int i)
        {
            var a = Accents[Math.Max(0, Math.Min(Accents.Length - 1, i))];
            Accent1 = a.A;
            Accent2 = a.B;
        }
        public static readonly Color Danger1 = Color.FromArgb(255, 77, 109);
        public static readonly Color Danger2 = Color.FromArgb(255, 140, 76);
        public static readonly Color Good = Color.FromArgb(61, 220, 151);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public static Font F(float px, bool semibold = false)
        {
            string key = px.ToString(System.Globalization.CultureInfo.InvariantCulture) + (semibold ? "s" : "r");
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public static void Hi(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color Fade(Color c, float a)
        {
            int alpha = (int)Math.Round(c.A * Math.Max(0f, Math.Min(1f, a)));
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Brush Grad(RectangleF r, bool danger, float alpha = 1f)
        {
            r.Inflate(1, 1);
            if (r.Width < 2) r.Width = 2;
            if (r.Height < 2) r.Height = 2;
            Color a = danger ? Danger1 : Accent1;
            Color b = danger ? Danger2 : Accent2;
            return new LinearGradientBrush(r, Fade(a, alpha), Fade(b, alpha), 35f);
        }

        public static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r,
            StringAlignment h = StringAlignment.Center, StringAlignment v = StringAlignment.Center, bool wrap = false)
        {
            using (var sf = new StringFormat())
            using (var b = new SolidBrush(c))
            {
                sf.Alignment = h;
                sf.LineAlignment = v;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(s ?? "", f, b, r, sf);
            }
        }

        // ---------- App icon (embedded resources) ----------
        static byte[] iconBytes;

        static byte[] ReadRes(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static Icon AppIcon()
        {
            if (iconBytes == null) iconBytes = ReadRes("app.ico");
            if (iconBytes == null) return SystemIcons.Application;
            try { return new Icon(new MemoryStream(iconBytes)); }
            catch { return SystemIcons.Application; }
        }

        public static Bitmap AppBitmap(int size)
        {
            var bmp = new Bitmap(size, size);
            byte[] png = ReadRes("app.png");
            if (png == null) return bmp;
            using (var src = new Bitmap(new MemoryStream(png)))
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, size, size);
            }
            return bmp;
        }
    }
}
