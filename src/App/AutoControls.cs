using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Stats > Where it clicked: your screens as outlines, and a glow where the clicks of the last run landed
    /// (brighter = more clicks there). Hover shows how many clicks fell near the mouse.
    /// </summary>
    class HeatMap : SkControl
    {
        Point[] spots = new Point[0];
        float[,] grid;
        float peak;
        const int Cols = 96, Rows = 54;
        Rectangle world = Rectangle.Empty;   // the screens' outer box, in screen pixels
        Point hoverAt = new Point(-1, -1);
        public override bool Clickable { get { return false; } }
        protected override bool SquareShapes { get { return false; } }

        public int Count { get { return spots.Length; } }

        public void SetSpots(Point[] p)
        {
            if (p == null) p = new Point[0];
            if (p.Length == spots.Length && (p.Length == 0 || p[p.Length - 1] == spots[spots.Length - 1])) return;
            spots = p;
            Build();
            Invalidate();
        }

        void Build()
        {
            world = PointMap.Screens.Length > 0 ? PointMap.Screens.Aggregate(Rectangle.Union) : SystemInformation.VirtualScreen;
            grid = new float[Cols, Rows];
            peak = 0;
            if (world.Width <= 0 || world.Height <= 0) return;
            foreach (var s in spots)
            {
                int cx = (int)((s.X - world.X) * (long)Cols / world.Width), cy = (int)((s.Y - world.Y) * (long)Rows / world.Height);
                // a small soft brush, so single clicks show and crowds add up
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x < 0 || y < 0 || x >= Cols || y >= Rows) continue;
                        float w = (float)Math.Exp(-(dx * dx + dy * dy) / 2.2);
                        grid[x, y] += w;
                        if (grid[x, y] > peak) peak = grid[x, y];
                    }
            }
        }

        RectangleF MapRect()
        {
            if (world.Width <= 0 || world.Height <= 0) world = SystemInformation.VirtualScreen;
            float pad = Theme.SF(6);
            float k = Math.Min((Width - 2 * pad) / world.Width, (Height - 2 * pad - Theme.SF(18)) / world.Height);
            float w = world.Width * k, h = world.Height * k;
            float room = Height - 2 * pad - Theme.SF(18);
            return new RectangleF((Width - w) / 2f, pad + Math.Max(0, (room - h) / 2f), w, h);   // centered above the footer
        }

        protected override void OnMouseMove(MouseEventArgs e) { hoverAt = e.Location; Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverAt = new Point(-1, -1); Invalidate(); base.OnMouseLeave(e); }

        protected override void Draw(Graphics g)
        {
            var r = MapRect();
            float k = r.Width / Math.Max(1, world.Width);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var s in PointMap.Screens.Length > 0 ? PointMap.Screens : new[] { SystemInformation.VirtualScreen })
            {
                var sr = new RectangleF(r.X + (s.X - world.X) * k, r.Y + (s.Y - world.Y) * k, s.Width * k, s.Height * k);
                using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.6f))) g.FillRectangle(b, sr);
                using (var p = new Pen(Theme.Line, 1f)) g.DrawRectangle(p, sr.X, sr.Y, sr.Width, sr.Height);
            }
            if (grid != null && peak > 0)
            {
                float cw = r.Width / Cols, ch = r.Height / Rows;
                g.SmoothingMode = SmoothingMode.None;   // no seams between cells
                for (int x = 0; x < Cols; x++)
                    for (int y = 0; y < Rows; y++)
                    {
                        if (grid[x, y] < 0.7f) continue;
                        // log scale: a single click stays visible next to a spot clicked thousands of times
                        float v = (float)(Math.Log(1 + grid[x, y]) / Math.Log(1 + Math.Max(peak, 2f)));
                        Color c = v < 0.5f ? Theme.Mix(Theme.Accent1, Theme.Accent2, v * 2) : Theme.Mix(Theme.Accent2, Color.FromArgb(255, 236, 120), (v - 0.5f) * 2);
                        using (var b = new SolidBrush(Color.FromArgb((int)(25 + 215 * v), c))) g.FillRectangle(b, r.X + x * cw, r.Y + y * ch, cw, ch);
                    }
            }
            string foot = spots.Length == 0 ? "No clicks yet. Run something and come back."
                        : spots.Length.ToString("N0") + (spots.Length == 1 ? " click" : " clicks") + " in the last run" + (spots.Length >= ClickEngine.MaxSpots ? " (the first " + ClickEngine.MaxSpots.ToString("N0") + ")" : "");
            if (r.Contains(hoverAt) && spots.Length > 0)
            {
                // clicks within ~3% of the screen around the mouse
                int sx = world.X + (int)((hoverAt.X - r.X) / k), sy = world.Y + (int)((hoverAt.Y - r.Y) / k);
                int rad = Math.Max(20, world.Width / 30);
                int n = spots.Count(p => Math.Abs(p.X - sx) <= rad && Math.Abs(p.Y - sy) <= rad);
                foot = n + (n == 1 ? " click" : " clicks") + " near " + sx + ", " + sy;
            }
            Theme.DrawText(g, foot, Theme.F(11f), Theme.Muted, new RectangleF(0, Height - Theme.SF(18), Width, Theme.SF(18)), StringAlignment.Center);
        }
    }

    /// <summary>
    /// "What it saw": the screen shots saved when a picture wasn't found in time. Pick one to see it,
    /// then capture a fresh picture from it (the game changed a button) without going back to the game.
    /// </summary>
    class MissesForm : Form
    {
        readonly List<FileInfo> files;
        int pick;
        Bitmap shown;
        readonly PillButton btnRecapture, btnFolder, btnClear, btnClose;
        /// <summary>Recapture was pressed: the snapshot file, and the picture name in it (may be several, comma separated).</summary>
        public event Action<string, string> Recapture;
        const int W = 820, H = 520, ListW = 250, RowH = 52;
        int top0;

        public MissesForm(string prefer)
        {
            Text = "What it saw";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Theme.Card;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            files = List();
            if (!string.IsNullOrEmpty(prefer))
            {
                int k = files.FindIndex(f => string.Equals(WhatOf(f.Name), prefer, StringComparison.OrdinalIgnoreCase) || WhatOf(f.Name).Split(new[] { ", " }, StringSplitOptions.None).Contains(prefer));
                if (k >= 0) pick = k;
            }
            btnRecapture = Btn("Capture a new picture from it", "image", W - 16 - 250, H - 52, 250, true);
            btnFolder = Btn("Open folder", "folder", ListW + 16, H - 52, 130, false);
            btnClear = Btn("Delete all", "trash", ListW + 152, H - 52, 110, false);
            btnClose = new PillButton { Text = "Close", FontPx = 12f };
            btnClose.Bounds = new Rectangle(Theme.S(16), Theme.S(H - 52), Theme.S(ListW - 32), Theme.S(36));
            Controls.Add(btnClose);
            btnClose.Pressed += (s, e) => Close();
            btnFolder.Pressed += (s, e) => { try { Directory.CreateDirectory(ClickEngine.MissDir); System.Diagnostics.Process.Start("explorer.exe", "\"" + ClickEngine.MissDir + "\""); } catch { } };
            btnClear.Pressed += (s, e) =>
            {
                foreach (var f in files) try { f.Delete(); } catch { }
                files.Clear();
                Show(-1);
            };
            btnRecapture.Pressed += (s, e) =>
            {
                if (pick < 0 || pick >= files.Count) return;
                var h = Recapture; var f = files[pick];
                Close();
                if (h != null) h(f.FullName, WhatOf(f.Name));
            };
            Show(files.Count > 0 ? pick : -1);
        }

        PillButton Btn(string text, string icon, int x, int y, int w, bool primary)
        {
            var b = new PillButton { Text = text, Icon = icon, Primary = primary, FontPx = 12f };
            b.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(36));
            Controls.Add(b);
            return b;
        }

        public static List<FileInfo> List()
        {
            try
            {
                if (!Directory.Exists(ClickEngine.MissDir)) return new List<FileInfo>();
                return new DirectoryInfo(ClickEngine.MissDir).GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            }
            catch { return new List<FileInfo>(); }
        }

        /// <summary>"Sell  2026-12-16 15-04-05  @0,0.png" gives "Sell".</summary>
        public static string WhatOf(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file);
            int k = n.IndexOf("  ", StringComparison.Ordinal);
            return k > 0 ? n.Substring(0, k) : n;
        }

        /// <summary>Where on screen the snapshot's top left corner was (the "@x,y" in its name).</summary>
        public static Point OriginOf(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file);
            int at = n.LastIndexOf('@');
            if (at < 0) return Point.Empty;
            var p = n.Substring(at + 1).Split(',');
            int x, y;
            return p.Length == 2 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) ? new Point(x, y) : Point.Empty;
        }

        void Show(int i)
        {
            pick = i;
            if (shown != null) { shown.Dispose(); shown = null; }
            if (i >= 0 && i < files.Count)
                try { using (var fs = new FileStream(files[i].FullName, FileMode.Open, FileAccess.Read)) using (var b = new Bitmap(fs)) shown = new Bitmap(b); } catch { }
            btnRecapture.Locked = shown == null;
            btnClear.Locked = files.Count == 0;
            Invalidate();
        }

        RectangleF Row(int i) { return new RectangleF(0, Theme.SF(52 + (i - top0) * RowH), Theme.SF(ListW), Theme.SF(RowH)); }
        int VisibleRows { get { return (H - 52 - 64) / RowH; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            for (int i = top0; i < files.Count && i < top0 + VisibleRows; i++)
                if (Row(i).Contains(e.Location)) { Show(i); return; }
            if (e.Y < Theme.S(44)) Native.DragWindow(Handle);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            top0 = Math.Max(0, Math.Min(Math.Max(0, files.Count - VisibleRows), top0 - Math.Sign(e.Delta)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if ((k == Keys.Down || k == Keys.Up) && files.Count > 0)
            {
                int n = Math.Max(0, Math.Min(files.Count - 1, pick + (k == Keys.Down ? 1 : -1)));
                if (n < top0) top0 = n;
                if (n >= top0 + VisibleRows) top0 = n - VisibleRows + 1;
                Show(n);
                return true;
            }
            return base.ProcessCmdKey(ref msg, k);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnFormClosed(FormClosedEventArgs e) { if (shown != null) shown.Dispose(); base.OnFormClosed(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            Theme.DrawText(g, "WHAT IT SAW WHEN A PICTURE WASN'T FOUND", Theme.F(11f, true), Theme.Muted, new RectangleF(Theme.SF(16), Theme.SF(12), Theme.SF(W - 32), Theme.SF(24)), StringAlignment.Near);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, Theme.SF(ListW), Theme.SF(44), Theme.SF(ListW), Theme.SF(H - 64));
            if (files.Count == 0)
            {
                Theme.DrawText(g, "Nothing here yet.\nWhen a Wait for image or Find any step gives up, or Find image sees none of its pictures for a minute, the screen it looked at is saved here.",
                    Theme.F(12.5f), Theme.Muted, new RectangleF(Theme.SF(ListW + 30), Theme.SF(150), Theme.SF(W - ListW - 60), Theme.SF(120)), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }
            for (int i = top0; i < files.Count && i < top0 + VisibleRows; i++)
            {
                var r = Row(i);
                if (i == pick)
                {
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.2f))) g.FillRectangle(b, r);
                    using (var b = new SolidBrush(Theme.Accent1)) g.FillRectangle(b, r.X, r.Y, Theme.SF(3), r.Height);
                }
                var f = files[i];
                Theme.DrawText(g, WhatOf(f.Name), Theme.F(12.5f, i == pick), Theme.Text, new RectangleF(Theme.SF(16), r.Y + Theme.SF(6), r.Width - Theme.SF(24), Theme.SF(22)), StringAlignment.Near);
                Theme.DrawText(g, f.LastWriteTime.ToString("d MMM, HH:mm:ss"), Theme.F(10.5f), Theme.Muted, new RectangleF(Theme.SF(16), r.Y + Theme.SF(27), r.Width - Theme.SF(24), Theme.SF(18)), StringAlignment.Near);
            }
            if (files.Count > VisibleRows)
                Theme.DrawText(g, (top0 + 1) + "-" + Math.Min(files.Count, top0 + VisibleRows) + " of " + files.Count + "  (scroll)", Theme.F(10f), Theme.Faint,
                    new RectangleF(0, Theme.SF(H - 84), Theme.SF(ListW), Theme.SF(18)), StringAlignment.Center);
            var area = new RectangleF(Theme.SF(ListW + 16), Theme.SF(52), Theme.SF(W - ListW - 32), Theme.SF(H - 52 - 64 - 8));
            if (shown != null)
            {
                float k = Math.Min(area.Width / shown.Width, area.Height / shown.Height);
                k = Math.Min(k, 1f);
                float w = shown.Width * k, h = shown.Height * k;
                var dst = new RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(shown, dst);
                using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, dst.X, dst.Y, dst.Width, dst.Height);
            }
        }
    }
}
