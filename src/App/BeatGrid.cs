using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The beat grid: a line for every point, a box for every step. Click a box to put a hit on it (or take it away),
    /// drag to the right to hold it longer, drag with the right button to wipe, Shift and drag to paint every box.
    /// While it plays, a line moves over it and the hits light up. Small: the same picture without names, just to look at.
    /// </summary>
    class BeatGrid : SkControl
    {
        List<ClickPoint> pts = new List<ClickPoint>();
        List<int> lanes = new List<int>();
        int[] nums = new int[0];
        SeqMore more = new SeqMore();
        int pattern;
        int scroll;                               // the first line you see
        int hovLane = -1, hovStep = -1;           // the box under the mouse (-2 = the name, -3 = its switch)
        int curLane, curStep;                     // the box the keyboard is on
        int drag, dragLane, dragStep;             // 1 a hit being made longer, 2 painting, 3 wiping, 4 the scroll bar
        string dragWas;                           // the line before the drag
        bool dragHad, dragMoved;                  // there was a hit already
        readonly Timer live = new Timer { Interval = 25 };
        readonly Dictionary<int, int> flash = new Dictionary<int, int>();   // row: when it last played
        BeatNow shown;
        readonly ToolTip tip = new ToolTip();

        /// <summary>A line changed: its row and what's on it now.</summary>
        public event Action<int, string> LaneChanged;
        /// <summary>A name was clicked.</summary>
        public event Action<int> RowClicked;
        /// <summary>A point was switched on or off here.</summary>
        public event Action<int> RowSwitched;
        /// <summary>A right-click on a name: the menu of that line.</summary>
        public event Action<int, Point> LaneMenu;
        /// <summary>The small one was clicked.</summary>
        public event Action OpenBig;

        /// <summary>Only to look at, without names.</summary>
        public bool Small;

        public BeatGrid()
        {
            AccessibleName = "Beat grid: a line for every point, a box for every step";
            live.Tick += (s, e) => Follow();
        }

        protected override void Dispose(bool disposing) { if (disposing) { live.Stop(); live.Dispose(); tip.Dispose(); } base.Dispose(disposing); }

        public bool Dragging { get { return drag > 0; } }
        public int LaneCount { get { return lanes.Count; } }
        /// <summary>The row of the line you worked on last (-1 = none).</summary>
        public int CurRow { get { return curLane < lanes.Count ? lanes[curLane] : -1; } }
        /// <summary>The pattern you see (0 = A).</summary>
        public int Pattern { get { return pattern; } set { value = Math.Max(0, Math.Min(Beats.Patterns - 1, value)); if (value == pattern) return; pattern = value; Invalidate(); } }

        public void Set(List<ClickPoint> points, SeqMore m)
        {
            pts = points; more = m;
            lanes = Beats.Lanes(points);
            nums = SeqModel.Numbers(points);
            hovLane = hovStep = -1;
            Clamp();
            Invalidate();
        }

        void Clamp()
        {
            scroll = Math.Max(0, Math.Min(scroll, lanes.Count - Seen));
            curLane = Math.Max(0, Math.Min(curLane, lanes.Count - 1));
            curStep = Math.Max(0, Math.Min(curStep, more.Steps - 1));
        }

        /// <summary>It plays (or not): the line starts moving.</summary>
        public void Play(bool on)
        {
            if (on == live.Enabled) return;
            if (on) live.Start(); else { live.Stop(); flash.Clear(); shown = null; }
            Invalidate();
        }

        void Follow()
        {
            var b = ClickEngine.Beat;
            if (b != null && b != shown) foreach (int r in b.Rows) flash[r] = b.At;
            bool was = shown != null;
            shown = b;
            if (b != null || was) Invalidate();
        }

        // ---- where things are ----

        public static readonly int LaneH = 28, HeadH = 20;
        float Names { get { return Small ? 0 : Theme.SF(196); } }
        float Bar { get { return !Small && lanes.Count > Seen ? Theme.SF(10) : 0; } }
        float RowH { get { return Small ? Math.Max(Theme.SF(6), Math.Min(Theme.SF(18), (Height - Theme.SF(8)) / Math.Max(1f, lanes.Count))) : Theme.SF(LaneH); } }
        float TopY { get { return Small ? Theme.SF(4) : Theme.SF(HeadH); } }
        /// <summary>How many lines fit.</summary>
        int Seen { get { return Math.Max(1, (int)((Height - TopY - Theme.SF(3)) / RowH)); } }
        float StepW { get { return (Width - Names - Bar - Theme.SF(Small ? 6 : 8)) / Math.Max(1, more.Steps); } }
        float X(double step) { return (float)(Names + Theme.SF(Small ? 3 : 2) + step * StepW); }
        RectangleF Box(int lane, int step, int len)
        {
            float gap = Theme.SF(Small ? 0.75f : more.Steps > 16 ? 1.5f : 2.5f);
            return new RectangleF(X(step) + gap, TopY + (lane - scroll) * RowH + gap, StepW * len - 2 * gap, RowH - 2 * gap);
        }

        int StepAt(int x) { double s = (x - Names - Theme.SF(2)) / StepW; return s < 0 ? -1 : (int)s; }
        int LaneAt(int y) { int k = (int)Math.Floor((y - TopY) / RowH) + scroll; return y < TopY || k < scroll || k >= Math.Min(lanes.Count, scroll + Seen) ? -1 : k; }

        void Find(Point p)
        {
            int l = LaneAt(p.Y), s = -1;
            if (l >= 0) s = p.X < Theme.SF(32) ? -3 : p.X < Names ? -2 : StepAt(p.X);
            if (s >= more.Steps) { l = -1; s = -1; }
            if (l == hovLane && s == hovStep) return;
            hovLane = l; hovStep = s;
            Invalidate();
        }

        // ---- the mouse ----

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Small) { base.OnMouseMove(e); return; }
            if (drag == 4) { ScrollTo((int)Math.Round((e.Y - TopY) / Math.Max(1f, Height - TopY) * lanes.Count - Seen / 2.0)); return; }
            if (drag > 0)
            {
                int s = Math.Max(0, Math.Min(more.Steps - 1, StepAt(e.X)));
                if (drag == 1)
                {
                    if (s == dragStep && !dragMoved) return;
                    dragMoved = true;
                    int start = dragHad ? Beats.StartOf(dragWas, pattern, dragStep) : dragStep;
                    Change(dragLane, Beats.Put(dragWas, pattern, more.Steps, start, Beats.CanHold(pts[lanes[dragLane]]) ? s - start + 1 : 1));
                    return;
                }
                int l = drag == 3 ? LaneAt(e.Y) : dragLane;
                if (l < 0) return;
                for (int k = Math.Min(s, dragStep); k <= Math.Max(s, dragStep); k++)
                    Change(l, drag == 2 ? (Beats.At(Text(l), pattern, k) == 'x' ? Text(l) : Beats.Put(Text(l), pattern, more.Steps, k, 1)) : Beats.Erase(Text(l), pattern, k));
                dragStep = s;
                return;
            }
            Find(e.Location);
            base.OnMouseMove(e);
            Cursor = hovLane >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { if (drag == 0) { hovLane = hovStep = -1; } base.OnMouseLeave(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Small || (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)) return;
            if (!Focused) Focus();
            if (Bar > 0 && e.X >= Width - Bar && e.Button == MouseButtons.Left) { drag = 4; Capture = true; OnMouseMove(e); return; }
            Find(e.Location);
            if (hovLane < 0 || hovStep < 0) return;
            curLane = hovLane; curStep = hovStep;
            dragLane = hovLane; dragStep = hovStep; dragWas = Text(hovLane); dragMoved = false;
            dragHad = Beats.StartOf(dragWas, pattern, hovStep) >= 0 && Beats.StartOf(dragWas, pattern, hovStep) < more.Steps;
            drag = e.Button == MouseButtons.Right ? 3 : (ModifierKeys & Keys.Shift) != 0 ? 2 : 1;
            Capture = true;
            if (drag == 3) Change(hovLane, Beats.Erase(dragWas, pattern, hovStep));
            else if (!dragHad) Change(hovLane, Beats.Put(dragWas, pattern, more.Steps, hovStep, 1));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int d = drag, l = hovLane, s = hovStep;
            drag = 0;
            base.OnMouseUp(e);
            if (Small) { var o = OpenBig; if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location) && o != null) o(); return; }
            Capture = false;
            if (d == 1 && dragHad && !dragMoved) Change(dragLane, Beats.Erase(dragWas, pattern, dragStep));   // a click on a hit takes it away
            if (d > 0 || l < 0 || !ClientRectangle.Contains(e.Location)) return;
            int row = lanes[l];
            if (s == -3 && e.Button == MouseButtons.Left) { var h = RowSwitched; if (h != null) h(row); }
            else if (s < 0 && e.Button == MouseButtons.Right) { var h = LaneMenu; if (h != null) h(row, e.Location); }
            else if (s == -2 && e.Button == MouseButtons.Left) { var h = RowClicked; if (h != null) h(row); }
        }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (!Small) ScrollTo(scroll - Math.Sign(e.Delta) * 2); }

        void ScrollTo(int k)
        {
            int was = scroll;
            scroll = Math.Max(0, Math.Min(k, lanes.Count - Seen));
            if (scroll != was) Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); }

        string Text(int lane) { return pts[lanes[lane]].Beat ?? ""; }

        void Change(int lane, string beat)
        {
            if (lane < 0 || lane >= lanes.Count || beat == Text(lane)) return;
            pts[lanes[lane]].Beat = beat;
            var h = LaneChanged; if (h != null) h(lanes[lane], beat);
            Invalidate();
        }

        // ---- the keyboard ----

        protected override bool KeyFocusable { get { return !Small; } }
        protected override bool IsInputKey(Keys k)
        {
            var c = k & Keys.KeyCode;
            return !Small && (c == Keys.Left || c == Keys.Right || c == Keys.Up || c == Keys.Down) || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Small || lanes.Count == 0) { base.OnKeyDown(e); return; }
            e.Handled = true;
            string t = Text(curLane);
            int len = Beats.Length(t, pattern, more.Steps, curStep);
            switch (e.KeyCode)
            {
                case Keys.Left: if (e.Shift && len > 1) Change(curLane, Beats.Put(t, pattern, more.Steps, curStep, len - 1)); else curStep = (curStep + more.Steps - 1) % more.Steps; break;
                case Keys.Right:
                    if (e.Shift && len > 0 && Beats.CanHold(pts[lanes[curLane]])) Change(curLane, Beats.Put(t, pattern, more.Steps, curStep, len + 1));
                    else if (!e.Shift) curStep = (curStep + 1) % more.Steps;
                    break;
                case Keys.Up: curLane = Math.Max(0, curLane - 1); break;
                case Keys.Down: curLane = Math.Min(lanes.Count - 1, curLane + 1); break;
                case Keys.Space: case Keys.Enter:
                    Change(curLane, Beats.StartOf(t, pattern, curStep) >= 0 ? Beats.Erase(t, pattern, curStep) : Beats.Put(t, pattern, more.Steps, curStep, 1));
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Back: Change(curLane, Beats.Erase(t, pattern, curStep)); break;
                default: e.Handled = false; base.OnKeyDown(e); return;
            }
            if (curLane < scroll) ScrollTo(curLane); else if (curLane >= scroll + Seen) ScrollTo(curLane - Seen + 1);
            Invalidate();
        }

        // ---- drawing ----

        /// <summary>A line's color: its group's, or one by its number.</summary>
        Color ColorOf(int row)
        {
            int n = row < nums.Length ? nums[row] : 1;
            return Theme.Kinds[Math.Max(0, n - 1) % Theme.Kinds.Length];
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.85f))) g.FillRectangle(b, r);
            if (lanes.Count == 0)
            {
                Outline(g, r);
                if (!Small) Theme.DrawText(g, "Every point gets a line here. Add points first.", Theme.F(12f), Theme.Faint, r);
                return;
            }
            var now = shown;
            bool here = now != null && now.Pattern == pattern;
            int seen = Math.Min(lanes.Count - scroll, Seen);
            float bottom = TopY + seen * RowH;
            // every other beat (4 steps) on a lighter ground, and the numbers of the beats on top
            for (int s = 0; s < more.Steps; s += 4)
            {
                if (s / 4 % 2 == 0) using (var b = new SolidBrush(Theme.Fade(Theme.Text, 0.045f))) g.FillRectangle(b, X(s), TopY, StepW * 4, bottom - TopY);
                if (!Small) Theme.DrawText(g, (s / 4 + 1).ToString(), Theme.F(10f, true), here && now.Step / 4 == s / 4 ? Theme.Accent2 : Theme.Faint, new RectangleF(X(s) + Theme.SF(4), 0, Theme.SF(30), TopY), StringAlignment.Near);
            }
            if (here) using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.13f))) g.FillRectangle(b, X(now.Step), Small ? 0 : Theme.SF(2), StepW, bottom - (Small ? 0 : Theme.SF(2)));
            for (int l = scroll; l < scroll + seen; l++)
            {
                int row = lanes[l], hit;
                var p = pts[row];
                bool on = SeqModel.Plays(pts, row);
                var c = ColorOf(row);
                float glow = flash.TryGetValue(row, out hit) ? Math.Max(0, 1 - (Environment.TickCount - hit) / 260f) : 0;
                if (!Small) DrawName(g, l, p, row, on, c, glow);
                string beat = p.Beat ?? "";
                for (int s = 0; s < more.Steps; )
                {
                    int len = Beats.Length(beat, pattern, more.Steps, s);
                    var box = Box(l, s, Math.Max(1, len));
                    bool hot = l == hovLane && hovStep >= s && hovStep < s + Math.Max(1, len) && !Locked;
                    if (len == 0)
                    {
                        if (!Small) using (var b = new SolidBrush(Theme.Fade(hot ? c : Theme.Text, hot ? 0.32f : 0.07f))) g.FillRectangle(b, box);
                        s++;
                        continue;
                    }
                    bool playing = here && glow > 0 && now.Step >= s && now.Step < s + len;
                    using (var b = new SolidBrush(Theme.Fade(on ? c : Theme.Faint, playing ? 1f : on ? (hot ? 0.95f : 0.78f) : 0.35f))) g.FillRectangle(b, box);
                    if (len > 1 && !Small)
                    {
                        // a held one: a line runs through it to its end
                        using (var pen = new Pen(Theme.Fade(Theme.Bg, 0.55f), Theme.SF(2))) g.DrawLine(pen, box.X + Theme.SF(7), box.Y + box.Height / 2, box.Right - Theme.SF(7), box.Y + box.Height / 2);
                    }
                    if (playing) using (var pen = new Pen(Theme.Text, Theme.SF(1.5f))) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    s += len;
                }
                if (Focused && ShowFocusCues && l == curLane)
                {
                    var box = Box(l, curStep, 1);
                    using (var pen = new Pen(Theme.Text, Theme.SF(2)) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                }
            }
            if (here)
            {
                // the line that moves with the time
                double f = Math.Max(0, Math.Min(1, (Environment.TickCount - now.At) / Math.Max(1, now.StepMs)));
                float x = X(now.Step + f);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(Small ? 1.5f : 2))) g.DrawLine(pen, x, Small ? 1 : Theme.SF(3), x, bottom);
            }
            if (Bar > 0)
            {
                float h = Height - TopY - Theme.SF(3), y = TopY + h * scroll / lanes.Count;
                using (var b = new SolidBrush(Theme.Fade(Theme.Muted, drag == 4 ? 0.7f : 0.4f))) g.FillRectangle(b, Width - Theme.SF(7), y, Theme.SF(5), h * Seen / lanes.Count);
            }
            Outline(g, r);
        }

        void Outline(Graphics g, RectangleF r) { using (var pen = new Pen(Small && hover ? Theme.Accent2 : Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height); }

        void DrawName(Graphics g, int l, ClickPoint p, int row, bool on, Color c, float glow)
        {
            float y = TopY + (l - scroll) * RowH;
            bool hot = l == hovLane && hovStep < -1;
            if (hot || glow > 0) using (var b = new SolidBrush(Theme.Fade(glow > 0 ? c : Theme.Text, glow > 0 ? 0.3f * glow : 0.07f))) g.FillRectangle(b, Theme.SF(1), y + 1, Names - Theme.SF(3), RowH - 2);
            // its switch: a filled dot plays, a ring doesn't
            float d = Theme.SF(10);
            var dot = new RectangleF(Theme.SF(11), y + (RowH - d) / 2, d, d);
            if (on) using (var b = new SolidBrush(c)) g.FillEllipse(b, dot);
            else using (var pen = new Pen(Theme.Faint, Theme.SF(1.5f))) g.DrawEllipse(pen, dot);
            if (hot && hovStep == -3) using (var pen = new Pen(Theme.Text, Theme.SF(1.5f))) { var o = dot; o.Inflate(Theme.SF(3), Theme.SF(3)); g.DrawEllipse(pen, o); }
            Theme.DrawText(g, nums[row].ToString(), Theme.F(11.5f, true), on ? Theme.Text : Theme.Faint, new RectangleF(Theme.SF(28), y, Theme.SF(26), RowH));
            string t = string.IsNullOrEmpty(p.Name) ? SeqModel.ActionText(p) : p.Name;
            Theme.DrawText(g, t, Theme.F(12f), on ? Theme.Text : Theme.Faint, new RectangleF(Theme.SF(58), y, Names - Theme.SF(64), RowH), StringAlignment.Near);
        }
    }

    /// <summary>The song: which pattern plays after which. Click one to see it, + adds the one you see, a right-click takes one away.</summary>
    class SongStrip : SkControl
    {
        string song = "A";
        int hov = -1, playing = -1, pattern;

        public event Action<string> SongChanged;
        public event Action<int> PatternPicked;

        public SongStrip() { AccessibleName = "The song: which pattern plays after which"; }

        public void Set(string s, int shownPattern) { if (song == s && pattern == shownPattern) return; song = s; pattern = shownPattern; Invalidate(); }
        public void Play(int bar) { if (bar == playing) return; playing = bar; Invalidate(); }

        float W { get { return Math.Min(Theme.SF(30), (Width - Theme.SF(50)) / (float)Math.Max(1, song.Length + (song.Length < SeqMore.MaxSong ? 1 : 0))); } }
        float Left0 { get { return Theme.SF(46); } }
        int At(int x) { int k = (int)Math.Floor((x - Left0) / W); return k < 0 || k > song.Length || (k == song.Length && song.Length >= SeqMore.MaxSong) ? -1 : k; }

        protected override bool Hit(Point p) { return At(p.X) >= 0; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int k = At(e.X); if (k != hov) { hov = k; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int k = At(e.X);
            if (e.Button == MouseButtons.Right && !Locked && k >= 0 && k < song.Length && song.Length > 1) Change(song.Remove(k, 1));
        }

        protected override void OnPress(Point p)
        {
            int k = At(p.X);
            if (k == song.Length) Change(song + (char)('A' + pattern));
            else if (k >= 0) { var h = PatternPicked; if (h != null) h(song[k] - 'A'); }
        }

        protected override void OnKeyActivate() { if (song.Length < SeqMore.MaxSong) Change(song + (char)('A' + pattern)); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Back && song.Length > 1 && !Locked) { Change(song.Substring(0, song.Length - 1)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        void Change(string s) { song = s; var h = SongChanged; if (h != null) h(s); Invalidate(); }

        protected override void Draw(Graphics g)
        {
            Theme.DrawText(g, "Song", Theme.F(12f), Theme.Muted, new RectangleF(0, 0, Left0, Height), StringAlignment.Near);
            for (int k = 0; k <= song.Length; k++)
            {
                bool plus = k == song.Length;
                if (plus && song.Length >= SeqMore.MaxSong) break;
                var r = new RectangleF(Left0 + k * W + 1, Theme.SF(3), W - Theme.SF(3), Height - Theme.SF(6));
                bool lit = k == playing, mine = !plus && song[k] - 'A' == pattern;
                using (var b = new SolidBrush(lit ? Theme.Accent1 : Theme.Fade(Theme.Text, plus ? 0f : mine ? 0.16f : 0.07f))) g.FillRectangle(b, r);
                using (var pen = new Pen(k == hov && !Locked ? Theme.Accent2 : plus ? Theme.CardBorder : Theme.Fade(Theme.Text, mine ? 0.4f : 0.12f), 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                Theme.DrawText(g, plus ? "+" : song[k].ToString(), Theme.F(12.5f, true), lit ? Theme.OnAccent : mine || plus ? Theme.Text : Theme.Muted, r);
            }
        }
    }

    /// <summary>The beat grid with everything that goes with it, for the big editor.</summary>
    class BeatPanel : Panel
    {
        public readonly BeatGrid Grid;
        public readonly Segmented Patterns, Steps;
        public readonly SongStrip Song;
        public readonly Stepper StepMs;
        public readonly PillButton BtnTap, BtnFill, BtnPlayIn;
        readonly TextLabel lblStep, lblMs;
        readonly List<int> taps = new List<int>();
        bool setting;

        /// <summary>The step's length, the steps, the song: it changed here.</summary>
        public event Action<Action<SeqMore>> MoreChanged;

        readonly ToolTip tips = new ToolTip();
        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }

        public BeatPanel()
        {
            BackColor = Theme.Bg;
            Patterns = Add(new Segmented("A", "B", "C", "D") { FontPx = 12.5f });
            Song = Add(new SongStrip());
            lblStep = Add(new TextLabel { Text = "Step", TextFont = Theme.F(12f), Color = Theme.Muted });
            StepMs = Add(new Stepper { Decimals = 0 });
            StepMs.SetRange(Beats.MinStep, Beats.MaxStep);
            StepMs.StepFn = v => v < 100 ? 5 : v < 500 ? 10 : v < 2000 ? 50 : 250;
            lblMs = Add(new TextLabel { Text = "ms", TextFont = Theme.F(12f), Color = Theme.Muted });
            BtnTap = Add(new PillButton { Text = "Tap", FontPx = 12f });
            Steps = Add(new Segmented("8", "16", "32") { FontPx = 12f });
            BtnFill = Add(new PillButton { Text = "Fill", Icon = "star", FontPx = 12f });
            BtnPlayIn = Add(new PillButton { Text = "Play it in", Icon = "keyboard", FontPx = 12f });
            Grid = Add(new BeatGrid());
            Patterns.Tooltips = new[] { "Pattern A", "Pattern B: another part of the song", "Pattern C", "Pattern D" };
            Steps.Tooltips = new[] { "8 steps in a pattern", "16 steps in a pattern", "32 steps in a pattern" };
            tips.SetToolTip(Song, "Which pattern plays after which. + adds the pattern you see, a right-click takes one away.");
            tips.SetToolTip(StepMs, "How long one step takes, in ms");
            tips.SetToolTip(BtnTap, "Tap this in your game's rhythm (4 times or more): one tap is one beat of 4 steps");
            tips.SetToolTip(BtnFill, "Fill, move, copy or clear a line or the whole pattern, or lay it out from your waits");
            tips.SetToolTip(BtnPlayIn, "Play it with your keys 1 to 9 (0 is point 10) while the grid runs. Every press goes to the step closest to it. Nothing is clicked.");
            Patterns.Changed += (s, e) => { if (setting) return; Grid.Pattern = Patterns.SelectedIndex; Song.Set(SongNow, Grid.Pattern); };
            Song.PatternPicked += k => { Patterns.SelectedIndex = k; };
            Song.SongChanged += t => Tell(m => m.Song = t);
            StepMs.ValueChanged += (s, e) => { if (!setting) Tell(m => m.StepMs = Beats.FitStep(StepMs.Value)); };
            Steps.Changed += (s, e) => { if (!setting) Tell(m => m.Steps = SeqMore.StepCounts[Steps.SelectedIndex]); };
            BtnTap.MouseDown += (s, e) => Tap();
        }

        string SongNow = "A";

        T Add<T>(T c) where T : Control { c.BackColor = Theme.Bg; Controls.Add(c); return c; }

        void Tell(Action<SeqMore> change) { var h = MoreChanged; if (h != null) h(change); }

        void Tap()
        {
            int now = Environment.TickCount;
            if (taps.Count > 0 && now - taps[taps.Count - 1] > 3000) taps.Clear();   // a new rhythm
            taps.Add(now);
            if (taps.Count > 16) taps.RemoveAt(0);
            double ms = Beats.StepOfTaps(taps);
            BtnTap.Text = ms > 0 ? Math.Round(Beats.Bpm(ms)) + " bpm" : "Tap " + taps.Count;
            if (ms > 0) Tell(m => m.StepMs = Math.Round(ms, 1));
        }

        public void Set(List<ClickPoint> pts, SeqMore m)
        {
            setting = true;
            try
            {
                SongNow = m.Song;
                Grid.Set(pts, m);
                Song.Set(m.Song, Grid.Pattern);
                StepMs.Decimals = Math.Abs(m.StepMs - Math.Round(m.StepMs)) > 0.001 ? 1 : 0;
                if (Math.Abs(StepMs.Value - m.StepMs) > 0.04) StepMs.Value = m.StepMs;
                Steps.SelectedIndex = Math.Max(0, Array.IndexOf(SeqMore.StepCounts, m.Steps));
                Patterns.SelectedIndex = Grid.Pattern;
                tips.SetToolTip(StepMs, "How long one step takes, in ms (" + Math.Round(Beats.Bpm(m.StepMs)) + " beats a minute)");
            }
            finally { setting = false; }
        }

        /// <summary>Follows the run: shows the pattern that plays.</summary>
        public void Live(BeatNow b)
        {
            Song.Play(b == null ? -1 : b.Bar);
            if (b != null && b.Pattern != Grid.Pattern && !Grid.Dragging && FollowSong) Patterns.SelectedIndex = b.Pattern;
        }
        public bool FollowSong = true;

        /// <summary>The height it needs to show every line, up to a limit.</summary>
        public int WantH(int max) { return Math.Min(max, Theme.S(BarH + 8 + BeatGrid.HeadH + 4) + Math.Max(3, Grid.LaneCount) * Theme.S(BeatGrid.LaneH)); }
        const int BarH = 32;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Grid == null) return;
            int h = Theme.S(BarH), x = Width, gap = Theme.S(8);
            Func<int, Control, int> right = (w, c) => { x -= Theme.S(w); c.SetBounds(x, 0, Theme.S(w), h); x -= gap; return x; };
            right(106, BtnPlayIn);
            right(70, BtnFill);
            right(114, Steps);
            right(78, BtnTap);
            right(20, lblMs);
            x += gap / 2;
            right(112, StepMs);
            x += gap / 2;
            right(34, lblStep);
            Patterns.SetBounds(0, 0, Theme.S(136), h);
            Song.SetBounds(Theme.S(148), 0, Math.Max(10, x - Theme.S(152)), h);
            Grid.SetBounds(0, h + gap, Width, Math.Max(10, Height - h - gap));
        }
    }
}
