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

        // current palette (set by UseTheme)
        public static Color Bg = Color.FromArgb(16, 17, 23);
        public static Color Card = Color.FromArgb(26, 28, 37);
        public static Color CardBorder = Color.FromArgb(38, 41, 54);
        public static Color Track = Color.FromArgb(18, 19, 26);
        public static Color TrackHover = Color.FromArgb(38, 41, 55);
        public static Color SwitchOff = Color.FromArgb(52, 55, 72);
        public static Color Text = Color.FromArgb(238, 240, 246);
        public static Color Muted = Color.FromArgb(140, 146, 168);
        public static Color Faint = Color.FromArgb(88, 93, 114);
        public static Color Raised = Color.FromArgb(33, 35, 46);
        public static Color RaisedHover = Color.FromArgb(39, 42, 55);
        public static bool Light;
        public static int ThemeIndex;

        public class ThemeSet
        {
            public string Name;
            public Color Bg, Card, CardBorder, Track, TrackHover, SwitchOff, Text, Muted, Faint, Raised, RaisedHover;
            public int Accent;
            public bool Light;
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static readonly ThemeSet[] Themes =
        {
            new ThemeSet { Name = "Midnight", Bg = C(16, 17, 23), Card = C(26, 28, 37), CardBorder = C(38, 41, 54), Track = C(18, 19, 26),
                TrackHover = C(38, 41, 55), SwitchOff = C(52, 55, 72), Text = C(238, 240, 246), Muted = C(140, 146, 168), Faint = C(88, 93, 114),
                Raised = C(33, 35, 46), RaisedHover = C(39, 42, 55), Accent = 0 },
            new ThemeSet { Name = "AMOLED", Bg = C(0, 0, 0), Card = C(12, 12, 15), CardBorder = C(32, 32, 40), Track = C(5, 5, 7),
                TrackHover = C(32, 32, 40), SwitchOff = C(48, 48, 58), Text = C(246, 246, 250), Muted = C(150, 150, 164), Faint = C(92, 92, 104),
                Raised = C(21, 21, 26), RaisedHover = C(29, 29, 36), Accent = 1 },
            new ThemeSet { Name = "Ocean", Bg = C(7, 19, 30), Card = C(12, 31, 46), CardBorder = C(24, 54, 74), Track = C(7, 21, 33),
                TrackHover = C(26, 56, 77), SwitchOff = C(38, 70, 92), Text = C(228, 244, 252), Muted = C(128, 168, 190), Faint = C(78, 112, 134),
                Raised = C(18, 42, 60), RaisedHover = C(24, 52, 72), Accent = 1 },
            new ThemeSet { Name = "Forest", Bg = C(10, 19, 15), Card = C(18, 31, 25), CardBorder = C(32, 52, 41), Track = C(9, 19, 14),
                TrackHover = C(34, 56, 44), SwitchOff = C(46, 70, 57), Text = C(232, 246, 237), Muted = C(138, 170, 150), Faint = C(84, 112, 95),
                Raised = C(24, 42, 33), RaisedHover = C(31, 52, 41), Accent = 2 },
            new ThemeSet { Name = "Sunset", Bg = C(22, 13, 21), Card = C(36, 21, 33), CardBorder = C(58, 35, 52), Track = C(20, 11, 19),
                TrackHover = C(62, 37, 55), SwitchOff = C(80, 50, 70), Text = C(252, 238, 244), Muted = C(190, 148, 168), Faint = C(126, 92, 110),
                Raised = C(46, 27, 42), RaisedHover = C(56, 33, 51), Accent = 4 },
            new ThemeSet { Name = "Light", Bg = C(238, 241, 247), Card = C(255, 255, 255), CardBorder = C(220, 225, 236), Track = C(234, 237, 244),
                TrackHover = C(222, 227, 238), SwitchOff = C(198, 204, 218), Text = C(24, 26, 36), Muted = C(94, 100, 122), Faint = C(146, 152, 172),
                Raised = C(244, 246, 251), RaisedHover = C(234, 238, 246), Accent = 0, Light = true },
        };

        public static void UseTheme(int i)
        {
            ThemeIndex = Math.Max(0, Math.Min(Themes.Length - 1, i));
            var t = Themes[ThemeIndex];
            Bg = t.Bg; Card = t.Card; CardBorder = t.CardBorder; Track = t.Track; TrackHover = t.TrackHover; SwitchOff = t.SwitchOff;
            Text = t.Text; Muted = t.Muted; Faint = t.Faint; Raised = t.Raised; RaisedHover = t.RaisedHover; Light = t.Light;
        }

        /// <summary>The current palette in a fixed order (used to recolor a live window when the theme changes).</summary>
        public static Color[] Palette()
        {
            return new[] { Bg, Card, CardBorder, Track, TrackHover, SwitchOff, Text, Muted, Faint, Raised, RaisedHover };
        }

        /// <summary>Text color on top of a soft (faded) accent fill.</summary>
        public static Color OnSoftAccent { get { return Light ? Text : Color.White; } }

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

#if LAYOUTCHECK
        public static Action<string, float, float> Overflow;
#endif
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
#if LAYOUTCHECK
                if (!string.IsNullOrEmpty(s) && Overflow != null)
                {
                    var need = g.MeasureString(s, f, wrap ? (int)Math.Max(1, r.Width) : 100000, wrap ? null : StringFormat.GenericDefault);
                    if (!wrap && need.Width > r.Width + 2) Overflow(s, need.Width, r.Width);
                    if (wrap && need.Height > r.Height + 2) Overflow(s, need.Height, r.Height);
                }
#endif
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
