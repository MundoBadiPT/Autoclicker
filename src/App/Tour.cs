using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>One stop of a guided tour: what to light up, what to say, and an optional hands-on task.</summary>
    class TourStep
    {
        public string Title = "", Body = "";
        /// <summary>Short lines shown as a list under the text.</summary>
        public string[] Points;
        /// <summary>A hands-on task, like "Click Add step, then pick Wait". Null: nothing to do.</summary>
        public string Try;
        /// <summary>Shown in place of the task once it's done.</summary>
        public string DoneText = "Nice, that's it.";
        /// <summary>The task is done (asked several times a second). Null with a Try: the task is optional.</summary>
        public Func<bool> Done;
        /// <summary>Go on by itself a moment after the task is done.</summary>
        public bool AutoNext;
        /// <summary>What to light up, in the main window's client coordinates. Empty: nothing.</summary>
        public Func<Rectangle> Area;
        /// <summary>Sets the window up for this stop (switch tab, scroll, open a card). Runs before the card is drawn.</summary>
        public Action Enter;
        /// <summary>Tidies up when leaving this stop, either way.</summary>
        public Action Leave;
        /// <summary>Runs when Next leaves this stop (not Back).</summary>
        public Action Forward;
        /// <summary>Leave this stop out right now (it can come back later, like the bar for picked steps).</summary>
        public Func<bool> Skip;
        /// <summary>Leave this stop out for this whole tour (not counted in "3 of 14").</summary>
        public bool SkipAlways;
        /// <summary>The last stop: big buttons in place of Back and Next. Picking one ends the tour.</summary>
        public string[] Choices;
        public Action<int> Chosen;
    }

    /// <summary>
    /// Runs a guided tour over the main window: a dark shade with a lit hole around the part being explained
    /// (clicks go through the hole to the real control) and a coach card next to it with the words and Back / Next.
    /// </summary>
    class Tour
    {
        public static Tour Current;

        readonly Form main;
        public readonly string Name;
        readonly List<TourStep> steps;
        TourShade shade;
        TourCoach coach;
        readonly Timer timer = new Timer { Interval = 33 };
        TourStep cur;
        int at = -1, doneTick;
        bool done, hidden, ended;
        Point coachGoal;
        /// <summary>The tour ended. True: it reached its last stop.</summary>
        public event Action<bool> Ended;

        public Tour(Form main, string name, List<TourStep> steps)
        {
            this.main = main;
            Name = name;
            this.steps = steps;
        }

        public TourStep Step { get { return cur; } }

        public void Start()
        {
            if (Current != null) Current.End(false);
            Current = this;
            shade = new TourShade();
            shade.Clicked += p =>
            {
                if (p.Y < Theme.S(42)) Native.DragWindow(main.Handle);   // the title bar still moves the window
                else coach.Nudge();
            };
            coach = new TourCoach(this);
            main.VisibleChanged += MainChanged;
            main.Resize += MainChanged;
            main.Move += MainMoved;
            main.FormClosed += MainClosed;
            shade.Show(main);
            coach.Show(shade);
            timer.Tick += (s, e) => Tick();
            timer.Start();
            Go(0, 1);
        }

        bool Skipped(int i)
        {
            var s = steps[i];
            if (s.SkipAlways) return true;
            if (s.Skip == null) return false;
            try { return s.Skip(); } catch { return true; }
        }

        public bool CanGoBack
        {
            get
            {
                for (int i = at - 1; i >= 0; i--) if (!Skipped(i)) return true;
                return false;
            }
        }

        public void Next()
        {
            if (cur != null && cur.Forward != null) Safe(cur.Forward);
            Go(at + 1, 1);
            Refocus();
        }

        public void Back() { Go(at - 1, -1); Refocus(); }

        /// <summary>After a click on the card, keys go back to the main window (a step may be waiting for a key).</summary>
        void Refocus()
        {
            if (ended || !main.Visible || main.WindowState == FormWindowState.Minimized) return;
            try { main.BeginInvoke(new Action(() => { if (!ended && Form.ActiveForm != main && main.Visible) main.Activate(); })); } catch { }
        }

        /// <summary>The X: jump to the last stop (it offers to tidy up what the tour made), or end if that's where we are.</summary>
        public void Leave()
        {
            int last = steps.Count - 1;
            if (at >= last || Skipped(last)) { End(false); return; }
            Go(last, 1);
            Refocus();
        }

        public void Choose(int k)
        {
            var s = cur;
            End(true);
            if (s != null && s.Chosen != null) Safe(() => s.Chosen(k));
        }

        void Go(int i, int dir)
        {
            if (ended) return;
            while (i >= 0 && i < steps.Count && Skipped(i)) i += dir;
            if (i < 0) return;                      // Back on the first stop: stay
            if (i >= steps.Count) { End(true); return; }
            if (cur != null && cur.Leave != null) Safe(cur.Leave);
            at = i;
            cur = steps[i];
            if (cur.Enter != null) Safe(cur.Enter);
            done = TaskDone();
            doneTick = 0;                           // already done when we got here: don't hurry on
            int count = 0, pos = 0;
            for (int k = 0; k < steps.Count; k++)
            {
                if (steps[k].SkipAlways) continue;   // stops that may still show count, so the total doesn't jump
                if (k == at) pos = count;
                count++;
            }
            coach.ShowStep(cur, pos, count, done);
            Place(true);
        }

        bool TaskDone()
        {
            if (cur == null || cur.Done == null || cur.Try == null) return false;
            try { return cur.Done(); } catch { return false; }
        }

        static void Safe(Action a)
        {
            try { a(); }
            catch (Exception ex) { Log.Info("tour: " + ex.Message); }
        }

        void Tick()
        {
            if (ended) return;
            bool show = main.Visible && main.WindowState != FormWindowState.Minimized;
            if (!show) { HideAll(); return; }
            if (hidden)
            {
                hidden = false;
                shade.Show();     // owners are kept from the first Show
                coach.Show();
                Place(true);
                return;
            }
            if (!done && TaskDone())
            {
                done = true;
                doneTick = Environment.TickCount | 1;
                coach.SetDone();
            }
            if (done && cur.AutoNext && doneTick != 0 && Environment.TickCount - doneTick > 1300)
            {
                doneTick = 0;
                Next();
                return;
            }
            Place(false);
        }

        void HideAll()
        {
            if (hidden) return;
            hidden = true;
            shade.Hide();
            coach.Hide();
        }

        void MainChanged(object s, EventArgs e)
        {
            // hide right away (not on the next tick): Capture takes a screenshot as soon as the window is gone
            if (!main.Visible || main.WindowState == FormWindowState.Minimized) HideAll();
        }

        void MainMoved(object s, EventArgs e) { if (!hidden && !ended) Place(true); }
        void MainClosed(object s, FormClosedEventArgs e) { End(false); }

        Rectangle CurArea()
        {
            if (cur == null || cur.Area == null) return Rectangle.Empty;
            try { return cur.Area(); } catch { return Rectangle.Empty; }
        }

        /// <summary>Moves the shade's hole to the stop's area and the coach card next to it.</summary>
        void Place(bool jump)
        {
            var client = main.ClientRectangle;
            var a = CurArea();
            if (!a.IsEmpty) a = Rectangle.Intersect(a, Rectangle.Inflate(client, -Theme.S(2), -Theme.S(2)));
            var cs = coach.Size;
            int x, y;
            if (a.IsEmpty || a.Left >= Theme.S(TourCoach.W + 20))
                x = Theme.S(12);                                       // most stops are on the right: the card sits in the left column
            else
                x = Math.Min(client.Width - cs.Width - Theme.S(12), a.Right + Theme.S(18));
            int cy = a.IsEmpty ? client.Height / 2 : a.Top + a.Height / 2;
            y = Math.Max(Theme.S(48), Math.Min(client.Height - cs.Height - Theme.S(12), cy - cs.Height / 2));
            var card = new Rectangle(x, y, cs.Width, cs.Height);

            var origin = main.PointToScreen(Point.Empty);
            shade.Place(origin, client.Size, a, card, jump);
            coachGoal = new Point(origin.X + x, origin.Y + y);
            var now = coach.Location;
            if (jump || Math.Abs(now.X - coachGoal.X) > Theme.S(400)) now = coachGoal;
            else
            {
                int dx = coachGoal.X - now.X, dy = coachGoal.Y - now.Y;
                now = new Point(now.X + (Math.Abs(dx) <= 1 ? dx : (int)(dx * 0.35)), now.Y + (Math.Abs(dy) <= 1 ? dy : (int)(dy * 0.35)));
            }
            if (coach.Location != now) coach.Location = now;
        }

        public void End(bool reached)
        {
            if (ended) return;
            ended = true;
            timer.Stop();
            timer.Dispose();
            if (cur != null && cur.Leave != null && !reached) Safe(cur.Leave);
            main.VisibleChanged -= MainChanged;
            main.Resize -= MainChanged;
            main.Move -= MainMoved;
            main.FormClosed -= MainClosed;
            try { coach.Close(); coach.Dispose(); } catch { }
            try { shade.Close(); shade.Dispose(); } catch { }
            if (Current == this) Current = null;
            var h = Ended;
            if (h != null) h(reached);
        }
    }

    /// <summary>The dark layer over the main window with a lit hole. Clicks in the hole reach the window below.</summary>
    class TourShade : Form
    {
        RectangleF from, to, hole, card;
        int moveStart, lastDraw;
        readonly int born = Environment.TickCount;
        Point origin;
        Size size;
        const int MoveMs = 300;
        public event Action<Point> Clicked;

        public TourShade()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x08000000;   // layered (per-pixel alpha), toolwindow, never takes focus
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE: MA_NOACTIVATE (keys stay in the main window)
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var h = Clicked;
            if (h != null && e.Button == MouseButtons.Left) h(e.Location);
        }

        /// <summary>Follows the window and moves the hole (gliding unless jump).</summary>
        public void Place(Point org, Size sz, Rectangle area, Rectangle coachCard, bool jump)
        {
            bool moved = org != origin || sz != size;
            origin = org;
            size = sz;
            card = coachCard;
            RectangleF goal = area.IsEmpty ? RectangleF.Empty : RectangleF.Inflate(area, Theme.SF(6), Theme.SF(6));
            if (goal != to)
            {
                from = hole.IsEmpty || goal.IsEmpty || jump && from.IsEmpty ? goal : hole;
                if (hole.IsEmpty) from = goal;
                to = goal;
                moveStart = Environment.TickCount;
            }
            float t = Math.Min(1f, (Environment.TickCount - moveStart) / (float)MoveMs);
            float e = 1 - (1 - t) * (1 - t) * (1 - t);   // ease out
            hole = to.IsEmpty ? RectangleF.Empty : new RectangleF(
                from.X + (to.X - from.X) * e, from.Y + (to.Y - from.Y) * e,
                from.Width + (to.Width - from.Width) * e, from.Height + (to.Height - from.Height) * e);
            bool gliding = t < 1f;
            // redraw while gliding, and a few times a second for the soft pulse around the hole
            if (moved || gliding || jump || Environment.TickCount - lastDraw > 60) Frame();
        }

        void Frame()
        {
            lastDraw = Environment.TickCount;
            if (size.Width <= 0 || size.Height <= 0) return;
            using (var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) Draw(g, size, hole, card, (Environment.TickCount - born) / 1000f);
                var want = new Rectangle(origin, size);
                if (Bounds != want) Bounds = want;
                try { Native.SetLayeredBitmap(Handle, bmp, origin.X, origin.Y); }
                catch { Bounds = new Rectangle(origin, size); }    // not on Windows (tests): no layered window
            }
        }

        /// <summary>Paints the shade: dark everywhere but the hole, a glowing edge that breathes, and a small tail toward the card.</summary>
        public static void Draw(Graphics g, Size sz, RectangleF hole, RectangleF card, float sec)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var full = new RectangleF(0, 0, sz.Width, sz.Height);
            using (var outer = Theme.Round(full, Theme.SF(8)))
            using (var dark = new Region(outer))
            {
                GraphicsPath hp = null;
                try
                {
                    if (!hole.IsEmpty) { hp = Theme.Round(hole, Theme.SF(10)); dark.Exclude(hp); }
                    using (var b = new SolidBrush(Color.FromArgb(Theme.Light ? 160 : 178, 5, 7, 18))) g.FillRegion(b, dark);
                    if (hp == null) return;

                    // the glow sits outside the hole only, so the lit control keeps its own look and its clicks
                    g.SetClip(dark, CombineMode.Replace);
                    float breathe = 0.5f + 0.5f * (float)Math.Sin(sec * Math.PI * 1.25);
                    for (int i = 3; i >= 1; i--)
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, (0.05f + 0.06f * breathe) * (4 - i)), Theme.SF(4 + i * 5)))
                            g.DrawPath(pen, hp);
                    using (var pen = new Pen(new LinearGradientBrush(hole, Theme.Accent1, Theme.Accent2, 30f), Theme.SF(4)))
                        g.DrawPath(pen, hp);
                    // a ring that leaves the hole every 1.8 s
                    float ph = (sec % 1.8f) / 1.1f;
                    if (ph < 1f)
                    {
                        var rr = RectangleF.Inflate(hole, Theme.SF(3 + ph * 16), Theme.SF(3 + ph * 16));
                        using (var rp = Theme.Round(rr, Theme.SF(10 + ph * 12)))
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.55f * (1 - ph)), Theme.SF(2)))
                            g.DrawPath(pen, rp);
                    }
                    g.ResetClip();

                    // the card's tail, pointing at the middle of the hole
                    if (!card.IsEmpty)
                    {
                        float cy = Math.Max(card.Top + Theme.SF(22), Math.Min(card.Bottom - Theme.SF(22), hole.Top + hole.Height / 2f));
                        float tw = Theme.SF(11), th = Theme.SF(11);
                        PointF[] tri = null;
                        if (card.Right + tw <= hole.Left - Theme.SF(2))
                            tri = new[] { new PointF(card.Right - 1, cy - th), new PointF(card.Right + tw, cy), new PointF(card.Right - 1, cy + th) };
                        else if (card.Left - tw >= hole.Right + Theme.SF(2))
                            tri = new[] { new PointF(card.Left + 1, cy - th), new PointF(card.Left - tw, cy), new PointF(card.Left + 1, cy + th) };
                        if (tri != null)
                        {
                            using (var b = new SolidBrush(Theme.Card)) g.FillPolygon(b, tri);
                            using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.8f), Theme.SF(1.5f)))
                                g.DrawLines(pen, tri);
                        }
                    }
                }
                finally { if (hp != null) hp.Dispose(); }
            }
        }
    }

    /// <summary>The tour's card: where you are, the words, the hands-on task, and Back / Next.</summary>
    class TourCoach : Form
    {
        public const int W = 244;
        const float Pad = 16;
        readonly Tour tour;
        readonly IconButton close;
        readonly PillButton back, next;
        readonly List<PillButton> choices = new List<PillButton>();
        TourStep step;
        int pos, count, nudgeTick;
        bool done;
        readonly Timer anim = new Timer { Interval = 33 };
        // laid-out text blocks
        float titleY, titleH, bodyY, bodyH, pointsY, tryY, tryH;
        readonly List<float> pointH = new List<float>();

        public TourCoach(Tour tour)
        {
            this.tour = tour;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Card;
            DoubleBuffered = true;
            Text = "Tour";
            ClientSize = new Size(Theme.S(W), Theme.S(200));

            close = new IconButton { Glyph = IconButton.Kind.Close, BackColor = Theme.Card };
            close.Pressed += (s, e) => tour.Leave();
            Controls.Add(close);
            back = new PillButton { Text = "Back", FontPx = 13f, BackColor = Theme.Card };
            back.Pressed += (s, e) => tour.Back();
            Controls.Add(back);
            next = new PillButton { Text = "Next", Icon = "right", Primary = true, FontPx = 13.5f, BackColor = Theme.Card };
            next.Pressed += (s, e) => tour.Next();
            Controls.Add(next);
            anim.Tick += (s, e) =>
            {
                Invalidate();
                if (Environment.TickCount - nudgeTick > 900) anim.Stop();
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000;   // toolwindow, never takes focus (a step waiting for a key keeps it)
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE: MA_NOACTIVATE
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) anim.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Clicked outside the light: flash the card so you know where to look.</summary>
        public void Nudge()
        {
            nudgeTick = Environment.TickCount;
            anim.Start();
        }

        public void SetDone()
        {
            done = true;
            Relayout();
        }

        public void ShowStep(TourStep s, int pos, int count, bool done)
        {
            step = s;
            this.pos = pos;
            this.count = count;
            this.done = done;
            Relayout();
        }

        float TextW { get { return Theme.SF(W - Pad * 2); } }
        float TryTextW { get { return TextW - Theme.SF(24); } }

        static float Measure(Graphics g, string text, Font f, float w)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var sz = g.MeasureString(text, f, new SizeF(w, 4000f));
            return (float)Math.Ceiling(sz.Height) + Theme.SF(1);
        }

        void Relayout()
        {
            if (step == null) return;
            SuspendLayout();
            float y;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                titleY = Theme.SF(54);
                titleH = Measure(g, step.Title, Theme.F(15.5f, true), TextW);
                bodyY = titleY + titleH + Theme.SF(6);
                bodyH = Measure(g, step.Body, Theme.F(12.5f), TextW);
                y = bodyY + bodyH;
                pointH.Clear();
                pointsY = y + Theme.SF(8);
                if (step.Points != null && step.Points.Length > 0)
                {
                    y = pointsY;
                    foreach (var p in step.Points)
                    {
                        string head, rest;
                        Split(p, out head, out rest);
                        float h = (head != null ? Measure(g, head, Theme.F(12f, true), TextW - Theme.SF(14)) : 0f)
                                + Measure(g, rest, Theme.F(12f), TextW - Theme.SF(14)) + Theme.SF(5);
                        pointH.Add(h);
                        y += h;
                    }
                }
                tryY = y + Theme.SF(12);
                tryH = 0;
                if (step.Try != null)
                {
                    string t = done ? step.DoneText : step.Try;
                    tryH = Theme.SF(10 + 18 + 10) + Measure(g, t, Theme.F(12.5f, true), TryTextW);
                    y = tryY + tryH;
                }
            }

            foreach (var c in choices) { Controls.Remove(c); c.Dispose(); }
            choices.Clear();
            int bx = Theme.S(Pad), bw = Theme.S(W - Pad * 2), bh = Theme.S(42);
            int top = (int)Math.Ceiling(y) + Theme.S(16);
            if (step.Choices != null)
            {
                back.Visible = next.Visible = false;
                for (int i = 0; i < step.Choices.Length; i++)
                {
                    int k = i;
                    var b = new PillButton { Text = step.Choices[i], Primary = i == 0, FontPx = 13f, BackColor = Theme.Card };
                    b.Bounds = new Rectangle(bx, top + i * (bh + Theme.S(8)), bw, bh);
                    b.Pressed += (s, e) => tour.Choose(k);
                    Controls.Add(b);
                    choices.Add(b);
                }
                top += step.Choices.Length * (bh + Theme.S(8)) - Theme.S(8);
            }
            else
            {
                back.Visible = tour.CanGoBack;
                next.Visible = true;
                bool last = pos >= count - 1;
                next.Text = last ? "Finish" : step.Try != null && step.Done != null && !done ? "Skip it" : "Next";
                next.Icon = last ? "check" : "right";
                next.Primary = !(step.Try != null && step.Done != null && !done);   // while a task waits, the task is the main thing
                if (back.Visible)
                {
                    back.Bounds = new Rectangle(bx, top, Theme.S(80), bh);
                    next.Bounds = new Rectangle(bx + Theme.S(88), top, bw - Theme.S(88), bh);
                }
                else next.Bounds = new Rectangle(bx, top, bw, bh);
                next.Invalidate();
                top += bh;
            }
            close.Bounds = new Rectangle(Theme.S(W - 44), Theme.S(4), Theme.S(40), Theme.S(36));
            ClientSize = new Size(Theme.S(W), top + Theme.S(Pad));
            ResumeLayout();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            if (step == null) return;
            float x = Theme.SF(Pad), w = TextW;

            // where you are: tour name, "3 of 12" and a bar
            Theme.DrawText(g, tour.Name.ToUpperInvariant(), Theme.F(10.5f, true), Theme.Accent2,
                new RectangleF(x, Theme.SF(12), w - Theme.SF(80), Theme.SF(20)), StringAlignment.Near);
            Theme.DrawText(g, (pos + 1) + " of " + count, Theme.F(11f), Theme.Faint,
                new RectangleF(x, Theme.SF(12), w - Theme.SF(32), Theme.SF(20)), StringAlignment.Far);
            var track = new RectangleF(x, Theme.SF(38), w, Theme.SF(4));
            using (var b = new SolidBrush(Theme.Track)) g.FillRectangle(b, track);
            if (count > 0)
            {
                var fill = new RectangleF(track.X, track.Y, Math.Max(Theme.SF(4), track.Width * (pos + 1) / count), track.Height);
                using (var b = Theme.Grad(fill, false)) g.FillRectangle(b, fill);
            }

            Theme.DrawText(g, step.Title, Theme.F(15.5f, true), Theme.Text, new RectangleF(x, titleY, w, titleH), StringAlignment.Near, StringAlignment.Near, true);
            if (!string.IsNullOrEmpty(step.Body))
                Theme.DrawText(g, step.Body, Theme.F(12.5f), Theme.Muted, new RectangleF(x, bodyY, w, bodyH), StringAlignment.Near, StringAlignment.Near, true);
            if (step.Points != null)
            {
                float py = pointsY;
                for (int i = 0; i < step.Points.Length && i < pointH.Count; i++)
                {
                    using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, x + Theme.SF(1), py + Theme.SF(7), Theme.SF(5), Theme.SF(5));
                    DrawRich(g, step.Points[i], new RectangleF(x + Theme.SF(14), py, w - Theme.SF(14), pointH[i]));
                    py += pointH[i];
                }
            }

            if (step.Try != null && tryH > 0)
            {
                var r = new RectangleF(x, tryY, w, tryH);
                bool optional = step.Done == null;
                Color c = done ? Theme.Good : Theme.Accent1;
                using (var b = new SolidBrush(Theme.Fade(c, Theme.Light ? 0.12f : 0.16f))) g.FillRectangle(b, r);
                using (var b = new SolidBrush(done ? Theme.Good : Theme.Accent2)) g.FillRectangle(b, r.X, r.Y, Theme.SF(3), r.Height);
                string label = done ? "DONE" : optional ? "TRY IT (OPTIONAL)" : "YOUR TURN";
                if (done) Glyphs.Draw(g, "check", r.X + Theme.SF(20), r.Y + Theme.SF(19), Theme.SF(12), Theme.Good);
                else Glyphs.Draw(g, "cursor", r.X + Theme.SF(20), r.Y + Theme.SF(19), Theme.SF(12), Theme.Accent2);
                Theme.DrawText(g, label, Theme.F(10.5f, true), done ? Theme.Good : Theme.Accent2,
                    new RectangleF(r.X + Theme.SF(32), r.Y + Theme.SF(10), r.Width - Theme.SF(40), Theme.SF(18)), StringAlignment.Near);
                Theme.DrawText(g, done ? step.DoneText : step.Try, Theme.F(12.5f, true), Theme.Text,
                    new RectangleF(r.X + Theme.SF(14), r.Y + Theme.SF(30), TryTextW, r.Height - Theme.SF(36)), StringAlignment.Near, StringAlignment.Near, true);
            }

            // border, brighter for a moment after a click outside the light
            float nudge = Math.Max(0, 1 - (Environment.TickCount - nudgeTick) / 900f);
            bool on = nudge > 0 && ((Environment.TickCount - nudgeTick) / 150) % 2 == 0;
            using (var pen = new Pen(on ? Theme.Accent2 : Theme.Fade(Theme.Accent2, 0.55f), Theme.SF(on ? 3f : 1.5f)))
                g.DrawRectangle(pen, pen.Width / 2f, pen.Width / 2f, Width - pen.Width, Height - pen.Width);
        }

        /// <summary>"Name: what it does" points: the name on its own bold line, the rest under it.</summary>
        static void Split(string s, out string head, out string rest)
        {
            int k = s.IndexOf(": ", StringComparison.Ordinal);
            if (k <= 0 || k > 40) { head = null; rest = s; return; }
            head = s.Substring(0, k);
            rest = s.Substring(k + 2);
            if (rest.Length > 0) rest = char.ToUpperInvariant(rest[0]) + rest.Substring(1);
        }

        void DrawRich(Graphics g, string s, RectangleF r)
        {
            string head, rest;
            Split(s, out head, out rest);
            float y = r.Y;
            if (head != null)
            {
                float hh = Measure(g, head, Theme.F(12f, true), r.Width);
                Theme.DrawText(g, head, Theme.F(12f, true), Theme.Text, new RectangleF(r.X, y, r.Width, hh), StringAlignment.Near, StringAlignment.Near, true);
                y += hh;
            }
            Theme.DrawText(g, rest, Theme.F(12f), Theme.Muted, new RectangleF(r.X, y, r.Width, r.Bottom - y), StringAlignment.Near, StringAlignment.Near, true);
        }
    }
}
