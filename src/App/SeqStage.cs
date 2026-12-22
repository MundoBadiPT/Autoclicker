using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Editing right on the screen: your game as it looks now, with every point and the way between them on top.
    /// Drag a point to move it, click an empty place to add one, turn the wheel over a point to change its wait,
    /// right-click it for everything else. Space plays the sequence over the picture, without clicking anything.
    /// </summary>
    class SeqStage : Form
    {
        readonly List<ClickPoint> pts;
        Bitmap shot, back;                     // the screen as it is, and a bit darker
        Rectangle vs;
        readonly HashSet<int> sel = new HashSet<int>();
        int hov = -1;
        Point mouse;
        int hovButton = -1;
        // dragging: a point (and everything picked with it), a drag's end, or a box around points
        int drag;                              // 1 points, 2 a drag's end, 3 a box, 4 a new point
        int dragRow;
        Point down;
        bool moved;
        List<Point[]> was;                     // the picked points' spots before the drag
        List<int> dragRows;
        int wheelRow = -1, wheelAt;            // the wait that was just changed
        string say; int sayUntil;
        public bool Shows(List<ClickPoint> l) { return ReferenceEquals(l, pts); }
        /// <summary>A point is being moved: undo waits until it's dropped.</summary>
        public bool Dragging { get { return drag > 0; } }

        // the preview
        readonly Timer clock = new Timer { Interval = 25 };
        List<double[]> hits = new List<double[]>();   // row, when, how long
        double length;
        int playFrom;

        /// <summary>How it plays now: its hits (row, when, how long) and how long a round is.</summary>
        public Func<KeyValuePair<List<double[]>, double>> Plan;
        /// <summary>Something changed: save it.</summary>
        public Action Changed;
        /// <summary>Undo (true) or redo.</summary>
        public Action<bool> Undo;
        /// <summary>The menu of a row (or of the picked ones).</summary>
        public Func<List<int>, ContextMenuStrip> MenuOf;
        /// <summary>New points get a picture of their spot.</summary>
        public bool TakePictures;
        /// <summary>Makes a new point (it's not in the list yet).</summary>
        public Func<ClickPoint> NewPoint = () => new ClickPoint();
        /// <summary>The points play on the beat grid: the waits don't count.</summary>
        public bool OnBeat;

        public SeqStage(List<ClickPoint> points)
        {
            pts = points;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.Black;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Edit on the screen";
            Icon = Theme.AppIcon();
            Look();
            clock.Tick += (s, e) => Invalidate();
        }

        /// <summary>Takes the picture of the screen everything is drawn on.</summary>
        void Look()
        {
            vs = SystemInformation.VirtualScreen;
            if (shot != null) { shot.Dispose(); back.Dispose(); }
            shot = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppPArgb);
            try { using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy); }
            catch { }   // the screen is locked: a black one
            back = new Bitmap(shot);
            using (var g = Graphics.FromImage(back))
            using (var b = new SolidBrush(Color.FromArgb(96, 8, 9, 14))) g.FillRectangle(b, 0, 0, vs.Width, vs.Height);
            Bounds = vs;
        }

        void LookAgain()
        {
            Hide();
            Application.DoEvents();
            System.Threading.Thread.Sleep(250);
            Look();
            Show();
            Activate();
            Say("A new picture of your screen");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { clock.Stop(); clock.Dispose(); shot.Dispose(); back.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Bounds = vs; Activate(); Invalidate(); }

        /// <summary>The list changed behind its back (a menu, undo).</summary>
        public void Renew()
        {
            sel.RemoveWhere(i => i >= pts.Count);
            hov = -1;
            if (clock.Enabled) StartPlay(false);
            Invalidate();
        }

        public void Say(string t) { say = t; sayUntil = Environment.TickCount + 3500; Invalidate(); }

        void Tell() { var h = Changed; if (h != null) h(); if (clock.Enabled) StartPlay(false); Invalidate(); }

        // ---- where things are ----

        PointF C(int x, int y) { return new PointF(x - vs.Left, y - vs.Top); }
        static float R { get { return Theme.SF(14); } }

        /// <summary>The point at a place, the picked and later ones first. end: it's the end of a drag.</summary>
        int At(Point p, out bool end)
        {
            end = false;
            int best = -1; double d0 = R * R * 1.5;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!pts[i].HasSpot) continue;
                var c = C(pts[i].X, pts[i].Y);
                double d = (c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y);
                if (d < d0 || (d == d0 && sel.Contains(i))) { d0 = d; best = i; end = false; }
                if (pts[i].Kind != 2) continue;
                c = C(pts[i].X2, pts[i].Y2);
                d = (c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y);
                if (d < d0) { d0 = d; best = i; end = true; }
            }
            return best;
        }

        // the bar on top: play, a new picture, done
        static readonly string[] Buttons = { "Play it here", "New picture of the screen", "Done" };
        static readonly string[] Icons = { "play", "image", "check" };
        static readonly int[] ButtonW = { 126, 218, 84 };
        const int HintW = 500;

        RectangleF BarRect
        {
            get
            {
                var pb = Screen.PrimaryScreen.Bounds;
                float w = Math.Min(pb.Width - Theme.SF(20), Theme.SF(ButtonW.Sum() + 8 * Buttons.Length + HintW + 24)), h = Theme.SF(52);
                float x = pb.X - vs.X + (pb.Width - w) / 2, y = pb.Y - vs.Y + Theme.SF(14);
                // out of the way of what's under it: at the bottom when a point or the mouse is there while dragging
                var top = new RectangleF(x, y, w, h);
                if ((drag > 0 && drag != 3 && mouse.Y < y + h + Theme.SF(90)) || (drag == 0 && low)) top.Y = pb.Bottom - vs.Y - h - Theme.SF(60);
                return top;
            }
        }
        bool low;   // the bar stays at the bottom after a drag up there

        RectangleF ButtonRect(int k)
        {
            var b = BarRect;
            float x = b.Right - Theme.SF(8);
            for (int i = Buttons.Length - 1; i >= k; i--) { x -= Theme.SF(ButtonW[i]); if (i > k) x -= Theme.SF(8); }
            return new RectangleF(x, b.Y + Theme.SF(8), Theme.SF(ButtonW[k]), b.Height - Theme.SF(16));
        }

        int ButtonAt(Point p) { for (int k = 0; k < Buttons.Length; k++) if (ButtonRect(k).Contains(p)) return k; return -1; }

        // ---- the mouse ----

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (drag > 0)
            {
                if (!moved && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) < Theme.S(4)) return;
                moved = true;
                int dx = e.X - down.X, dy = e.Y - down.Y;
                if (drag == 1)
                    for (int k = 0; k < dragRows.Count; k++)
                    {
                        var p = pts[dragRows[k]]; var o = was[k];
                        p.X = o[0].X + dx; p.Y = o[0].Y + dy;
                        if (p.Kind == 2) { p.X2 = o[1].X + dx; p.Y2 = o[1].Y + dy; }
                    }
                else if (drag == 2) { pts[dragRow].X2 = was[0][1].X + dx; pts[dragRow].Y2 = was[0][1].Y + dy; }
                Invalidate();
                return;
            }
            bool end;
            int b = ButtonAt(e.Location), h = b >= 0 || BarRect.Contains(e.Location) ? -1 : At(e.Location, out end);
            Cursor = b >= 0 || h >= 0 ? Cursors.Hand : BarRect.Contains(e.Location) ? Cursors.Default : Cursors.Cross;
            if (h != hov || b != hovButton) { hov = h; hovButton = b; wheelRow = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            mouse = down = e.Location; moved = false;
            if (BarRect.Contains(e.Location)) return;
            bool end;
            int i = At(e.Location, out end);
            bool more = (ModifierKeys & (Keys.Control | Keys.Shift)) != 0;
            if (e.Button == MouseButtons.Right)
            {
                if (i >= 0 && !sel.Contains(i)) { sel.Clear(); sel.Add(i); }
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            StopPlay();
            if (i >= 0)
            {
                if (more) { if (!sel.Remove(i)) sel.Add(i); }
                else if (!sel.Contains(i)) { sel.Clear(); sel.Add(i); }
                dragRow = i;
                dragRows = end ? new List<int> { i } : sel.Contains(i) ? sel.Where(k => pts[k].HasSpot).ToList() : new List<int> { i };
                was = dragRows.Select(k => new[] { new Point(pts[k].X, pts[k].Y), new Point(pts[k].X2, pts[k].Y2) }).ToList();
                drag = end ? 2 : 1;
            }
            else drag = more ? 3 : 4;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int b = BarRect.Contains(down) ? ButtonAt(e.Location) : -1;
            if (drag == 0)
            {
                if (e.Button == MouseButtons.Left && b >= 0 && b == ButtonAt(down)) Press(b);
                else if (e.Button == MouseButtons.Right && !BarRect.Contains(e.Location) && sel.Count > 0 && MenuOf != null)
                {
                    bool end;
                    if (At(e.Location, out end) >= 0) MenuOf(sel.OrderBy(k => k).ToList()).Show(this, e.Location);
                    else { sel.Clear(); Invalidate(); }
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            int d = drag;
            low = drag != 3 && moved && BarRect.Y > Height / 2f && mouse.Y < Theme.SF(160);
            drag = 0;
            Capture = false;
            if (d == 1 || d == 2)
            {
                if (moved)
                {
                    if (d == 1) foreach (int k in dragRows) NewPicture(pts[k]);
                    Tell();
                    var nums = SeqModel.Numbers(pts);
                    Say(d == 2 ? "Moved where point " + nums[dragRow] + " drags to" : dragRows.Count > 1 ? "Moved " + dragRows.Count + " points" : "Moved point " + nums[dragRow] + " to " + pts[dragRow].X + ", " + pts[dragRow].Y);
                }
                return;
            }
            if (d == 3)
            {
                var r = Rectangle.FromLTRB(Math.Min(down.X, e.X), Math.Min(down.Y, e.Y), Math.Max(down.X, e.X), Math.Max(down.Y, e.Y));
                if (moved) for (int k = 0; k < pts.Count; k++) if (pts[k].HasSpot && r.Contains(Point.Round(C(pts[k].X, pts[k].Y)))) sel.Add(k);
                Invalidate();
                return;
            }
            AddAt(e.Location);
        }

        void AddAt(Point at)
        {
            if (pts.Count >= 500) { Say("That's the limit (500 rows)"); return; }
            var p = NewPoint();
            p.X = at.X + vs.Left; p.Y = at.Y + vs.Top;
            if (TakePictures) { p.Pic = " "; NewPicture(p); }
            // after the picked one, else at the end
            int i = sel.Count == 1 ? sel.First() + 1 : pts.Count;
            if (i < pts.Count || (i > 0 && pts[i - 1].Grouped)) p.Grouped = i > 0 && (pts[i - 1].Grouped || pts[i - 1].IsGroup) && sel.Count == 1;
            pts.Insert(i, p);
            SeqModel.Normalize(pts);
            sel.Clear(); sel.Add(i);
            Tell();
            Say("Point " + SeqModel.Numbers(pts)[i] + (OnBeat ? ". Put it on the beat grid in the big editor." : ". Turn the wheel over it to change its wait."));
        }

        /// <summary>The picture of the point's new spot, cut out of the screen's picture.</summary>
        void NewPicture(ClickPoint p)
        {
            if (string.IsNullOrEmpty(p.Pic)) return;
            int s = PointPics.Size;
            using (var b = new Bitmap(s, s, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(b)) { g.Clear(Color.Black); g.DrawImage(shot, new Rectangle(0, 0, s, s), new Rectangle(p.X - vs.Left - s / 2, p.Y - vs.Top - s / 2, s, s), GraphicsUnit.Pixel); }
                p.Pic = PointPics.Store(b);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (drag > 0) return;
            bool end;
            int i = At(e.Location, out end);
            if (i < 0) return;
            if (OnBeat) { Say("On the beat grid the waits don't count. Click its boxes in the big editor instead."); return; }
            Wait(sel.Contains(i) ? sel.ToList() : new List<int> { i }, Math.Sign(e.Delta), (ModifierKeys & Keys.Shift) != 0);
            wheelRow = i; wheelAt = Environment.TickCount;
        }

        void Wait(List<int> rows, int dir, bool fine)
        {
            foreach (int k in rows)
            {
                var p = pts[k];
                if (p.IsGroup) continue;
                int old = p.ExtraMs, step = fine ? 10 : old < 500 || (old == 500 && dir < 0) ? 50 : old < 2000 || (old == 2000 && dir < 0) ? 100 : old < 10000 || (old == 10000 && dir < 0) ? 500 : 5000;
                p.ExtraMs = Math.Max(0, Math.Min(3600000, old + dir * step));
                if (p.WaitMax > 0) p.WaitMax = Math.Max(p.ExtraMs, p.WaitMax + p.ExtraMs - old);
            }
            Tell();
        }

        void Press(int b)
        {
            if (b == 0) { if (clock.Enabled) StopPlay(); else StartPlay(true); }
            else if (b == 1) LookAgain();
            else Close();
        }

        // ---- the keyboard ----

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            var c = k & Keys.KeyCode;
            bool shift = (k & Keys.Shift) != 0, ctrl = (k & Keys.Control) != 0;
            int n = shift ? 10 : 1;
            switch (c)
            {
                case Keys.Escape: if (clock.Enabled) StopPlay(); else if (sel.Count > 0 && drag == 0) { sel.Clear(); Invalidate(); } else Close(); return true;
                case Keys.Enter: Close(); return true;
                case Keys.Space: Press(0); return true;
                case Keys.F5: LookAgain(); return true;
                case Keys.Z: if (ctrl && Undo != null) { Undo(!shift); Renew(); } return true;
                case Keys.Y: if (ctrl && Undo != null) { Undo(false); Renew(); } return true;
                case Keys.A: if (ctrl) { for (int i = 0; i < pts.Count; i++) if (pts[i].HasSpot) sel.Add(i); Invalidate(); } return true;
                case Keys.Delete: case Keys.Back: Remove(); return true;
                case Keys.Left: Nudge(-n, 0); return true;
                case Keys.Right: Nudge(n, 0); return true;
                case Keys.Up: Nudge(0, -n); return true;
                case Keys.Down: Nudge(0, n); return true;
                case Keys.Add: case Keys.Oemplus: if (!OnBeat) Wait(sel.ToList(), 1, shift); return true;
                case Keys.Subtract: case Keys.OemMinus: if (!OnBeat) Wait(sel.ToList(), -1, shift); return true;
                case Keys.Tab:
                {
                    var spots = Enumerable.Range(0, pts.Count).Where(i => pts[i].HasSpot).ToList();
                    if (spots.Count == 0) return true;
                    int now = sel.Count > 0 ? spots.IndexOf(sel.Min()) : shift ? 0 : -1;
                    sel.Clear(); sel.Add(spots[((now + (shift ? -1 : 1)) % spots.Count + spots.Count) % spots.Count]);
                    Invalidate();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, k);
        }

        void Nudge(int dx, int dy)
        {
            var rows = sel.Where(i => i < pts.Count && pts[i].HasSpot).ToList();
            if (rows.Count == 0) return;
            foreach (int i in rows) { var p = pts[i]; p.X += dx; p.Y += dy; if (p.Kind == 2) { p.X2 += dx; p.Y2 += dy; } NewPicture(p); }
            Tell();
        }

        void Remove()
        {
            var rows = sel.Where(i => i < pts.Count).OrderByDescending(i => i).ToList();
            if (rows.Count == 0 || drag > 0) return;
            foreach (int i in rows) pts.RemoveAt(i);
            SeqModel.Normalize(pts);
            sel.Clear(); hov = -1;
            Tell();
            Say(rows.Count == 1 ? "Deleted. Ctrl+Z brings it back." : "Deleted " + rows.Count + " points. Ctrl+Z brings them back.");
        }

        // ---- the preview ----

        void StartPlay(bool fresh)
        {
            var p = Plan == null ? new KeyValuePair<List<double[]>, double>(new List<double[]>(), 0) : Plan();
            hits = p.Key; length = p.Value;
            if (hits.Count == 0 || length <= 0) { StopPlay(); Say("Nothing to play yet"); return; }
            if (fresh) playFrom = Environment.TickCount;
            clock.Start();
            Invalidate();
        }

        void StopPlay() { if (!clock.Enabled) return; clock.Stop(); Invalidate(); }

        // ---- drawing ----

        static Color ColorOf(ClickPoint p, int num) { return Theme.Kinds[Math.Max(0, num - 1) % Theme.Kinds.Length]; }

        static string WaitText(ClickPoint p)
        {
            string s = p.ExtraMs >= 10000 ? SeqModel.Duration(p.ExtraMs) : p.ExtraMs + " ms";
            return p.WaitMax > p.ExtraMs ? p.ExtraMs + "-" + p.WaitMax + " ms" : s;
        }

        void Pill(Graphics g, string t, PointF at, float px, Color text, bool strong, bool middle)
        {
            var f = Theme.F(px, true);
            float w = TextRenderer.MeasureText(t, f, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(14), h = Theme.SF(px + 10);
            var r = new RectangleF(middle ? at.X - w / 2 : at.X, at.Y - h / 2, w, h);
            r.X = Math.Max(Theme.SF(4), Math.Min(Width - w - Theme.SF(4), r.X));
            r.Y = Math.Max(Theme.SF(4), Math.Min(Height - h - Theme.SF(4), r.Y));
            using (var b = new SolidBrush(Color.FromArgb(strong ? 240 : 205, Theme.Card))) g.FillRectangle(b, r);
            using (var pen = new Pen(strong ? Theme.Accent2 : Color.FromArgb(120, Theme.CardBorder), 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            Theme.DrawText(g, t, f, text, r);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(back, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            Theme.Hi(g);
            var nums = SeqModel.Numbers(pts);
            bool play = clock.Enabled;
            double now = play && length > 0 ? (Environment.TickCount - playFrom) % length : -1;

            // the way the mouse goes
            var way = Enumerable.Range(0, pts.Count).Where(i => pts[i].HasSpot && SeqModel.Plays(pts, i)).ToList();
            if (!OnBeat)
                for (int k = 0; k < way.Count; k++)
                {
                    var p = pts[way[k]];
                    var q = pts[way[(k + 1) % way.Count]];
                    if (way.Count < 2 || (k == way.Count - 1 && way.Count < 3)) break;
                    var a = p.Kind == 2 ? C(p.X2, p.Y2) : C(p.X, p.Y); var b = C(q.X, q.Y);
                    bool home = k == way.Count - 1;
                    Arrow(g, a, b, Color.FromArgb(home ? 90 : 200, Theme.Accent1), home);
                    if (!home && p.ExtraMs > 0 && way.Count <= 40) Pill(g, WaitText(p), new PointF((a.X + b.X) / 2, (a.Y + b.Y) / 2), 10.5f, Theme.Muted, false, true);
                }
            // what a drag, a spread and a search reach
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (!p.HasSpot) continue;
                var c = C(p.X, p.Y); var col = ColorOf(p, nums[i]);
                bool on = SeqModel.Plays(pts, i), lit = i == hov || sel.Contains(i);
                if (p.Kind == 2)
                {
                    var c2 = C(p.X2, p.Y2);
                    using (var pen = new Pen(Theme.Fade(col, on ? 0.95f : 0.4f), Theme.SF(4)) { EndCap = LineCap.ArrowAnchor }) g.DrawLine(pen, c, c2);
                    using (var pen = new Pen(col, Theme.SF(2))) g.DrawEllipse(pen, c2.X - Theme.SF(7), c2.Y - Theme.SF(7), Theme.SF(14), Theme.SF(14));
                }
                if (p.Spread > 0) using (var b = new SolidBrush(Theme.Fade(col, 0.22f))) g.FillEllipse(b, c.X - p.Spread, c.Y - p.Spread, 2 * p.Spread, 2 * p.Spread);
                if (lit && p.Find > 0) using (var pen = new Pen(Theme.Fade(col, 0.7f), Theme.SF(1.5f)) { DashStyle = DashStyle.Dash }) g.DrawEllipse(pen, c.X - p.Find, c.Y - p.Find, 2 * p.Find, 2 * p.Find);
                if (lit && p.ColorMode > 0 && p.EyeOn)
                {
                    var eye = C(p.EyeX, p.EyeY);
                    using (var pen = new Pen(Color.White, Theme.SF(1.5f)) { DashStyle = DashStyle.Dot }) g.DrawLine(pen, c, eye);
                    using (var b = new SolidBrush(Color.FromArgb(255, Color.FromArgb(p.Color)))) g.FillEllipse(b, eye.X - Theme.SF(6), eye.Y - Theme.SF(6), Theme.SF(12), Theme.SF(12));
                    using (var pen = new Pen(Color.White, Theme.SF(1.5f))) g.DrawEllipse(pen, eye.X - Theme.SF(6), eye.Y - Theme.SF(6), Theme.SF(12), Theme.SF(12));
                }
            }
            // the points
            for (int i = 0; i < pts.Count; i++) if (pts[i].HasSpot) DrawPoint(g, i, nums[i], now);
            DrawKeys(g, nums, now);
            if (drag == 3 && moved)
            {
                var r = RectangleF.FromLTRB(Math.Min(down.X, mouse.X), Math.Min(down.Y, mouse.Y), Math.Max(down.X, mouse.X), Math.Max(down.Y, mouse.Y));
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.15f))) g.FillRectangle(b, r);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(1.5f))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            }
            if (drag == 1 && moved && dragRow < pts.Count) Loupe(g, pts[dragRow].X, pts[dragRow].Y);
            if (drag == 2 && moved) Loupe(g, pts[dragRow].X2, pts[dragRow].Y2);
            if (hov >= 0 && drag == 0 && hov < pts.Count && !play) DrawCard(g, hov, nums[hov]);
            DrawBar(g, play);
        }

        void Arrow(Graphics g, PointF a, PointF b, Color c, bool dashed)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, d = (float)Math.Sqrt(dx * dx + dy * dy), r = R + Theme.SF(3);
            if (d < 2 * r + Theme.SF(6)) return;
            using (var cap = new AdjustableArrowCap(Theme.SF(3.5f), Theme.SF(4)))
            using (var pen = new Pen(c, Theme.SF(2)) { CustomEndCap = cap })
            {
                if (dashed) pen.DashStyle = DashStyle.Dash;
                g.DrawLine(pen, a.X + dx / d * r, a.Y + dy / d * r, b.X - dx / d * r, b.Y - dy / d * r);
            }
        }

        /// <summary>How much a row glows now: 1 when it plays, then less and less.</summary>
        float Glow(int row, double now)
        {
            if (now < 0) return 0;
            float most = 0;
            foreach (var h in hits)
            {
                if ((int)h[0] != row) continue;
                double ago = now - h[1];
                if (ago < 0) ago += length;   // the round before
                if (ago < h[2]) return 1;
                most = Math.Max(most, 1 - (float)((ago - h[2]) / 420));
            }
            return Math.Max(0, most);
        }

        void DrawPoint(Graphics g, int i, int num, double now)
        {
            var p = pts[i];
            var c = C(p.X, p.Y);
            bool on = SeqModel.Plays(pts, i), picked = sel.Contains(i), lit = i == hov;
            var col = ColorOf(p, num);
            float glow = Glow(i, now), r = R * (lit ? 1.12f : 1f);
            if (glow > 0) using (var pen = new Pen(Theme.Fade(col, glow), Theme.SF(4))) { float w = r + Theme.SF(4) + (1 - glow) * Theme.SF(34); g.DrawEllipse(pen, c.X - w, c.Y - w, 2 * w, 2 * w); }
            if (picked) using (var pen = new Pen(Color.White, Theme.SF(2.5f))) g.DrawEllipse(pen, c.X - r - Theme.SF(4), c.Y - r - Theme.SF(4), 2 * r + Theme.SF(8), 2 * r + Theme.SF(8));
            var body = new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r);
            using (var b = new SolidBrush(glow > 0.6f ? Color.White : on ? Color.FromArgb(225, col) : Color.FromArgb(150, 70, 72, 84))) g.FillEllipse(b, body);
            using (var pen = new Pen(Color.FromArgb(on ? 235 : 130, 14, 14, 20), Theme.SF(1.5f))) g.DrawEllipse(pen, body);
            Theme.DrawText(g, num.ToString(), Theme.F(num > 99 ? 9.5f : 12f, true), on ? Color.FromArgb(18, 16, 26) : Color.FromArgb(200, 200, 208), body);
            if (!string.IsNullOrEmpty(p.Name) && !lit) Pill(g, p.Name, new PointF(c.X + r + Theme.SF(6), c.Y), 11f, on ? Theme.Text : Theme.Faint, false, false);
        }

        /// <summary>What a point does, beside it.</summary>
        void DrawCard(Graphics g, int i, int num)
        {
            var p = pts[i];
            var c = C(p.X, p.Y);
            string t = (string.IsNullOrEmpty(p.Name) ? "Point " + num : p.Name) + "  ·  " + SeqModel.ActionText(p) + (p.Times > 1 ? " ×" + p.Times : "") + (OnBeat ? "" : "  ·  then waits " + WaitText(p)) + (p.Off ? "  ·  off" : "");
            Pill(g, t, new PointF(c.X + R + Theme.SF(10), c.Y), 12f, wheelRow == i && Environment.TickCount - wheelAt < 2000 ? Theme.Accent2 : Theme.Text, true, false);
            string ex = SeqModel.Extras(p);
            if (ex.Length > 0) Pill(g, ex, new PointF(c.X + R + Theme.SF(10), c.Y + Theme.SF(26)), 10.5f, Theme.Accent2, false, false);
        }

        /// <summary>Keys, texts and other sequences have no place on the screen: they're in the corner.</summary>
        void DrawKeys(Graphics g, int[] nums, double now)
        {
            var pb = Screen.PrimaryScreen.WorkingArea;
            float x = pb.X - vs.X + Theme.SF(20), y = pb.Bottom - vs.Y - Theme.SF(26);
            foreach (int i in Enumerable.Range(0, pts.Count).Where(k => !pts[k].HasSpot && !pts[k].IsGroup).Take(12))
            {
                string t = nums[i] + "  " + (string.IsNullOrEmpty(pts[i].Name) ? "" : pts[i].Name + "  ·  ") + SeqModel.ActionText(pts[i]);
                float glow = Glow(i, now);
                Pill(g, t, new PointF(x, y), 11.5f, glow > 0.3f ? Theme.Accent2 : SeqModel.Plays(pts, i) ? Theme.Text : Theme.Faint, glow > 0.3f, false);
                y -= Theme.SF(27);
            }
        }

        void Loupe(Graphics g, int sx, int sy)
        {
            int d = Theme.S(150), gap = Theme.S(34);
            var c = C(sx, sy);
            float x = c.X + gap, y = c.Y + gap;
            if (x + d > Width - 8) x = c.X - gap - d;
            if (y + d + Theme.S(30) > Height - 8) y = c.Y - gap - d - Theme.S(30);
            var r = new RectangleF(x, y, d, d);
            const int px = 15;
            var st = g.Save();
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(r);
                g.SetClip(path);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.Clear(Color.Black);
                g.DrawImage(shot, r, new RectangleF(c.X - px / 2, c.Y - px / 2, px, px), GraphicsUnit.Pixel);
                float cell = d / (float)px;
                using (var pen = new Pen(Color.White, Theme.SF(1.5f))) g.DrawRectangle(pen, x + px / 2 * cell, y + px / 2 * cell, cell, cell);
            }
            g.Restore(st);
            using (var pen = new Pen(Theme.Accent2, Theme.SF(3))) g.DrawEllipse(pen, r);
            Pill(g, sx + ", " + sy, new PointF(x + d / 2f, y + d + Theme.SF(18)), 12f, Theme.Text, true, true);
        }

        void DrawBar(Graphics g, bool play)
        {
            var b = BarRect;
            using (var f = new SolidBrush(Color.FromArgb(244, Theme.Card))) g.FillRectangle(f, b);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, b.X, b.Y, b.Width, b.Height);
            var hint = new RectangleF(b.X + Theme.SF(16), b.Y, ButtonRect(0).X - b.X - Theme.SF(26), b.Height);
            bool saying = say != null && Environment.TickCount - sayUntil < 0;
            int n = SeqModel.PointCount(pts);
            string t = saying ? say : play ? "Nothing is clicked. Space or Esc stops it."
                     : sel.Count > 1 ? sel.Count + " points picked: drag, arrow keys, Del or right-click"
                     : n == 0 ? "Click where the first point should be"
                     : "Click: add a point. Drag: move it. Wheel: its wait. Right-click: more.";
            Theme.DrawText(g, t, Theme.F(12.5f, saying), saying ? Theme.Accent2 : Theme.Text, hint, StringAlignment.Near);
            for (int k = 0; k < Buttons.Length; k++)
            {
                var r = ButtonRect(k);
                bool strong = k == 2;
                if (strong) using (var f = Theme.Grad(r, false)) g.FillRectangle(f, r);
                else using (var f = new SolidBrush(k == hovButton ? Theme.TrackHover : Theme.Track)) g.FillRectangle(f, r);
                using (var pen = new Pen(k == hovButton ? Theme.Accent2 : Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                var c = strong ? Theme.OnAccent : Theme.Text;
                Glyphs.Draw(g, k == 0 && play ? "stop" : Icons[k], r.X + Theme.SF(18), r.Y + r.Height / 2, Theme.SF(14), c);
                Theme.DrawText(g, k == 0 && play ? "Stop" : Buttons[k], Theme.F(12.5f, true), c, new RectangleF(r.X + Theme.SF(32), r.Y, r.Width - Theme.SF(36), r.Height), StringAlignment.Near);
            }
        }
    }
}
