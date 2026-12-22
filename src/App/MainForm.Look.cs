using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AC
{
    /// <summary>
    /// The main window's look: the menu down the left side, the page's name over the page, and the dock with the Start button
    /// under it. What never moves (panels, lines, rings) is part of the backdrop, so it shows through everything on it.
    /// </summary>
    partial class MainForm : IGlassScene
    {
        // where things are, in unscaled pixels (the window's normal size is W x H)
        const int RailW = 232, PageX = 256, PageY = 66, DockY = 480, DockH = 98;

        static readonly NavRail.Item[] NavItems =
        {
            new NavRail.Item { Name = "Click", Icon = "target", Title = "Click", Sub = "Clicks for you, at your speed" },
            new NavRail.Item { Name = "Sequence", Icon = "list", Title = "Sequence", Sub = "Your spots, one after the other" },
            new NavRail.Item { Name = "Image", Icon = "image", Title = "Image", Sub = "Finds pictures on your screen and clicks them" },
            new NavRail.Item { Name = "Macro", Icon = "keyboard", Title = "Macro", Sub = "Records and plays your keys and clicks" },
            new NavRail.Item { Name = "Circuit", Icon = "route", Title = "Circuit", Sub = "Your macro as blocks joined by wires" },
            new NavRail.Item { Name = "Sessions", Icon = "bookmark", Title = "Sessions", Sub = "Your saved setups, playlists and the Gallery" },
            new NavRail.Item { Name = "Settings", Icon = "gear", Title = "Settings", Sub = "Hotkeys, themes, updates and more" },
            new NavRail.Item { Name = "Stats", Icon = "chart", Title = "Stats", Sub = "What all your runs add up to" },
        };
        static readonly string[] NavGroups = { "CLICKER", null, null, "MACROS", null, "YOUR THINGS", null, null };

        /// <summary>The window's name and the page's name (the rest of the window is controls and the backdrop).</summary>
        void PaintTitles(Graphics g)
        {
            g.DrawImage(titleIcon, Theme.S(19), Theme.S(17));
            var nf = Theme.Display(20f);
            Theme.DrawText(g, AppInfo.Name, nf, Theme.Text, new RectangleF(Theme.SF(66), Theme.SF(11), Theme.SF(RailW - 70), Theme.SF(28)), StringAlignment.Near);
            string ver = AppInfo.Version.Substring(0, AppInfo.Version.LastIndexOf('.'));
            Theme.DrawText(g, "Version " + ver + "  ·  " + AppInfo.Author, Theme.F(10.5f), Theme.Muted, new RectangleF(Theme.SF(67), Theme.SF(37), Theme.SF(RailW - 71), Theme.SF(16)), StringAlignment.Near);
            if (tabs == null) return;
            var it = tabs.Current;
            var tf = Theme.Display(26f);
            var at = new RectangleF(Theme.SF(PageX + colX - 2), Theme.SF(6), Theme.SF(220), Theme.SF(34));
            float w = Math.Max(2, g.MeasureString(it.Title, tf).Width);
            using (var b = new LinearGradientBrush(new RectangleF(at.X, at.Y, w, at.Height), Theme.Text, Theme.Mix(Theme.Text, Theme.Accent2, Theme.Light ? 0.35f : 0.75f), 0f))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(it.Title, tf, b, at, sf);
            Theme.DrawText(g, it.Sub, Theme.F(11.5f), Theme.Muted, new RectangleF(Theme.SF(PageX + colX), Theme.SF(37), Theme.SF(330), Theme.SF(17)), StringAlignment.Near);
        }

        void TitlesChanged() { Invalidate(new Rectangle(Theme.S(RailW), 0, ClientSize.Width - Theme.S(RailW), Theme.S(PageY))); }

        /// <summary>A line that fades out on both sides, with a small diamond in its middle.</summary>
        static void Ornament(Graphics g, float cx, float cy, float half)
        {
            float d = Theme.SF(3.2f), gap = Theme.SF(8), t = Math.Max(1f, Theme.SF(1));
            Color on = Theme.Fade(Theme.Accent2, Theme.Light ? 0.8f : 0.65f), off = Theme.Fade(Theme.Accent2, 0f);
            var l = new RectangleF(cx - half, cy - t / 2, half - gap, t);
            using (var b = new LinearGradientBrush(new RectangleF(l.X - 1, l.Y - 1, l.Width + 2, t + 2), off, on, 0f)) g.FillRectangle(b, l);
            l.X = cx + gap;
            using (var b = new LinearGradientBrush(new RectangleF(l.X - 1, l.Y - 1, l.Width + 2, t + 2), on, off, 0f)) g.FillRectangle(b, l);
            using (var b = new SolidBrush(on)) g.FillPolygon(b, new[] { new PointF(cx, cy - d), new PointF(cx + d, cy), new PointF(cx, cy + d), new PointF(cx - d, cy) });
        }

        void IGlassScene.PaintScene(Graphics g, Size size)
        {
            float w = size.Width, h = size.Height, rail = Theme.SF(RailW);
            float dockY = h - Theme.SF(H - DockY);
            var orb = new PointF(Theme.SF(PageX - 4 + DockH / 2f), dockY + Theme.SF(DockH / 2f));

            // rings around the Start button, across the whole page, like the dial of an old astronomical clock
            var clip = g.Save();
            g.SetClip(new RectangleF(rail, 0, w - rail, h));
            float[] radii = { 86, 150, 158, 246, 360, 368, 500 };
            for (int i = 0; i < radii.Length; i++)
            {
                float r = Theme.SF(radii[i]);
                using (var pen = new Pen(Theme.Fade(Theme.Accent2, (Theme.Light ? 0.30f : 0.17f) * (1f - i * 0.10f)), Math.Max(1f, Theme.SF(1)))) g.DrawEllipse(pen, orb.X - r, orb.Y - r, r * 2, r * 2);
            }
            using (var pen = new Pen(Theme.Fade(Theme.Accent2, Theme.Light ? 0.26f : 0.15f), Math.Max(1f, Theme.SF(1))))
                for (int i = 0; i < 120; i++)
                {
                    double a = i * Math.PI / 60;
                    float r1 = Theme.SF(150), r2 = Theme.SF(158), r3 = Theme.SF(360), r4 = Theme.SF(i % 10 == 0 ? 380 : 368);
                    float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
                    if (i % 2 == 0) g.DrawLine(pen, orb.X + cos * r1, orb.Y + sin * r1, orb.X + cos * r2, orb.Y + sin * r2);
                    g.DrawLine(pen, orb.X + cos * r3, orb.Y + sin * r3, orb.X + cos * r4, orb.Y + sin * r4);
                }
            g.Restore(clip);

            // the menu's panel: darker, with a lit edge
            var side = new RectangleF(0, 0, rail, h);
            using (var b = new LinearGradientBrush(new RectangleF(0, -1, rail, h + 2), Color.FromArgb(Theme.Light ? 120 : 60, Theme.Light ? Color.White : Color.Black), Color.FromArgb(Theme.Light ? 70 : 130, Theme.Light ? Color.White : Color.Black), 90f)) g.FillRectangle(b, side);
            using (var b = new LinearGradientBrush(new RectangleF(rail - 1, -1, 2, h + 2), Color.Transparent, Color.Transparent, 90f))
            {
                b.InterpolationColors = new ColorBlend(4)
                {
                    Colors = new[] { Theme.Fade(Theme.Accent2, 0.7f), Theme.Fade(Theme.Accent2, 0.25f), Theme.Fade(Theme.Accent1, 0.5f), Theme.Fade(Theme.Accent1, 0.1f) },
                    Positions = new[] { 0f, 0.35f, 0.75f, 1f }
                };
                g.FillRectangle(b, rail - 1, 0, Math.Max(1f, Theme.SF(1)), h);
            }
            Ornament(g, rail / 2f, Theme.SF(70), rail * 0.42f);
            Ornament(g, rail / 2f, h - Theme.SF(52), rail * 0.42f);

            // the dock
            var dock = new RectangleF(Theme.SF(PageX - 8), dockY, w - Theme.SF(PageX - 8 + 14), Theme.SF(DockH));
            if (dock.Width < 10) return;
            using (var p = Theme.Round(dock, Theme.SF(24)))
            {
                using (var b = new LinearGradientBrush(new RectangleF(dock.X - 1, dock.Y - 1, dock.Width + 2, dock.Height + 2), Theme.Fade(Theme.Accent1, Theme.Light ? 0.22f : 0.30f), Theme.Fade(Theme.Accent1, 0.03f), 0f)) g.FillPath(b, p);
                using (var b = new SolidBrush(Theme.Glass)) g.FillPath(b, p);
                using (var b = new LinearGradientBrush(new RectangleF(dock.X - 1, dock.Y - 1, dock.Width + 2, dock.Height + 2), Theme.Fade(Theme.Accent2, 0.85f), Theme.Fade(Theme.Accent2, 0.18f), 20f))
                using (var pen = new Pen(b, Math.Max(1f, Theme.SF(1.2f)))) g.DrawPath(pen, p);
            }
        }
    }
}
