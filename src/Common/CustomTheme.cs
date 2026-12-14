using System;
using System.Drawing;
using System.Globalization;

namespace AC
{
    /// <summary>
    /// Your own theme: a built-in theme to start from (text and card colors), three glow colors,
    /// how thick the glass is, and an accent. Shared as one line of text, like a session link.
    /// </summary>
    class CustomTheme
    {
        public const string Prefix = "Autoclicker theme 1";
        public string Name = "My theme";
        public int Base;
        public int Accent;
        public Color Glow1, Glow2, Glow3;      // RGB only: the glow strength comes from the base theme
        public int Glass = 2;                  // index into GlassNames

        public static readonly string[] GlassNames = { "Clear", "Thin", "Normal", "Frosted", "Thick" };
        static readonly float[] GlassScale = { 0.3f, 0.6f, 1f, 1.7f, 2.6f };

        /// <summary>A new theme that looks like a built-in one.</summary>
        public static CustomTheme From(int baseIdx)
        {
            var t = Theme.Themes[Math.Max(0, Math.Min(Theme.Themes.Length - 1, baseIdx))];
            return new CustomTheme
            {
                Base = Array.IndexOf(Theme.Themes, t),
                Accent = t.Accent,
                Glow1 = Solid(t.Glow1), Glow2 = Solid(t.Glow2), Glow3 = Solid(t.Glow3),
            };
        }

        public CustomTheme Clone() { return (CustomTheme)MemberwiseClone(); }

        static Color Solid(Color c) { return Color.FromArgb(c.R, c.G, c.B); }

        static Color Alpha(Color c, float scale)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(c.A * scale))), c.R, c.G, c.B);
        }

        /// <summary>The full palette for drawing.</summary>
        public Theme.ThemeSet Build()
        {
            var b = Theme.Themes[Math.Max(0, Math.Min(Theme.Themes.Length - 1, Base))];
            float k = GlassScale[Math.Max(0, Math.Min(GlassScale.Length - 1, Glass))];
            return new Theme.ThemeSet
            {
                Name = string.IsNullOrWhiteSpace(Name) ? "My theme" : Name.Trim(),
                Bg = b.Bg, Card = b.Card, CardBorder = b.CardBorder, Track = b.Track, TrackHover = b.TrackHover, SwitchOff = b.SwitchOff,
                Text = b.Text, Muted = b.Muted, Faint = b.Faint, Raised = b.Raised, RaisedHover = b.RaisedHover,
                Glow1 = Color.FromArgb(b.Glow1.A, Glow1), Glow2 = Color.FromArgb(b.Glow2.A, Glow2), Glow3 = Color.FromArgb(b.Glow3.A, Glow3),
                Glass = Alpha(b.Glass, k), Chip = Alpha(b.Chip, k), ChipHover = Alpha(b.ChipHover, Math.Max(1f, k * 0.8f)), Line = b.Line,
                Kinds = b.Kinds, Accent = Math.Max(0, Math.Min(Theme.Accents.Length - 1, Accent)), Light = b.Light,
            };
        }

        static string Hex(Color c) { return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        /// <summary>One line to share or save: "Autoclicker theme 1; base=0; accent=0; glow=7C5CFF 14B8D6 C026D3; glass=2; name=My theme".</summary>
        public string Code
        {
            get
            {
                string name = (Name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (name.Length > 40) name = name.Substring(0, 40);
                return Prefix + "; base=" + Base + "; accent=" + Accent + "; glow=" + Hex(Glow1) + " " + Hex(Glow2) + " " + Hex(Glow3)
                    + "; glass=" + Glass + "; name=" + name;
            }
        }

        /// <summary>Reads a theme code (it can sit inside other text, like a chat message). Null when there is none.</summary>
        public static CustomTheme Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int at = text.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return null;
            string line = text.Substring(at + Prefix.Length);
            int nl = line.IndexOfAny(new[] { '\r', '\n' });
            if (nl >= 0) line = line.Substring(0, nl);
            var t = new CustomTheme();
            bool glow = false;
            // name is last, so a ";" in it is kept
            int ni = line.IndexOf("name=", StringComparison.OrdinalIgnoreCase);
            if (ni >= 0) { t.Name = line.Substring(ni + 5).Trim(); line = line.Substring(0, ni); }
            if (t.Name.Length > 40) t.Name = t.Name.Substring(0, 40);
            if (t.Name.Length == 0) t.Name = "Shared theme";
            foreach (string part in line.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                string key = part.Substring(0, eq).Trim().ToLowerInvariant(), v = part.Substring(eq + 1).Trim();
                int n;
                bool isInt = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                switch (key)
                {
                    case "base": if (!isInt || n < 0 || n >= Theme.Themes.Length) return null; t.Base = n; break;
                    case "accent": if (isInt) t.Accent = Math.Max(0, Math.Min(Theme.Accents.Length - 1, n)); break;
                    case "glass": if (isInt) t.Glass = Math.Max(0, Math.Min(GlassNames.Length - 1, n)); break;
                    case "glow":
                        var c = v.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                        Color a, b2, d;
                        if (c.Length != 3 || !TryHex(c[0], out a) || !TryHex(c[1], out b2) || !TryHex(c[2], out d)) return null;
                        t.Glow1 = a; t.Glow2 = b2; t.Glow3 = d; glow = true;
                        break;
                }
            }
            return glow ? t : null;
        }

        public static bool TryHex(string s, out Color c)
        {
            c = Color.Empty;
            s = (s ?? "").Trim().TrimStart('#');
            int v;
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }
    }
}
