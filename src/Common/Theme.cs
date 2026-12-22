using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;

namespace AC
{
    static partial class Theme
    {
        public static float Scale = 1f;
        /// <summary>The screen's own scale (Windows display scaling). Scale = Dpi x the app size you picked.</summary>
        public static float Dpi = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static float SF(float v) { return v * Scale; }

        // current palette (set by UseTheme)
        public static Color Bg = Color.FromArgb(11, 13, 26);
        public static Color Card = Color.FromArgb(24, 26, 40);
        public static Color CardBorder = Color.FromArgb(44, 47, 66);
        public static Color Track = Color.FromArgb(16, 18, 32);
        public static Color TrackHover = Color.FromArgb(40, 43, 62);
        public static Color SwitchOff = Color.FromArgb(58, 61, 84);
        public static Color Text = Color.FromArgb(243, 244, 251);
        public static Color Muted = Color.FromArgb(169, 174, 203);
        public static Color Faint = Color.FromArgb(124, 130, 163);
        public static Color Raised = Color.FromArgb(30, 32, 48);
        public static Color RaisedHover = Color.FromArgb(38, 41, 60);
        public static bool Light;
        public static int ThemeIndex;

        // Aurora Glass: soft color glows behind the window, and see-through (frosted) cards and chips on top.
        // These have alpha, so they are drawn over the backdrop (never used as a control's BackColor).
        public static Color Glow1 = Color.FromArgb(140, 124, 92, 255);
        public static Color Glow2 = Color.FromArgb(100, 20, 184, 214);
        public static Color Glow3 = Color.FromArgb(90, 192, 38, 211);
        public static Color Glass = Color.FromArgb(15, 255, 255, 255);     // card fill
        public static Color Chip = Color.FromArgb(18, 255, 255, 255);      // buttons, tracks and keycaps
        public static Color ChipHover = Color.FromArgb(34, 255, 255, 255);
        public static Color Line = Color.FromArgb(31, 255, 255, 255);      // hairline borders
        /// <summary>Step colors by kind: mouse, keys, waits, logic, pictures.</summary>
        public static Color[] Kinds = { C(167, 139, 250), C(103, 232, 249), C(252, 211, 77), C(110, 231, 183), C(249, 168, 212) };

        public class ThemeSet
        {
            public string Name;
            public Color Bg, Card, CardBorder, Track, TrackHover, SwitchOff, Text, Muted, Faint, Raised, RaisedHover;
            public Color Glow1, Glow2, Glow3, Glass, Chip, ChipHover, Line;
            public Color[] Kinds;
            public int Accent;
            public bool Light;
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color A(int a, int r, int g, int b) { return Color.FromArgb(a, r, g, b); }
        static readonly Color[] DarkKinds = { C(167, 139, 250), C(103, 232, 249), C(252, 211, 77), C(110, 231, 183), C(249, 168, 212) };

        // Indexes are saved in settings: keep their order and add new themes at the end (5 is the default light theme).
        public static readonly ThemeSet[] Themes =
        {
            new ThemeSet { Name = "Aurora", Bg = C(11, 13, 26), Card = C(24, 26, 40), CardBorder = C(44, 47, 66), Track = C(16, 18, 32),
                TrackHover = C(40, 43, 62), SwitchOff = C(58, 61, 84), Text = C(243, 244, 251), Muted = C(169, 174, 203), Faint = C(124, 130, 163),
                Raised = C(30, 32, 48), RaisedHover = C(38, 41, 60), Accent = 0,
                Glow1 = A(182, 124, 92, 255), Glow2 = A(130, 20, 184, 214), Glow3 = A(117, 192, 38, 211),
                Glass = A(15, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(34, 255, 255, 255), Line = A(31, 255, 255, 255), Kinds = DarkKinds },
            new ThemeSet { Name = "AMOLED", Bg = C(0, 0, 0), Card = C(12, 12, 15), CardBorder = C(32, 32, 40), Track = C(5, 5, 7),
                TrackHover = C(32, 32, 40), SwitchOff = C(48, 48, 58), Text = C(246, 246, 250), Muted = C(150, 150, 164), Faint = C(110, 110, 124),
                Raised = C(21, 21, 26), RaisedHover = C(29, 29, 36), Accent = 1,
                Glow1 = A(78, 37, 99, 235), Glow2 = A(52, 34, 211, 238), Glow3 = A(46, 124, 92, 255),
                Glass = A(10, 255, 255, 255), Chip = A(14, 255, 255, 255), ChipHover = A(28, 255, 255, 255), Line = A(26, 255, 255, 255), Kinds = DarkKinds },
            new ThemeSet { Name = "Ocean", Bg = C(7, 19, 30), Card = C(12, 31, 46), CardBorder = C(24, 54, 74), Track = C(7, 21, 33),
                TrackHover = C(26, 56, 77), SwitchOff = C(38, 70, 92), Text = C(228, 244, 252), Muted = C(128, 168, 190), Faint = C(96, 132, 154),
                Raised = C(18, 42, 60), RaisedHover = C(24, 52, 72), Accent = 1,
                Glow1 = A(143, 14, 165, 233), Glow2 = A(104, 34, 211, 238), Glow3 = A(117, 37, 99, 235),
                Glass = A(14, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(32, 255, 255, 255), Line = A(30, 180, 230, 255),
                Kinds = new[] { C(125, 211, 252), C(94, 234, 212), C(253, 224, 71), C(134, 239, 172), C(196, 181, 253) } },
            new ThemeSet { Name = "Forest", Bg = C(10, 19, 15), Card = C(18, 31, 25), CardBorder = C(32, 52, 41), Track = C(9, 19, 14),
                TrackHover = C(34, 56, 44), SwitchOff = C(46, 70, 57), Text = C(232, 246, 237), Muted = C(138, 170, 150), Faint = C(104, 132, 115),
                Raised = C(24, 42, 33), RaisedHover = C(31, 52, 41), Accent = 2,
                Glow1 = A(130, 16, 163, 107), Glow2 = A(78, 132, 220, 60), Glow3 = A(104, 20, 184, 166),
                Glass = A(14, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(32, 255, 255, 255), Line = A(30, 200, 255, 220),
                Kinds = new[] { C(134, 239, 172), C(103, 232, 249), C(253, 224, 71), C(190, 242, 100), C(249, 168, 212) } },
            new ThemeSet { Name = "Sunset", Bg = C(26, 11, 22), Card = C(40, 22, 36), CardBorder = C(68, 40, 60), Track = C(22, 10, 19),
                TrackHover = C(66, 38, 58), SwitchOff = C(86, 54, 76), Text = C(255, 241, 245), Muted = C(224, 179, 198), Faint = C(176, 132, 154),
                Raised = C(46, 26, 42), RaisedHover = C(58, 33, 52), Accent = 5,
                Glow1 = A(182, 255, 77, 141), Glow2 = A(149, 255, 154, 60), Glow3 = A(166, 124, 58, 237),
                Glass = A(18, 255, 255, 255), Chip = A(20, 255, 255, 255), ChipHover = A(36, 255, 255, 255), Line = A(36, 255, 255, 255),
                Kinds = new[] { C(255, 138, 179), C(255, 196, 107), C(253, 230, 138), C(134, 239, 172), C(196, 181, 253) } },
            new ThemeSet { Name = "Frost", Bg = C(238, 242, 251), Card = C(246, 248, 253), CardBorder = C(214, 221, 236), Track = C(240, 243, 250),
                TrackHover = C(232, 237, 248), SwitchOff = C(201, 207, 223), Text = C(20, 26, 46), Muted = C(79, 86, 114), Faint = C(107, 114, 144),
                Raised = C(255, 255, 255), RaisedHover = C(243, 246, 252), Accent = 6, Light = true,
                Glow1 = A(255, 165, 180, 252), Glow2 = A(247, 125, 211, 252), Glow3 = A(234, 249, 168, 212),
                Glass = A(140, 255, 255, 255), Chip = A(170, 255, 255, 255), ChipHover = A(235, 255, 255, 255), Line = A(60, 80, 90, 140),
                Kinds = new[] { C(79, 70, 229), C(3, 105, 161), C(161, 98, 7), C(4, 120, 87), C(190, 24, 93) } },
            new ThemeSet { Name = "Cyber", Bg = C(6, 8, 16), Card = C(16, 20, 32), CardBorder = C(30, 40, 60), Track = C(8, 10, 20),
                TrackHover = C(28, 36, 56), SwitchOff = C(44, 52, 76), Text = C(230, 251, 255), Muted = C(143, 182, 196), Faint = C(104, 140, 156),
                Raised = C(20, 26, 40), RaisedHover = C(28, 34, 52), Accent = 7,
                Glow1 = A(150, 0, 240, 255), Glow2 = A(130, 255, 43, 214), Glow3 = A(110, 90, 60, 255),
                Glass = A(14, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(34, 255, 255, 255), Line = A(46, 0, 240, 255),
                Kinds = new[] { C(0, 240, 255), C(255, 90, 220), C(255, 225, 77), C(57, 255, 159), C(157, 123, 255) } },
            new ThemeSet { Name = "Crimson", Bg = C(16, 6, 8), Card = C(32, 14, 17), CardBorder = C(60, 28, 33), Track = C(14, 5, 7),
                TrackHover = C(60, 26, 32), SwitchOff = C(82, 40, 48), Text = C(255, 240, 241), Muted = C(214, 160, 167), Faint = C(164, 114, 122),
                Raised = C(40, 17, 21), RaisedHover = C(52, 22, 27), Accent = 8,
                Glow1 = A(150, 255, 46, 77), Glow2 = A(110, 255, 176, 32), Glow3 = A(120, 150, 20, 60),
                Glass = A(16, 255, 255, 255), Chip = A(20, 255, 255, 255), ChipHover = A(36, 255, 255, 255), Line = A(38, 255, 180, 180),
                Kinds = new[] { C(255, 110, 130), C(255, 196, 90), C(255, 224, 138), C(134, 239, 172), C(255, 138, 196) } },
            new ThemeSet { Name = "Nord", Bg = C(46, 52, 64), Card = C(55, 62, 76), CardBorder = C(67, 76, 94), Track = C(40, 45, 56),
                TrackHover = C(67, 76, 94), SwitchOff = C(76, 86, 106), Text = C(236, 239, 244), Muted = C(196, 204, 218), Faint = C(154, 164, 184),
                Raised = C(59, 66, 82), RaisedHover = C(67, 76, 94), Accent = 9,
                Glow1 = A(95, 136, 192, 208), Glow2 = A(85, 129, 161, 193), Glow3 = A(75, 180, 142, 173),
                Glass = A(14, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(32, 255, 255, 255), Line = A(34, 255, 255, 255),
                Kinds = new[] { C(150, 185, 222), C(136, 192, 208), C(235, 203, 139), C(163, 190, 140), C(180, 142, 173) } },
            new ThemeSet { Name = "Toxic", Bg = C(6, 12, 6), Card = C(16, 26, 14), CardBorder = C(34, 52, 28), Track = C(5, 10, 5),
                TrackHover = C(34, 52, 28), SwitchOff = C(48, 70, 40), Text = C(242, 255, 226), Muted = C(163, 191, 147), Faint = C(122, 150, 108),
                Raised = C(20, 32, 17), RaisedHover = C(28, 42, 24), Accent = 10,
                Glow1 = A(130, 182, 255, 46), Glow2 = A(105, 25, 255, 163), Glow3 = A(90, 0, 160, 120),
                Glass = A(14, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(32, 255, 255, 255), Line = A(40, 200, 255, 120),
                Kinds = new[] { C(182, 255, 46), C(25, 255, 163), C(255, 210, 58), C(79, 216, 255), C(255, 122, 217) } },
            new ThemeSet { Name = "Candy", Bg = C(255, 243, 248), Card = C(255, 249, 252), CardBorder = C(245, 214, 228), Track = C(253, 236, 244),
                TrackHover = C(250, 225, 237), SwitchOff = C(236, 204, 220), Text = C(58, 24, 48), Muted = C(128, 80, 108), Faint = C(140, 96, 122),
                Raised = C(255, 255, 255), RaisedHover = C(255, 246, 250), Accent = 11, Light = true,
                Glow1 = A(200, 255, 170, 210), Glow2 = A(170, 190, 170, 255), Glow3 = A(170, 255, 214, 140),
                Glass = A(140, 255, 255, 255), Chip = A(170, 255, 255, 255), ChipHover = A(235, 255, 255, 255), Line = A(60, 160, 60, 110),
                Kinds = new[] { C(190, 24, 93), C(126, 34, 206), C(180, 83, 9), C(4, 120, 87), C(3, 105, 161) } },
            new ThemeSet { Name = "Mint", Bg = C(236, 248, 243), Card = C(245, 252, 249), CardBorder = C(205, 230, 218), Track = C(232, 244, 239),
                TrackHover = C(220, 238, 230), SwitchOff = C(196, 220, 208), Text = C(16, 42, 32), Muted = C(66, 104, 88), Faint = C(88, 122, 106),
                Raised = C(255, 255, 255), RaisedHover = C(244, 251, 248), Accent = 2, Light = true,
                Glow1 = A(190, 134, 239, 172), Glow2 = A(170, 125, 211, 252), Glow3 = A(150, 253, 224, 71),
                Glass = A(140, 255, 255, 255), Chip = A(170, 255, 255, 255), ChipHover = A(235, 255, 255, 255), Line = A(60, 40, 110, 90),
                Kinds = new[] { C(4, 120, 87), C(3, 105, 161), C(161, 98, 7), C(109, 40, 217), C(190, 24, 93) } },
            new ThemeSet { Name = "Galaxy", Bg = C(10, 6, 24), Card = C(22, 16, 44), CardBorder = C(44, 34, 80), Track = C(8, 5, 20),
                TrackHover = C(44, 34, 80), SwitchOff = C(60, 48, 100), Text = C(244, 240, 255), Muted = C(182, 170, 220), Faint = C(136, 124, 178),
                Raised = C(28, 20, 54), RaisedHover = C(38, 28, 70), Accent = 12,
                Glow1 = A(160, 124, 58, 237), Glow2 = A(120, 236, 72, 153), Glow3 = A(130, 37, 99, 235),
                Glass = A(15, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(34, 255, 255, 255), Line = A(38, 200, 180, 255),
                Kinds = new[] { C(196, 181, 253), C(125, 211, 252), C(253, 224, 71), C(134, 239, 172), C(249, 168, 212) } },
            new ThemeSet { Name = "Royal", Bg = C(16, 10, 26), Card = C(30, 20, 44), CardBorder = C(60, 44, 78), Track = C(13, 8, 22),
                TrackHover = C(58, 42, 76), SwitchOff = C(76, 58, 96), Text = C(255, 248, 232), Muted = C(212, 192, 160), Faint = C(160, 142, 118),
                Raised = C(36, 24, 52), RaisedHover = C(46, 31, 64), Accent = 13,
                Glow1 = A(140, 168, 85, 247), Glow2 = A(120, 234, 179, 8), Glow3 = A(100, 124, 45, 140),
                Glass = A(15, 255, 255, 255), Chip = A(18, 255, 255, 255), ChipHover = A(34, 255, 255, 255), Line = A(44, 250, 214, 110),
                Kinds = new[] { C(250, 214, 110), C(196, 181, 253), C(253, 186, 116), C(134, 239, 172), C(249, 168, 212) } },
            new ThemeSet { Name = "Lava", Bg = C(20, 12, 10), Card = C(36, 22, 18), CardBorder = C(66, 40, 30), Track = C(17, 10, 8),
                TrackHover = C(64, 38, 28), SwitchOff = C(86, 54, 42), Text = C(255, 243, 236), Muted = C(222, 178, 156), Faint = C(170, 128, 108),
                Raised = C(44, 27, 21), RaisedHover = C(56, 34, 26), Accent = 4,
                Glow1 = A(160, 249, 115, 22), Glow2 = A(130, 239, 68, 68), Glow3 = A(120, 250, 204, 21),
                Glass = A(16, 255, 255, 255), Chip = A(20, 255, 255, 255), ChipHover = A(36, 255, 255, 255), Line = A(40, 255, 190, 150),
                Kinds = new[] { C(253, 186, 116), C(252, 165, 165), C(253, 224, 71), C(134, 239, 172), C(249, 168, 212) } },
            new ThemeSet { Name = "Vapor", Bg = C(20, 10, 34), Card = C(34, 20, 54), CardBorder = C(66, 42, 98), Track = C(16, 8, 28),
                TrackHover = C(64, 40, 96), SwitchOff = C(82, 56, 116), Text = C(255, 240, 252), Muted = C(214, 176, 222), Faint = C(164, 128, 176),
                Raised = C(40, 24, 64), RaisedHover = C(52, 31, 80), Accent = 14,
                Glow1 = A(150, 255, 94, 196), Glow2 = A(130, 0, 229, 200), Glow3 = A(120, 124, 58, 237),
                Glass = A(16, 255, 255, 255), Chip = A(20, 255, 255, 255), ChipHover = A(36, 255, 255, 255), Line = A(44, 255, 150, 230),
                Kinds = new[] { C(255, 138, 220), C(94, 234, 212), C(253, 230, 138), C(134, 239, 172), C(196, 181, 253) } },
            new ThemeSet { Name = "Ice", Bg = C(236, 246, 252), Card = C(246, 251, 254), CardBorder = C(204, 226, 240), Track = C(230, 242, 250),
                TrackHover = C(218, 235, 247), SwitchOff = C(194, 216, 232), Text = C(12, 34, 52), Muted = C(60, 94, 120), Faint = C(84, 116, 140),
                Raised = C(255, 255, 255), RaisedHover = C(243, 249, 253), Accent = 1, Light = true,
                Glow1 = A(200, 125, 211, 252), Glow2 = A(180, 165, 243, 252), Glow3 = A(160, 186, 230, 253),
                Glass = A(140, 255, 255, 255), Chip = A(170, 255, 255, 255), ChipHover = A(235, 255, 255, 255), Line = A(60, 40, 100, 150),
                Kinds = new[] { C(3, 105, 161), C(14, 116, 144), C(161, 98, 7), C(4, 120, 87), C(109, 40, 217) } },
            new ThemeSet { Name = "Peach", Bg = C(255, 245, 238), Card = C(255, 250, 246), CardBorder = C(245, 220, 204), Track = C(253, 238, 228),
                TrackHover = C(250, 228, 214), SwitchOff = C(236, 210, 194), Text = C(60, 30, 18), Muted = C(130, 84, 62), Faint = C(140, 98, 76),
                Raised = C(255, 255, 255), RaisedHover = C(255, 248, 243), Accent = 4, Light = true,
                Glow1 = A(200, 253, 186, 116), Glow2 = A(180, 252, 165, 165), Glow3 = A(170, 253, 224, 71),
                Glass = A(140, 255, 255, 255), Chip = A(170, 255, 255, 255), ChipHover = A(235, 255, 255, 255), Line = A(60, 160, 90, 50),
                Kinds = new[] { C(194, 65, 12), C(190, 24, 93), C(161, 98, 7), C(4, 120, 87), C(109, 40, 217) } },
        };

        /// <summary>A theme by its saved index (out of range: Aurora).</summary>
        public static ThemeSet Get(int i) { return Themes[ValidIndex(i)]; }

        /// <summary>A saved theme index made valid. Anything unknown (like the old "your own theme" index) is Aurora.</summary>
        public static int ValidIndex(int i) { return i >= 0 && i < Themes.Length ? i : 0; }

        public static void UseTheme(int i)
        {
            ThemeIndex = ValidIndex(i);
            var t = Get(ThemeIndex);
            Bg = t.Bg; Card = t.Card; CardBorder = t.CardBorder; Track = t.Track; TrackHover = t.TrackHover; SwitchOff = t.SwitchOff;
            Text = t.Text; Muted = t.Muted; Faint = t.Faint; Raised = t.Raised; RaisedHover = t.RaisedHover; Light = t.Light;
            Glow1 = t.Glow1; Glow2 = t.Glow2; Glow3 = t.Glow3; Glass = t.Glass; Chip = t.Chip; ChipHover = t.ChipHover; Line = t.Line;
            Kinds = t.Kinds ?? DarkKinds;
        }

        /// <summary>The current palette in a fixed order (used to recolor a live window when the theme changes).</summary>
        public static Color[] Palette()
        {
            return new[] { Bg, Card, CardBorder, Track, TrackHover, SwitchOff, Text, Muted, Faint, Raised, RaisedHover };
        }

        /// <summary>
        /// Hover on glass: keeps the see-through chip (so the glows still show) and adds a soft accent tint.
        /// A solid hover fill would hide the backdrop, most of all in the light themes.
        /// </summary>
        public static void FillGlassHover(Graphics g, GraphicsPath p, bool hot, float alpha = 1f)
        {
            using (var b = new SolidBrush(Fade(Chip, alpha))) g.FillPath(b, p);
            if (hot) using (var b = new SolidBrush(Fade(Accent1, (Light ? 0.12f : 0.16f) * alpha))) g.FillPath(b, p);
        }

        /// <summary>Text color on top of a soft (faded) accent fill.</summary>
        public static Color OnSoftAccent { get { return Light ? Text : Color.White; } }

        public static Color Accent1 = Color.FromArgb(139, 107, 255);
        public static Color Accent2 = Color.FromArgb(47, 211, 240);

        public struct AccentSet { public string Name; public Color A, B; }
        public static readonly AccentSet[] Accents =
        {
            new AccentSet { Name = "Purple", A = Color.FromArgb(139, 107, 255), B = Color.FromArgb(47, 211, 240) },
            new AccentSet { Name = "Blue",   A = Color.FromArgb(37, 99, 235),  B = Color.FromArgb(34, 211, 238) },
            new AccentSet { Name = "Green",  A = Color.FromArgb(16, 163, 107), B = Color.FromArgb(132, 220, 60) },
            new AccentSet { Name = "Red",    A = Color.FromArgb(200, 30, 60),  B = Color.FromArgb(255, 105, 140) },
            new AccentSet { Name = "Orange", A = Color.FromArgb(234, 88, 12),  B = Color.FromArgb(250, 204, 21) },
            new AccentSet { Name = "Pink",   A = Color.FromArgb(255, 77, 141), B = Color.FromArgb(255, 176, 59) },
            new AccentSet { Name = "Indigo", A = Color.FromArgb(91, 91, 240),  B = Color.FromArgb(14, 165, 233) },
            new AccentSet { Name = "Neon",   A = Color.FromArgb(0, 200, 255),  B = Color.FromArgb(255, 64, 214) },
            new AccentSet { Name = "Ember",  A = Color.FromArgb(240, 40, 72),  B = Color.FromArgb(255, 170, 30) },
            new AccentSet { Name = "Arctic", A = Color.FromArgb(94, 129, 172), B = Color.FromArgb(136, 192, 208) },
            new AccentSet { Name = "Lime",   A = Color.FromArgb(101, 180, 10), B = Color.FromArgb(20, 210, 150) },
            new AccentSet { Name = "Rose",   A = Color.FromArgb(236, 72, 153), B = Color.FromArgb(168, 85, 247) },
            new AccentSet { Name = "Cosmic", A = Color.FromArgb(124, 58, 237), B = Color.FromArgb(236, 72, 153) },
            new AccentSet { Name = "Gold",   A = Color.FromArgb(202, 138, 4),  B = Color.FromArgb(250, 214, 110) },
            new AccentSet { Name = "Vapor",  A = Color.FromArgb(255, 94, 196), B = Color.FromArgb(0, 214, 190) },
        };

        public static void UseAccent(int i)
        {
            var a = Accents[Math.Max(0, Math.Min(Accents.Length - 1, i))];
            Accent1 = a.A;
            Accent2 = a.B;
            OnAccent = InkOn(a.A, a.B);
        }

        /// <summary>White, or a dark brown on light colors like Gold, where white is hard to see.</summary>
        public static Color InkOn(Color a, Color b)
        {
            var m = Mix(a, b, 0.5f);
            Func<int, double> lin = v => { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            double light = 0.2126 * lin(m.R) + 0.7152 * lin(m.G) + 0.0722 * lin(m.B);
            return 1.05 / (light + 0.05) < 2.15 ? Color.FromArgb(38, 22, 4) : Color.White;
        }

        /// <summary>The color of words and icons on the accent colors.</summary>
        public static Color OnAccent = Color.White;
        public static readonly Color Danger1 = Color.FromArgb(255, 77, 109);
        public static readonly Color Danger2 = Color.FromArgb(255, 140, 76);
        public static readonly Color Good = Color.FromArgb(61, 220, 151);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        // which size each font was made for, so a size change can swap it for the same font at the new size
        static readonly Dictionary<Font, KeyValuePair<float, bool>> fontSizes = new Dictionary<Font, KeyValuePair<float, bool>>(new SameObject<Font>());

        public static Font F(float px, bool semibold = false)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string key = px.ToString(inv) + (semibold ? "s" : "r") + "@" + Scale.ToString(inv);
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
                fonts[key] = f;
                fontSizes[f] = new KeyValuePair<float, bool>(px, semibold);
            }
            return f;
        }

        static string displayName;

        /// <summary>The font of big names and numbers: a classic book face. (Windows has it; without it, the normal font.)</summary>
        public static Font Display(float px)
        {
            string key = "d" + px.ToString(System.Globalization.CultureInfo.InvariantCulture) + "@" + Scale.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Font f;
            if (fonts.TryGetValue(key, out f)) return f;
            if (displayName == null)
            {
                displayName = "Segoe UI Semibold";
                try { using (var ff = new FontFamily("Palatino Linotype")) displayName = ff.Name; } catch (ArgumentException) { }
            }
            f = new Font(displayName, px * Scale, displayName.StartsWith("P") ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            fonts[key] = f;
            displaySizes[f] = px;
            return f;
        }

        static readonly Dictionary<Font, float> displaySizes = new Dictionary<Font, float>(new SameObject<Font>());

        /// <summary>The same app font at the current size, or null if f isn't one of the app's fonts.</summary>
        public static Font Rescaled(Font f)
        {
            KeyValuePair<float, bool> k; float d;
            if (f != null && displaySizes.TryGetValue(f, out d)) return Display(d);
            if (f == null || !fontSizes.TryGetValue(f, out k)) return null;
            return F(k.Key, k.Value);
        }

        sealed class SameObject<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T a, T b) { return ReferenceEquals(a, b); }
            public int GetHashCode(T o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }

        public static void Hi(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        /// <summary>
        /// Set while a clickable control paints: every clickable region is square (Rafael's rule), so
        /// Round and the dot helpers below draw plain rectangles then. Cards and windows stay rounded.
        /// </summary>
        [ThreadStatic] public static bool Square;

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (Square) { p.AddRectangle(r); return p; }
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

        // A round marker (switch knob, number badge, hover spot), or a square one inside clickable controls.
        public static void FillDot(Graphics g, Brush b, RectangleF r) { if (Square) g.FillRectangle(b, r); else g.FillEllipse(b, r); }
        public static void FillDot(Graphics g, Brush b, float x, float y, float w, float h) { FillDot(g, b, new RectangleF(x, y, w, h)); }
        public static void DrawDot(Graphics g, Pen p, RectangleF r) { if (Square) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); else g.DrawEllipse(p, r); }
        public static void DrawDot(Graphics g, Pen p, float x, float y, float w, float h) { DrawDot(g, p, new RectangleF(x, y, w, h)); }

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

        /// <summary>The icon in the exe (the default purple look).</summary>
        static Icon ShippedIcon()
        {
            try { return Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath) ?? SystemIcons.Application; }
            catch { return SystemIcons.Application; }
        }
    }
}
