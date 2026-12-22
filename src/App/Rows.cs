using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    static class RowColors
    {
        public static Color Raised { get { return Theme.Raised; } }
        public static Color RaisedHover { get { return Theme.RaisedHover; } }
    }

    /// <summary>
    /// One row of the sequence: a point (number or its picture, name and position, what it does, how many times,
    /// the wait after it, on/off and a menu) or a group (fold arrow, name, how many times it plays, the pause after it).
    /// Every part is a full-height column, so it's easy to hit. Points in a group are indented with the group's color.
    /// </summary>
    class PointRow : SkControl, IListRow, IRailRow
    {
        // ---- pick (Ctrl/Shift click) and drag by the number ----
        bool selectedRow;
        public bool Selected { get { return selectedRow; } set { selectedRow = value; } }
        public bool OnHandle(Point p) { return p.X < Theme.SF(38); }

        // ---- in a group ----
        public int Indent { get { return P.Grouped ? 1 : 0; } }
        public Color[] Rails { get { return P.Grouped ? new[] { Rail } : new Color[0]; } }
        public bool Hidden { get { return HiddenRow; } }
        /// <summary>The group's color (its rail and badge).</summary>
        public Color Rail = Theme.Accent1;
        /// <summary>Its group is folded away.</summary>
        public bool HiddenRow;
        /// <summary>A group row: how many points it has.</summary>
        public int Members;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var list = Parent as ScrollList;
            if (list == null || e.Button != MouseButtons.Left || Locked) return;
            if (OnHandle(e.Location)) list.BeginRowDrag(this, e.Location);
            else if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) list.ClickRow(this, ModifierKeys);
        }

        public readonly int Index;
        /// <summary>Its point number (1, 2, 3...; groups don't count), 0 for a group.</summary>
        public readonly int Number;
        public readonly ClickPoint P;
        bool active;
        readonly Stepper wait;
        readonly ToolTip tip = new ToolTip();
        int zone = -1;   // 0 handle, 1 name, 2 click, 3 times, 4 on/off, 5 menu
        static readonly string[] ZoneTips =
        {
            "Drag to move it. Ctrl or Shift click to pick several.",
            "Click: show it on screen. Double-click: its options (name, random wait, follow its picture, color, chance). Right-click: menu.",
            "What it does: a click (left, right, middle, single, double, hold), a key, a drag, a scroll, a text or another sequence",
            "How many times it clicks here each round",
            "On or off. An off point is skipped but kept.",
            "Options, test, play from here, move, copy, group, delete..."
        };
        static readonly string[] GroupTips =
        {
            "Drag to move the group with its points",
            "Click: fold or unfold it. Double-click: its options (name, how it plays, until a color, hold a key).",
            "Group menu: options, add a point to it, ungroup...",
            "How many times the group plays each round",
            "On or off. An off group skips all its points.",
            "Options, test, play from here, ungroup, delete..."
        };

        public event Action<PointRow, string> Act;

        protected override void Dispose(bool disposing) { if (disposing) { tip.RemoveAll(); tip.Dispose(); } base.Dispose(disposing); }
        protected override void OnKeyActivate() { Raise(P.IsGroup ? "fold" : "ping"); }
        protected override void OnMenuKey() { Raise("menu"); }

        public PointRow(int index, int number, ClickPoint p)
        {
            Index = index;
            Number = number;
            P = p;
            AccessibleName = (p.IsGroup ? "Group " + GroupName : "Point " + number + (string.IsNullOrEmpty(p.Name) ? "" : ", " + p.Name) + ", " + ClickText(p)) + (p.Off ? ", off" : "");
            AccessibleRole = AccessibleRole.ListItem;
            wait = new Stepper { ZoneScale = 0.78f, Decimals = 0, BackColor = RowColors.Raised };
            wait.SetRange(0, 3600000);
            wait.StepFn = v => v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 1000;
            wait.Value = p.ExtraMs;
            FitWait();
            wait.ValueChanged += (s, e) =>
            {
                int old = P.ExtraMs;
                P.ExtraMs = (int)wait.Value;
                FitWait();
                if (P.WaitMax > 0) P.WaitMax = Math.Max(P.ExtraMs, P.WaitMax + (P.ExtraMs - old));   // a random range moves along
                Raise("changed");
            };
            Controls.Add(wait);
            tip.SetToolTip(wait, p.IsGroup ? "Pause after the group, in ms" : "Wait after this point, in ms (on top of your speed)" + (p.WaitMax > p.ExtraMs ? ". It waits a random time up to " + p.WaitMax + " ms (Options)." : ""));
        }

        /// <summary>Long waits get smaller digits, so all of them fit.</summary>
        void FitWait()
        {
            bool big = P.ExtraMs >= 10000;
            wait.ZoneScale = big ? 0.6f : 0.78f;
            wait.FontPx = P.ExtraMs >= 1000000 ? 9f : big ? 11f : 12f;
            wait.Invalidate();
        }

        string GroupName { get { return string.IsNullOrEmpty(P.Name) ? "Group" : P.Name; } }

        /// <summary>"Left click", "Right double", "Key E", "Scroll down 3"...</summary>
        public static string ClickText(ClickPoint p) { return SeqModel.ActionText(p); }

        public bool Active
        {
            get { return active; }
            set { if (active != value) { active = value; Invalidate(); } }
        }

        SeqMore onBeat;
        /// <summary>Plays on the beat grid: its line shows here instead of the times and the wait (null = no grid).</summary>
        public SeqMore OnBeat { get { return onBeat; } set { onBeat = value; wait.Visible = value == null; } }

        void Raise(string what) { var h = Act; if (h != null) h(this, what); }

        protected override void OnLockedChanged() { wait.Locked = Locked || P.Off; }

        // columns, from the right edge: menu, on/off, wait, times, click; the name takes the rest
        float R(float fromRight) { return Width - Theme.SF(fromRight); }
        RectangleF Col(int z)
        {
            switch (z)
            {
                case 0: return new RectangleF(0, 0, Theme.SF(38), Height);
                case 1: return new RectangleF(Theme.SF(38), 0, R(296) - Theme.SF(38), Height);
                case 2: return new RectangleF(R(296), 0, Theme.SF(104), Height);
                case 3: return new RectangleF(R(192), 0, Theme.SF(onBeat != null ? 126 : 42), Height);
                case 4: return new RectangleF(R(64), 0, Theme.SF(36), Height);
                case 5: return new RectangleF(R(28), 0, Theme.SF(28), Height);
            }
            return RectangleF.Empty;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            wait.SetBounds((int)R(148), (Height - Theme.S(30)) / 2, Theme.S(82), Theme.S(30));
        }

        int ZoneAt(Point p) { for (int z = 0; z <= 5; z++) if (Col(z).Contains(p)) return z; return -1; }

        protected override bool Hit(Point p) { int z = ZoneAt(p); return z >= 1 && (!Locked || z == 1); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone)
            {
                zone = z; Invalidate();
                string t = z < 0 ? null : z == 3 && onBeat != null ? "Its line on the beat grid. Click to change it in the big editor." : (P.IsGroup ? GroupTips : ZoneTips)[z];
                if (z == 1 && !P.IsGroup) t = SeqModel.Explain(P) + "\n\n" + t;
                if (z == 1 && P.IsGroup) t = SeqModel.Explain(P) + "\n\n" + t;
                tip.SetToolTip(this, t);
            }
            base.OnMouseMove(e);
            if (!Locked && z == 0 && Parent is ScrollList && ((ScrollList)Parent).Reorderable) Cursor = Cursors.SizeNS;
        }

        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            // the name stays clickable (to show the spot) even while a run goes
            if (Locked && pressed == false && e.Button == MouseButtons.Left && ZoneAt(e.Location) == 1) { Raise(P.IsGroup ? "fold" : "ping"); return; }
            if (e.Button == MouseButtons.Right && !Locked) { Raise("menu"); return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (!Locked && e.Button == MouseButtons.Left && ZoneAt(e.Location) == 1) Raise("options");
        }

        protected override void OnPress(Point p)
        {
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) return;   // picking rows, not pressing
            switch (ZoneAt(p))
            {
                case 1: Raise(P.IsGroup ? "fold" : "ping"); break;
                case 2: Raise("style"); break;
                case 3: Raise(onBeat != null ? "beat" : "times"); break;
                case 4: P.Off = !P.Off; wait.Locked = Locked || P.Off; Invalidate(); Raise("toggle"); break;
                case 5: Raise("menu"); break;
            }
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(hover ? RowColors.RaisedHover : RowColors.Raised)) g.FillRectangle(b, r);
            if (P.IsGroup) using (var b = new SolidBrush(Theme.Fade(Rail, 0.10f))) g.FillRectangle(b, r);
            if (active) using (var pen = new Pen(Theme.Accent2, Theme.SF(1.5f))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (selectedRow)
            {
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.16f))) g.FillRectangle(b, r);
                using (var pen = new Pen(Theme.Accent1, Theme.SF(1.5f))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            }
            float fade = P.Off ? 0.45f : 1f;
            Func<Color, Color> F = c => Theme.Fade(c, fade * Alpha);

            // hovered column (the whole column is the target)
            if (zone >= 1 && zone != 1 && !Locked)
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.10f))) g.FillRectangle(b, Col(zone));

            float cy = Height / 2f;
            var nc = Col(1);
            nc.X += Theme.SF(6); nc.Width -= Theme.SF(8);

            if (P.IsGroup)
            {
                // fold arrow in a square of the group's color (the drag handle)
                float d = Theme.SF(26);
                var bd = new RectangleF(Theme.SF(7), cy - d / 2f, d, d);
                using (var b = new SolidBrush(Theme.Fade(Rail, (zone == 0 && !Locked ? 0.45f : 0.30f) * fade * Alpha))) g.FillRectangle(b, bd);
                Glyphs.Draw(g, P.Folded ? "right" : "down", bd.X + d / 2f, cy, Theme.SF(12), F(Theme.Text));
                Theme.DrawText(g, GroupName, Theme.F(12.5f, true), F(zone == 1 ? Theme.Accent2 : Theme.Text),
                    new RectangleF(nc.X, 0, nc.Width, cy + Theme.SF(1)), StringAlignment.Near, StringAlignment.Far);
                string sub = Members + (Members == 1 ? " point" : " points") + (P.Folded ? "  ·  folded" : "") + (P.Off ? "  ·  off" : "");
                string ex = SeqModel.Extras(P);
                Theme.DrawText(g, ex.Length > 0 ? sub + "  ·  " + ex : sub, Theme.F(10.5f), F(Theme.Faint),
                    new RectangleF(nc.X, cy + Theme.SF(1), nc.Width, cy - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);
            }
            else
            {
                // number (drag handle), or the point's picture with its number on it
                var pic = PointPics.Get(P.Pic);
                if (pic != null)
                {
                    float d = Math.Min(Theme.SF(32), Height - Theme.SF(10));
                    var pr = new RectangleF(Theme.SF(5) + (P.Grouped ? Theme.SF(1) : 0), cy - d / 2f, d, d);
                    var ip = g.InterpolationMode;
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    float k = PointPics.Size * 0.28f;   // the middle of the picture (the spot is its center)
                    g.DrawImage(pic, pr, new RectangleF(k, k, PointPics.Size - 2 * k, PointPics.Size - 2 * k), GraphicsUnit.Pixel);
                    g.InterpolationMode = ip;
                    if (P.Off) using (var b = new SolidBrush(Theme.Fade(RowColors.Raised, 0.55f))) g.FillRectangle(b, pr);
                    using (var pen = new Pen(active ? Theme.Accent2 : zone == 0 && !Locked ? Theme.Accent1 : Theme.Fade(Theme.Text, 0.25f), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);
                    // a cross at the exact spot
                    using (var pen = new Pen(Theme.Fade(Color.White, 0.8f), 1f))
                    {
                        float mx = pr.X + pr.Width / 2f, my = pr.Y + pr.Height / 2f, a = Theme.SF(3);
                        g.DrawLine(pen, mx - a, my, mx + a, my); g.DrawLine(pen, mx, my - a, mx, my + a);
                    }
                    string nt = Number.ToString();
                    var nf = Theme.F(8.5f, true);
                    float nw = Math.Max(Theme.SF(13), TextRenderer.MeasureText(nt, nf, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(4));
                    var nr = new RectangleF(pr.Right - nw + Theme.SF(2), pr.Bottom - Theme.SF(12), nw, Theme.SF(13));
                    if (active) using (var b = Theme.Grad(nr, false)) g.FillRectangle(b, nr);
                    else using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.9f))) g.FillRectangle(b, nr);
                    Theme.DrawText(g, nt, nf, active ? Theme.OnAccent : F(Theme.Text), nr);
                }
                else
                {
                    float d = Theme.SF(24);
                    var bd = new RectangleF(Theme.SF(8), cy - d / 2f, d, d);
                    if (active) using (var b = Theme.Grad(bd, false)) g.FillRectangle(b, bd);
                    else using (var b = new SolidBrush(zone == 0 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, bd);
                    Theme.DrawText(g, Number.ToString(), Theme.F(11f, true), active ? Theme.OnAccent : F(Theme.Text), bd);
                }

                // name, then where it is and its extras
                bool named = !string.IsNullOrEmpty(P.Name);
                Theme.DrawText(g, named ? P.Name : "Point " + Number, Theme.F(12.5f, true), F(zone == 1 ? Theme.Accent2 : named ? Theme.Text : Theme.Muted),
                    new RectangleF(nc.X, 0, nc.Width, cy + Theme.SF(1)), StringAlignment.Near, StringAlignment.Far);
                // its extras when it has some (they matter more than where it is; the tooltip has both), else where it is
                string ex = SeqModel.Extras(P);
                bool wide = nc.Width > Theme.SF(260);
                string where = P.Kind == 1 ? "a key" : P.Kind == 5 ? "a text" : P.Kind == 6 ? "a sequence" : P.Kind == 2 ? P.X + ", " + P.Y + " → " + P.X2 + ", " + P.Y2 : P.X + ", " + P.Y;
                string line = ex.Length == 0 ? where : wide ? where + "  ·  " + ex : ex;
                Theme.DrawText(g, line + (P.Off ? "  ·  off" : ""), Theme.F(10.5f), F(ex.Length > 0 ? Theme.Accent2 : Theme.Faint),
                    new RectangleF(nc.X, cy + Theme.SF(1), nc.Width, cy - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);
            }

            // what it does (opens a menu)
            var cc = Col(2); cc.Inflate(-Theme.SF(4), -Theme.SF(10));
            using (var b = new SolidBrush(zone == 2 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, cc);
            Theme.DrawText(g, P.IsGroup ? "Group" : ClickText(P), Theme.F(11.5f, true), F(Theme.Text), new RectangleF(cc.X + Theme.SF(8), cc.Y, cc.Width - Theme.SF(22), cc.Height), StringAlignment.Near);
            Glyphs.Draw(g, "down", cc.Right - Theme.SF(10), cy, Theme.SF(10), F(Theme.Muted));

            // times
            var tc = Col(3); tc.Inflate(-Theme.SF(3), -Theme.SF(10));
            using (var b = new SolidBrush(zone == 3 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, tc);
            if (onBeat == null) Theme.DrawText(g, "×" + P.Times, Theme.F(11.5f, true), F(P.Times > 1 ? Theme.Accent2 : Theme.Muted), tc);
            else
            {
                // its line on the grid, in the first pattern of the song that has something on it
                int pat = onBeat.Song.Select(c => c - 'A').FirstOrDefault(k => Beats.Any(P.Beat, k, onBeat.Steps));
                float sw0 = (tc.Width - Theme.SF(8)) / onBeat.Steps, gap = onBeat.Steps > 16 ? 0.5f : Theme.SF(1);
                for (int s = 0; s < onBeat.Steps; )
                {
                    int len = Beats.Length(P.Beat, pat, onBeat.Steps, s), n = Math.Max(1, len);
                    float h = tc.Height * (len > 0 ? 0.5f : 0.14f);
                    using (var b = new SolidBrush(F(len > 0 ? Theme.Accent2 : Theme.Fade(Theme.Muted, s % 4 == 0 ? 0.8f : 0.4f)))) g.FillRectangle(b, tc.X + Theme.SF(4) + s * sw0 + gap, cy - h / 2, sw0 * n - 2 * gap, h);
                    s += n;
                }
            }

            // on / off: a small switch with the original pill look (the whole column stays the hit area)
            var oc = Col(4);
            var sw = new RectangleF(oc.X + (oc.Width - Theme.SF(30)) / 2f, cy - Theme.SF(9), Theme.SF(30), Theme.SF(18));
            bool sq = Theme.Square; Theme.Square = false;
            try
            {
                using (var path = Theme.Round(sw, sw.Height / 2f))
                {
                    if (P.Off) using (var b = new SolidBrush(Theme.Fade(Theme.SwitchOff, Alpha))) g.FillPath(b, path);
                    else using (var b = Theme.Grad(sw, false, Alpha)) g.FillPath(b, path);
                }
                float k = Theme.SF(12);
                using (var b = new SolidBrush(Theme.Fade(Color.White, Alpha)))
                    g.FillEllipse(b, P.Off ? sw.X + Theme.SF(3) : sw.Right - Theme.SF(3) - k, cy - k / 2f, k, k);
            }
            finally { Theme.Square = sq; }

            // menu
            var mc = Col(5);
            Glyphs.Draw(g, "more", mc.X + mc.Width / 2f, cy, Theme.SF(14), Theme.Fade(zone == 5 && !Locked ? Theme.Text : Theme.Muted, Alpha));
        }
    }

    /// <summary>A saved session: name, summary, Load, auto-load link, export, delete (click twice to confirm).</summary>
    /// <summary>
    /// One saved session: a colored icon for its kind of run, its name (starred ones get a star) and key facts,
    /// and how much you use it. The whole row loads it; on hover, square buttons for details and the star.
    /// </summary>
    class SessionRow : SkControl
    {
        public readonly SessionInfo Info;
        /// <summary>"24 runs · 6h 40m" (from the run history).</summary>
        public string Stat = "";
        /// <summary>It's the session you're using now (outlined).</summary>
        public bool Current;
        int zone = -1;      // 0 load (the row), 1 details / menu, 2 star
        readonly ToolTip tip = new ToolTip();

        public event Action<SessionRow, string> Act;

        protected override void OnKeyActivate() { Raise("load"); }
        protected override void OnMenuKey() { Raise("menu"); }

        public SessionRow(SessionInfo info)
        {
            AccessibleRole = AccessibleRole.ListItem;
            Info = info;
            string t = (info.Notes ?? "") + (info.ScheduleAt.Length > 0 ? (info.Notes.Length > 0 ? "\n" : "") + "Starts by itself: " + ScheduleForm.Describe(info.ScheduleOn, info.ScheduleAt, info.ScheduleDays) : "");
            tip.SetToolTip(this, t.Length > 0 ? t + "\n\nClick to load. Right-click for more." : "Click to load. Right-click for more.");
            AccessibleName = info.Name + (info.Fav ? ", starred" : "");
            AccessibleDescription = info.Facts;
        }

        // rows are rebuilt often: release the tooltip window, or each rebuild would leak it
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tip.RemoveAll(); tip.Dispose(); }
            base.Dispose(disposing);
        }

        RectangleF IconR(int k)   // k: 0 details, 1 star (square, full height of the row minus a small margin)
        {
            float s = Height - Theme.SF(8);
            return new RectangleF(Width - Theme.SF(4) - (2 - k) * (s + Theme.SF(4)), Theme.SF(4), s, s);
        }

        int ZoneAt(Point p)
        {
            if (!ClientRectangle.Contains(p)) return -1;
            for (int k = 0; k < 2; k++) if (IconR(k).Contains(p)) return 1 + k;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone) { zone = z; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        void Raise(string w) { var h = Act; if (h != null) h(this, w); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && !Locked) Raise("menu");
        }

        protected override void OnPress(Point p)
        {
            int z = ZoneAt(p);
            if (z == 0) Raise("load");
            else if (z == 1) Raise("details");
            else if (z == 2) Raise("fav");
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool hot = zone >= 0 && !Locked;
            using (var path = Theme.Round(r, 0))
            {
                if (Backdrop.Active(this)) Theme.FillGlassHover(g, path, zone == 0 && !Locked, Alpha);
                else using (var b = new SolidBrush(zone == 0 && !Locked ? RowColors.RaisedHover : RowColors.Raised)) g.FillPath(b, path);
                Color edge = Current ? Theme.Fade(Theme.Accent2, 0.75f * Alpha) : hot ? Theme.Fade(Theme.Accent1, 0.6f * Alpha) : Theme.Fade(Theme.Text, 0.08f * Alpha);
                using (var pen = new Pen(edge, Current ? Theme.SF(1.5f) : 1f)) g.DrawPath(pen, path);
            }

            // kind icon: a tinted square in the kind's own color
            float ts = Height - Theme.SF(12);
            var tr = new RectangleF(Theme.SF(6), (Height - ts) / 2f, ts, ts);
            Color kc = SessionText.KindColor(Info.Mode);
            using (var b = new SolidBrush(Color.FromArgb((int)(55 * Alpha), kc))) g.FillRectangle(b, tr);
            Glyphs.Draw(g, SessionText.KindGlyph(Info.Mode), tr.X + tr.Width / 2f, tr.Y + tr.Height / 2f, ts * 0.55f, Theme.Fade(kc, Alpha));

            float x0 = tr.Right + Theme.SF(10);
            float right = hot ? IconR(0).X - Theme.SF(6) : Width - Theme.SF(10);
            float statW = 0;
            if (!hot && Stat.Length > 0)
            {
                statW = Math.Min(Theme.SF(120), g.MeasureString(Stat, Theme.F(10.5f)).Width + Theme.SF(4));
                Theme.DrawText(g, Stat, Theme.F(10.5f), Theme.Fade(Theme.Faint, Alpha), new RectangleF(right - statW, 0, statW, Height), StringAlignment.Far);
                right -= statW + Theme.SF(8);
            }
            var nf = Theme.F(12.5f, true);
            float nameW = Math.Min(right - x0, g.MeasureString(Info.Name, nf).Width + Theme.SF(2));
            Theme.DrawText(g, Info.Name, nf, Theme.Fade(Theme.Text, Alpha),
                new RectangleF(x0, Theme.SF(2), nameW, Height / 2f), StringAlignment.Near, StringAlignment.Far);
            if (Info.Fav && x0 + nameW + Theme.SF(16) < right)
                Glyphs.Draw(g, "starfill", x0 + nameW + Theme.SF(9), Height / 2f - Theme.SF(6), Theme.SF(11), Theme.Fade(Color.FromArgb(252, 211, 77), Alpha));

            bool linked = !string.IsNullOrEmpty(Info.AutoApp);
            bool sched = Info.ScheduleOn && Info.ScheduleAt.Length > 0;
            string extra = sched ? ScheduleForm.Describe(true, Info.ScheduleAt, Info.ScheduleDays) : Info.Tag.Length > 0 ? Info.Tag : linked ? "Auto-loads with " + Info.AutoApp : "";
            string sub = extra.Length > 0 ? extra + "  \u00b7  " + Info.Facts : Info.Facts;
            Theme.DrawText(g, sub, Theme.F(10.5f), Theme.Fade(extra.Length > 0 ? Theme.Accent2 : Theme.Muted, Alpha),
                new RectangleF(x0, Height / 2f, Math.Max(1f, right - x0), Height / 2f - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);

            if (!hot) return;
            for (int k = 0; k < 2; k++)
            {
                var ir = IconR(k);
                bool hz = zone == k + 1;
                using (var p = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    p.AddRectangle(ir);
                    Theme.FillGlassHover(g, p, hz, Alpha);
                    using (var pen = new Pen(Theme.Fade(Theme.Text, (hz ? 0.3f : 0.14f) * Alpha), 1f)) g.DrawPath(pen, p);
                }
                if (k == 0) Glyphs.Draw(g, "more", ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f, Theme.SF(15), Theme.Fade(hz ? Theme.Text : Theme.Muted, Alpha));
                else Glyphs.Draw(g, Info.Fav ? "starfill" : "star", ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f, Theme.SF(14),
                    Theme.Fade(Info.Fav ? Color.FromArgb(252, 211, 77) : hz ? Theme.Text : Theme.Muted, Alpha));
            }
        }
    }
}

namespace AC
{
    /// <summary>One macro step: number, action (click to change), its settings, and move/delete.</summary>
    partial class StepRow : SkControl, IListRow, IRailRow
    {
        // ---- logic blocks: set by the main window after it builds the row ----
        /// <summary>How many blocks this row sits inside (it's indented that far).</summary>
        public int Depth;
        /// <summary>The colors of the blocks it sits inside, outermost first (the lines on its left).</summary>
        public Color[] RailColors;
        /// <summary>Inside a folded block: not shown.</summary>
        public bool HiddenRow;
        public int Indent { get { return Depth; } }
        public Color[] Rails { get { return RailColors; } }
        public bool Hidden { get { return HiddenRow; } }
        /// <summary>The block's color (logic rows).</summary>
        public Color LogicColor = Color.Empty;
        /// <summary>A block header: how many steps it holds (-1: not a header).</summary>
        public int InsideCount = -1;
        /// <summary>Replaces the row's words (Random options show their chance this way).</summary>
        public string Sentence;
        /// <summary>While it runs: TRUE / FALSE / lap 2 of 5 on the header (null: nothing).</summary>
        public string Chip;
        public Color ChipColor;
        /// <summary>While it runs: a branch the run didn't take (drawn faint).</summary>
        public bool Dim;
        /// <summary>The block is broken here (no End, an Else outside an If): a red edge.</summary>
        public string Problem;
        /// <summary>End rows: the branches the block can still get ("+ Else if", "+ Else").</summary>
        public System.Collections.Generic.List<BranchType> AddBranches = new System.Collections.Generic.List<BranchType>();
        bool IsLogicRow { get { return Logic.IsLogic(S.Kind); } }

        // ---- pick (Ctrl/Shift click) and drag by the number ----
        bool selectedRow;
        public bool Selected { get { return selectedRow; } set { selectedRow = value; } }
        public bool OnHandle(Point p) { var b = Badge; b.Inflate(Theme.SF(4), Theme.SF(6)); return b.Contains(p); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var list = Parent as ScrollList;
            if (list == null || e.Button != MouseButtons.Left || Locked) return;
            if (OnHandle(e.Location)) list.BeginRowDrag(this, e.Location);
            else if (!Hit(e.Location)) list.ClickRow(this, ModifierKeys);   // click the row itself: pick it (Ctrl / Shift: several)
        }

        void HandleCursor(MouseEventArgs e)
        {
            if (!Locked && OnHandle(e.Location) && Parent is ScrollList && ((ScrollList)Parent).Reorderable) Cursor = Cursors.SizeNS;
        }

        void DrawSelected(Graphics g)
        {
            if (!selectedRow) return;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            {
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.16f))) g.FillPath(b, path);
                using (var pen = new Pen(Theme.Accent1, Theme.SF(1.5f))) g.DrawPath(pen, path);
            }
        }

        public readonly int Index;
        public readonly MacroStep S;
        public KeyCapture Kc;
        Stepper num, num2;
        InputBox text;
        bool active;
        readonly bool isLast;
        int zone = -1;      // 0 action pill, 1 option pill, 2 up, 3 down, 4 more menu, 5 spot pill, 6 clear spot, 7 picture pill, 8 on/off box, 9 note, 10 hold range
        readonly int total;
        bool syncing;
        /// <summary>Thumbnail of a picture in the Images folder, by name (set by the main window).</summary>
        public static Func<string, Bitmap> ImageThumb;
        readonly ToolTip tip = new ToolTip();
        /// <summary>The theme's color for a kind of step: mouse, keys, waits, logic, pictures.</summary>
        public static Color KindColor(StepKind k)
        {
            int i;
            switch (k)
            {
                case StepKind.Click: case StepKind.Move: case StepKind.Scroll: case StepKind.Drag: i = 0; break;
                case StepKind.Press: case StepKind.Hold: case StepKind.Down: case StepKind.Up: case StepKind.Type: i = 1; break;
                case StepKind.Wait: case StepKind.WaitColor: case StepKind.WaitImage: case StepKind.WaitWindow: i = 2; break;
                case StepKind.FindAny: case StepKind.ReadNumber: case StepKind.Screenshot: i = 4; break;
                default: i = 3; break;
            }
            return Theme.Kinds[Math.Min(i, Theme.Kinds.Length - 1)];
        }

        public static readonly string[] KindNames = { "Press", "Hold", "Key down", "Key up", "Type", "Wait", "Click", "Move", "Scroll", "Drag", "Repeat", "Color", "Image", "If", "Counter", "Find any", "Run macro", "Set", "Read", "Window", "Block", "Branch", "End", "Jump", "Call", "Shot" };
        /// <summary>A macro's name by its number (set by the main window), for "Run macro" steps.</summary>
        public static Func<int, string> SlotName = k => "Macro " + (k + 1);
        static readonly string[] BtnNames = { "Left", "Right", "Middle" };
        static readonly string[] IconKinds = { "box", "more" };
        /// <summary>True when the list leaves room above each step for its note (some step has one).</summary>
        readonly bool band;
        /// <summary>Width of the note tag on the right of the details (0: no note).</summary>
        readonly float noteW;

        public event Action<StepRow, string> Act;

        protected override void OnKeyActivate() { Raise("menu"); }
        protected override void OnMenuKey() { Raise("menu"); }

        public StepRow(int index, MacroStep s, int count, bool noteBand = false)
        {
            Index = index;
            S = s;
            band = false;   // notes are a tag inside the row now (one-line rows)
            if (!string.IsNullOrEmpty(s.Note))
                noteW = Math.Min(Theme.SF(96), TextRenderer.MeasureText(s.Note, Theme.F(10.5f, true), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(14));
            AccessibleName = "Step " + (index + 1) + ": " + KindNames[(int)s.Kind] + (s.NeedsKey && s.Vk > 0 ? " " + MacroStep.KeyText(s.Vk, s.Mods) : "")
                + (string.IsNullOrEmpty(s.Note) ? "" : ", note: " + s.Note) + (s.Off ? ", turned off" : "");
            AccessibleRole = AccessibleRole.ListItem;
            total = count;
            isLast = index >= count - 1;
            var k = s.Kind;
            if (s.NeedsKey)
            {
                Kc = new KeyCapture { BackColor = RowColors.Raised, Key = s.Vk };
                Kc.Namer = v => MacroStep.KeyText(v, S.Mods);
                Kc.CaptureStarted += (o, e) => Raise("key");
                Controls.Add(Kc);
            }
            if (k == StepKind.Hold || k == StepKind.Wait || k == StepKind.Scroll || k == StepKind.Repeat || k == StepKind.If || k == StepKind.Counter)
            {
                num = NewStepper();
                if (k == StepKind.Hold)
                {
                    num.Decimals = 2;
                    num.SetRange(0.05, 600);
                    num.StepFn = v => v < 1 ? 0.1 : v < 10 ? 0.5 : 5;
                    num.Value = Math.Max(50, s.Ms) / 1000.0;
                    num.ValueChanged += (o, e) =>
                    {
                        S.Ms = (int)Math.Round(num.Value * 1000);
                        if (S.Ms2 > 0 && S.Ms2 <= S.Ms) { S.Ms2 = 0; PerformLayout(); Invalidate(); }   // range collapsed: same time every round
                        Raise("changed");
                    };
                }
                else if (k == StepKind.Wait)
                {
                    Func<double, double> stepFn = v => v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 5000;
                    num.SetRange(0, 600000);
                    num.StepFn = stepFn;
                    num.Value = s.Ms;
                    num2 = NewStepper();
                    num2.SetRange(0, 600000);
                    num2.StepFn = stepFn;
                    num2.Value = Math.Max(s.Ms, s.Ms2);
                    tip.SetToolTip(num, "Wait at least this long (ms)");
                    tip.SetToolTip(num2, "Wait at most this long (ms). A random time in between is picked each time.");
                    num.ValueChanged += (o, e) =>
                    {
                        S.Ms = (int)num.Value;
                        if (!syncing && num2.Value < num.Value) { syncing = true; num2.Value = num.Value; syncing = false; }
                        S.Ms2 = (int)num2.Value;
                        Raise("changed");
                    };
                    num2.ValueChanged += (o, e) =>
                    {
                        S.Ms2 = (int)num2.Value;
                        if (!syncing && num.Value > num2.Value) { syncing = true; num.Value = num2.Value; S.Ms = (int)num.Value; syncing = false; }
                        Raise("changed");
                    };
                    Controls.Add(num2);
                }
                else if (k == StepKind.If)
                {
                    num.SetRange(1, Math.Max(1, count));
                    num.StepFn = v => 1;
                    num.Value = Math.Max(1, Math.Min(count, s.Target));
                    num.ValueChanged += (o, e) => { S.Target = (int)num.Value; Raise("changed"); };
                    tip.SetToolTip(num, "If it's true, go to this step. If not, carry on with the next one.");
                }
                else if (k == StepKind.Counter)
                {
                    num.SetRange(1, 99999);
                    num.StepFn = v => v < 10 ? 1 : v < 100 ? 5 : v < 1000 ? 50 : 500;
                    num.Value = Math.Max(1, s.Count);
                    num.ValueChanged += (o, e) => { S.Count = (int)num.Value; Raise("changed"); };
                    tip.SetToolTip(num, "Counts each time the macro reaches this step. At this number it stops the run, or goes to a step.");
                    num2 = NewStepper();
                    num2.SetRange(1, Math.Max(1, count));
                    num2.StepFn = v => 1;
                    num2.Value = Math.Max(1, Math.Min(count, s.Target));
                    num2.ValueChanged += (o, e) => { S.Target = (int)num2.Value; Raise("changed"); };
                    tip.SetToolTip(num2, "The step to go to (the counter then starts again from 0)");
                    num2.Visible = s.Button == 1;
                    Controls.Add(num2);
                }
                else if (k == StepKind.Scroll)
                {
                    num.SetRange(1, 100);
                    num.StepFn = v => 1;
                    num.Value = Math.Max(1, s.Count);
                    num.ValueChanged += (o, e) => { S.Count = (int)num.Value; Raise("changed"); };
                    tip.SetToolTip(num, "How many wheel clicks");
                }
                else
                {
                    num.SetRange(1, Math.Max(1, index));
                    num.StepFn = v => 1;
                    num.Value = Math.Max(1, Math.Min(index, s.Target));
                    num.ValueChanged += (o, e) => { S.Target = (int)num.Value; Raise("changed"); };
                    tip.SetToolTip(num, "Go back to this step number");
                    num2 = NewStepper();
                    num2.SetRange(1, 100000);
                    num2.StepFn = v => v < 10 ? 1 : v < 100 ? 5 : 50;
                    num2.Value = Math.Max(1, s.Count);
                    num2.ValueChanged += (o, e) => { S.Count = (int)num2.Value; Raise("changed"); };
                    tip.SetToolTip(num2, "How many times those steps run in total");
                    Controls.Add(num2);
                }
                Controls.Add(num);
            }
            if (k == StepKind.Type || k == StepKind.SetVar || k == StepKind.ReadNumber || k == StepKind.WaitWindow || k == StepKind.Screenshot)
            {
                text = new InputBox { BackColor = RowColors.Raised,
                    Placeholder = k == StepKind.SetVar ? "gold = gold + 10" : k == StepKind.ReadNumber ? "into" : k == StepKind.WaitWindow ? "Window title or app" : k == StepKind.Screenshot ? "Name (optional), like Drop {count}" : "Text to type" };
                text.Box.Font = Theme.F(12.5f);
                text.Box.MaxLength = k == StepKind.Type ? 500 : k == StepKind.ReadNumber ? Vars.MaxNameLength : 120;
                if (k == StepKind.SetVar) tip.SetToolTip(text.Box, "Math with variables: gold = gold + 10,  hp -= 5,  count++,  x = random(1, 6)");
                else if (k == StepKind.ReadNumber) tip.SetToolTip(text.Box, "The variable that gets the number (like hp). Use it in If (hp < 30), Set or Type ({hp}).");
                else if (k == StepKind.WaitWindow) tip.SetToolTip(text.Box, "Part of the window's title (Roblox) or its program name (RobloxPlayerBeta). The \u22ef menu lists open windows.");
                else if (k == StepKind.Screenshot) tip.SetToolTip(text.Box, "The file's name, before the date and time. Put a variable's value in with {name}. Files go to the Screenshots folder (the \u22ef menu opens it).");
                else tip.SetToolTip(text.Box, "Put a variable's value in with {name}, like Gold: {gold}");
                text.Box.Text = s.Text ?? "";
                text.Box.TextChanged += (o, e) => { S.Text = text.Box.Text; };
                text.Box.Leave += (o, e) => Raise("changed");
                Controls.Add(text);
            }
            if (k == StepKind.Repeat && index == 0) { num.Visible = false; num2.Visible = false; }
        }

        // rows are rebuilt on every edit: release the tooltip window, or each rebuild would leak it (and the whole row)
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tip.RemoveAll(); tip.Dispose(); }
            base.Dispose(disposing);
        }

        static Stepper NewStepper()
        {
            var st = new Stepper { BackColor = RowColors.Raised, ZoneScale = 0.78f };
            st.FontPx = 12.5f;
            st.Decimals = 0;
            return st;
        }

        public bool Active
        {
            get { return active; }
            set { if (active != value) { active = value; Invalidate(); } }
        }

        void Raise(string w) { var h = Act; if (h != null) h(this, w); }

        const int IconCount = 2;
        float SwitchW { get { return Theme.SF(46); } }
        float MenuW { get { return Theme.SF(34); } }
        /// <summary>Right end of the step's own controls (the note tag, then the switch and menu columns, are after it).</summary>
        float DetailsEnd { get { return ControlsEnd - (NoteFits ? noteW + Theme.SF(4) : 0f); } }
        float ControlsEnd { get { return Width - SwitchW - MenuW - Theme.SF(6); } }
        /// <summary>The least room each kind needs for its controls (unscaled), so a note tag only takes what's spare.</summary>
        float MinEnd
        {
            get
            {
                switch (S.Kind)
                {
                    case StepKind.Counter: case StepKind.If: case StepKind.Wait: case StepKind.Scroll: case StepKind.WaitColor: return 330;
                    case StepKind.ReadNumber: case StepKind.WaitImage: case StepKind.FindAny: case StepKind.Hold: case StepKind.Repeat: return 314;
                    case StepKind.WaitWindow: case StepKind.Screenshot: return 270;
                    case StepKind.Click: case StepKind.Drag: return 280;
                }
                return 220;
            }
        }
        /// <summary>The bottom edge of the row, under the controls: click to insert a step below.</summary>
        RectangleF InsertStrip { get { return new RectangleF(Theme.SF(38), Height - Theme.SF(7), ControlsEnd - Theme.SF(38), Theme.SF(7)); } }
        bool NoteFits { get { return noteW > 0 && ControlsEnd - noteW - Theme.SF(4) >= Theme.SF(MinEnd) - Ox; } }
        /// <summary>The note, as a tag after the details (click to edit).</summary>
        RectangleF NoteTag { get { return NoteFits ? new RectangleF(ControlsEnd - noteW, Mid(Theme.SF(22)), noteW, Theme.SF(22)) : RectangleF.Empty; } }
        /// <summary>Top of the controls: below the note line when the list shows notes.</summary>
        float Top0 { get { return band ? Theme.SF(15) : 0f; } }
        /// <summary>A full-height strip of the controls area (for labels between controls).</summary>
        RectangleF Strip(float x, float w) { return new RectangleF(x, Top0, w, Height - Top0); }
        float Mid(float h) { return Top0 + (Height - Top0 - h) / 2f; }
        float PillY { get { return Mid(Theme.SF(28)); } }
        RectangleF Badge { get { return new RectangleF(Theme.SF(8), Mid(Theme.SF(24)), Theme.SF(24), Theme.SF(24)); } }
        RectangleF KindPill { get { return new RectangleF(Theme.SF(38), PillY, Theme.SF(72) - Ox, Theme.SF(28)); } }
        /// <summary>Rows inside blocks are narrower: their details move left by this much (the kind pill gets smaller).</summary>
        float Ox { get { return Math.Min(Depth * Theme.SF(10), Theme.SF(26)); } }
        float XF(float n) { return Theme.SF(n) - Ox; }
        int XI(float n) { return Theme.S(n) - (int)Math.Round(Ox); }
        /// <summary>The note line above the controls (only with <see cref="band"/>).</summary>
        RectangleF NoteRect { get { return band ? new RectangleF(Theme.SF(38), Theme.SF(1), Math.Max(Theme.SF(40), DetailsEnd - Theme.SF(38)), Theme.SF(15)) : RectangleF.Empty; } }
        /// <summary>Full-height columns on the right (Fitts: big targets): 0 on/off switch, 1 the menu.</summary>
        RectangleF Icon(int k) { return k == 0 ? new RectangleF(Width - MenuW - SwitchW, 0, SwitchW, Height) : new RectangleF(Width - MenuW, 0, MenuW, Height); }

        /// <summary>Left / Right (Click, Drag), Down / Up (Scroll), Becomes / Changes (Wait for color).</summary>
        RectangleF OptPill
        {
            get
            {
                switch (S.Kind)
                {
                    case StepKind.Click: case StepKind.Drag: case StepKind.Scroll:
                        return new RectangleF(XF(116), PillY, Theme.SF(62), Theme.SF(28));
                    case StepKind.WaitColor:
                        return new RectangleF(XF(242), PillY, DetailsEnd - XF(242), Theme.SF(28));
                    case StepKind.WaitImage: case StepKind.FindAny:
                        return new RectangleF(XF(230), PillY, DetailsEnd - XF(230), Theme.SF(28));
                    case StepKind.RunMacro:
                        return new RectangleF(XF(116), PillY, DetailsEnd - XF(116), Theme.SF(28));
                    case StepKind.ReadNumber:
                        return new RectangleF(XF(212), PillY, Theme.SF(46), Theme.SF(28));
                    case StepKind.WaitWindow: case StepKind.Screenshot:
                        return new RectangleF(XF(116), PillY, Theme.SF(92), Theme.SF(28));
                    case StepKind.If:
                        return new RectangleF(XF(116), PillY, Theme.SF(58), Theme.SF(28));
                    case StepKind.Counter:
                        return new RectangleF(XF(204), PillY, Theme.SF(56), Theme.SF(28));
                }
                return RectangleF.Empty;
            }
        }

        /// <summary>The picture used by Wait for image / If image.</summary>
        RectangleF ImagePill
        {
            get
            {
                if (S.Kind == StepKind.WaitImage || S.Kind == StepKind.FindAny) return new RectangleF(XF(116), PillY, Theme.SF(110), Theme.SF(28));
                if (S.Kind == StepKind.If && S.Button < 2) return new RectangleF(XF(178), PillY, Theme.SF(70), Theme.SF(28));
                return RectangleF.Empty;
            }
        }

        RectangleF SpotPill
        {
            get
            {
                switch (S.Kind)
                {
                    case StepKind.Click: case StepKind.Drag:
                        return new RectangleF(XF(184), PillY, DetailsEnd - XF(184), Theme.SF(28));
                    case StepKind.Move:
                        return new RectangleF(XF(116), PillY, Math.Min(Theme.SF(170), DetailsEnd - XF(116)), Theme.SF(28));
                    case StepKind.WaitColor:
                        return new RectangleF(XF(116), PillY, Theme.SF(120), Theme.SF(28));
                    case StepKind.If:
                        if (S.Button == 2 || S.Button == 3) return new RectangleF(XF(178), PillY, Theme.SF(70), Theme.SF(28));
                        break;
                    case StepKind.ReadNumber:
                        return new RectangleF(XF(116), PillY, Theme.SF(92), Theme.SF(28));
                }
                return RectangleF.Empty;
            }
        }

        /// <summary>If "Math": the condition, like "hp &lt; 30" (click to edit).</summary>
        RectangleF CondPill { get { return S.IsMathIf ? new RectangleF(XF(178), PillY, Theme.SF(70), Theme.SF(28)) : RectangleF.Empty; } }

        RectangleF ClearSpot
        {
            get
            {
                if (S.Kind != StepKind.Click || !S.At) return RectangleF.Empty;
                var sp = SpotPill;
                return new RectangleF(sp.Right - Theme.SF(26), sp.Y, Theme.SF(26), sp.Height);
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Theme.S(28), y = (int)Mid(h), x = XI(116);
            int end = (int)DetailsEnd;
            switch (S.Kind)
            {
                case StepKind.Hold:
                    if (HasRange)
                    {
                        // random length: key, shortest time, then "to 1.5 s" (click it to change)
                        if (Kc != null) Kc.SetBounds(x, y, Theme.S(92), h);
                        if (num != null) num.SetBounds(x + Theme.S(96), y, Theme.S(66), h);
                    }
                    else
                    {
                        if (Kc != null) Kc.SetBounds(x, y, Theme.S(112), h);
                        if (num != null) num.SetBounds(x + Theme.S(118), y, Math.Max(Theme.S(60), end - (x + Theme.S(118)) - Theme.S(14)), h);
                    }
                    break;
                case StepKind.Wait:
                    if (num != null) num.SetBounds(x, y, Theme.S(84), h);
                    if (num2 != null) num2.SetBounds(XI(218), y, Theme.S(84), h);
                    break;
                case StepKind.If:
                    if (num != null) num.SetBounds(XI(264), y, Math.Max(Theme.S(58), end - XI(264)), h);
                    break;
                case StepKind.Scroll:
                    if (num != null) num.SetBounds(XI(184), y, Theme.S(100), h);
                    break;
                case StepKind.Counter:
                    if (num != null) num.SetBounds(XI(116), y, Theme.S(84), h);
                    if (num2 != null) num2.SetBounds(XI(264), y, Math.Max(Theme.S(58), end - XI(264)), h);
                    break;
                case StepKind.Repeat:
                    if (num != null) num.SetBounds(XI(152), y, Theme.S(80), h);
                    if (num2 != null) num2.SetBounds(XI(252), y, Math.Min(Theme.S(90), end - XI(252)), h);
                    break;
                case StepKind.Type: case StepKind.SetVar:
                    if (text != null) text.SetBounds(x, y, Math.Max(Theme.S(60), end - x), h);
                    break;
                case StepKind.ReadNumber:
                    if (text != null) text.SetBounds(XI(262), y, Math.Max(Theme.S(50), end - XI(262)), h);
                    break;
                case StepKind.WaitWindow: case StepKind.Screenshot:
                    if (text != null) text.SetBounds(XI(214), y, Math.Max(Theme.S(50), end - XI(214)), h);
                    break;
                default:
                    if (Kc != null) Kc.SetBounds(x, y, Math.Min(Theme.S(190), end - x), h);
                    break;
            }
        }

        bool HasRange { get { return S.Kind == StepKind.Hold && S.Ms2 > S.Ms; } }

        /// <summary>Hold with a random length: the "to 1.5 s" label after the time.</summary>
        RectangleF RangeRect
        {
            get
            {
                if (!HasRange || num == null) return RectangleF.Empty;
                return new RectangleF(num.Right + Theme.SF(2), PillY, Math.Max(Theme.SF(30), DetailsEnd - num.Right - Theme.SF(2)), Theme.SF(28));
            }
        }

        protected override void OnLockedChanged()
        {
            if (Kc != null) Kc.Locked = Locked;
            if (num != null) num.Locked = Locked;
            if (num2 != null) num2.Locked = Locked;
            if (text != null) { text.Locked = Locked; text.Box.ReadOnly = Locked; }
        }

        int ZoneAt(Point p)
        {
            if (IsLogicRow) return LogicZoneAt(p);
            if (KindPill.Contains(p)) return 0;
            if (ClearSpot.Contains(p)) return 6;
            if (SpotPill.Contains(p)) return 5;
            if (ImagePill.Contains(p)) return 7;
            if (OptPill.Contains(p)) return 1;
            if (Icon(0).Contains(p)) return 8;
            if (CondPill.Contains(p)) return 11;
            if (RangeRect.Contains(p)) return 10;
            if (Icon(1).Contains(p)) return 4;
            if (NoteTag.Contains(p)) return 9;
            if (InsertStrip.Contains(p)) return 12;
            return -1;
        }

        static int IconZone(int k) { return k == 0 ? 8 : 4; }

        bool ZoneOn(int z) { return z >= 0 && !(z == 8 && NoSwitch); }
        /// <summary>Else / End rows can't be turned off on their own (turn off the block's header).</summary>
        bool NoSwitch { get { return S.Kind == StepKind.Branch || S.Kind == StepKind.End; } }

        protected override bool Hit(Point p) { int z = ZoneAt(p); return z >= 0 && ZoneOn(z); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone)
            {
                zone = z;
                Invalidate();
                string t = null;
                if (z == 5) t = S.Kind == StepKind.WaitColor ? "Click to pick the pixel to watch" : S.Kind == StepKind.Drag ? "Click to pick where the drag starts and ends" : "Click to pick a spot on screen";
                else if (z == 6) t = "Click where the mouse is instead";
                else if (z == 1 && S.Kind == StepKind.WaitColor) t = S.Button == 0 ? "Waits until the pixel becomes this color" : "Waits until the pixel is no longer this color";
                else if (z == 0) t = "Change what this step does";
                else if (z == 7) t = "Pick the picture (from your Images folder, or capture a new one)";
                else if (z == 4) t = "More: note, play from here, test, move, duplicate, copy, paste, delete";
                else if (z == 8) t = S.Off ? "Turned off: the run skips this step. Click to turn it on." : "On. Click to turn it off (the run skips it, it stays here).";
                else if (z == 9) t = "Click to edit the note";
                else if (z == 12) t = "Insert a step below this one";
                else if (z == 10) t = "Holds a random time in this range. Click to change.";
                else if (z == 11) t = "The check, like hp < 30 or gold >= 1000. Click to change.";
                else if (z == 1 && S.Kind == StepKind.ReadNumber) t = "123: the first number it reads.  x/y %: \"45/150\" becomes 30 (percent), good for HP bars";
                else if (z == 5 && S.Kind == StepKind.ReadNumber) t = "Drag a box around the number on screen";
                else if (S.IsJump && !string.IsNullOrEmpty(S.Goto) && z < 0) t = "Goes to the step with the note \"" + S.Goto + "\", wherever it is";
                else if (z < 0 && !string.IsNullOrEmpty(S.Note)) t = "Note: " + S.Note + (NoteFits ? "" : "  (the menu edits it)");
                else if (z == 1 && S.Kind == StepKind.WaitImage) t = "Wait until it appears, appears and click it, or disappears";
                else if (z == 1 && S.Kind == StepKind.If) t = "What to check: a picture on screen, or a pixel's color";
                else if (z == 1 && S.Kind == StepKind.Counter) t = "When the count is reached: stop the run, or go to a step";
                else if (z == 1 && S.Kind == StepKind.FindAny) t = "Just go on, or click the picture it found first";
                else if (z == 1 && S.Kind == StepKind.WaitWindow) t = "Wait: until the window is open.  Wait + front: then bring it to the front.  To front: bring it to the front if it's open, don't wait";
                else if (z == 1 && S.Kind == StepKind.RunMacro) t = "The macro to play (once, from its first step). Then this macro carries on.";
                else if (z == 1 && S.Kind == StepKind.Screenshot) t = "Screen: the whole screen the game is on.  Window: just the window in front";
                else if (z == 7 && S.Kind == StepKind.FindAny) t = "Its pictures, and the step each one goes to";
                if (IsLogicRow) t = LogicTip(z);
                tip.SetToolTip(this, t);
            }
            base.OnMouseMove(e);
            HandleCursor(e);
        }

        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        protected override void OnPress(Point p)
        {
            switch (ZoneAt(p))
            {
                case 0: Raise("kind"); break;
                case 1:
                    if (S.Kind == StepKind.RunMacro) { Raise("slot"); return; }
                    if (S.Kind == StepKind.FindAny) S.Count = S.Count == 1 ? 0 : 1;
                    else if (S.Kind == StepKind.Scroll || S.Kind == StepKind.WaitColor) S.Button = S.Button == 0 ? 1 : 0;
                    else if (S.Kind == StepKind.WaitImage)
                    {
                        // appears -> appears + click -> disappears
                        if (S.Button == 0 && S.Count == 0) S.Count = 1;
                        else if (S.Button == 0) { S.Button = 1; S.Count = 0; }
                        else { S.Button = 0; S.Count = 0; }
                    }
                    else if (S.Kind == StepKind.If)
                    {
                        int was = S.Button;
                        S.Button = (S.Button + 1) % 5;
                        if (S.Button == 4 || was == 4) S.Text = "";   // a picture name isn't a check, and the other way round
                    }
                    else if (S.Kind == StepKind.ReadNumber) S.Button = S.Button == 0 ? 1 : 0;
                    else if (S.Kind == StepKind.WaitWindow) S.Button = (S.Button + 1) % 3;
                    else if (S.Kind == StepKind.Screenshot) S.Button = S.Button == 0 ? 1 : 0;
                    else if (S.Kind == StepKind.Counter) { S.Button = S.Button == 0 ? 1 : 0; if (num2 != null) num2.Visible = S.Button == 1; }
                    else S.Button = (S.Button + 1) % 3;
                    Invalidate();
                    Raise("changed");
                    break;
                case 2: Raise("up"); break;
                case 3: Raise("down"); break;
                case 4: Raise("menu"); break;
                case 5: Raise("spot"); break;
                case 6: S.At = false; Invalidate(); Raise("changed"); break;
                case 7: Raise("image"); break;
                case 8: S.Off = !S.Off; Invalidate(); Raise("toggle"); break;
                case 9: Raise("note"); break;
                case 10: Raise("range"); break;
                case 11: Raise("cond"); break;
                case 12: Raise("insert"); break;
                case 13: Raise("limit"); break;
                case 14: Raise("fold"); break;
                case 15: Raise("ltext"); break;
                default:
                    int z = ZoneAt(p);
                    if (z >= 20 && z - 20 < AddBranches.Count) Raise("addbr:" + (int)AddBranches[z - 20]);
                    break;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && !Locked) Raise("menu");
        }

        void DrawImagePill(Graphics g, RectangleF r)
        {
            if (S.Kind == StepKind.FindAny) { DrawPicturesPill(g, r); return; }
            bool hot = zone == 7 && !Locked;
            using (var path = Theme.Round(r, Theme.SF(8)))
            {
                using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                if (string.IsNullOrEmpty(S.Text))
                    using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.6f), 1f)) g.DrawPath(pen, path);
            }
            if (string.IsNullOrEmpty(S.Text))
            {
                Theme.DrawText(g, "Pick a picture", Theme.F(11f), Theme.Fade(Theme.Accent2, Alpha), r);
                return;
            }
            var thumb = ImageThumb != null ? ImageThumb(S.Text) : null;
            float tx = r.X + Theme.SF(6);
            if (thumb != null)
            {
                float d = r.Height - Theme.SF(8);
                g.DrawImage(thumb, new RectangleF(tx, r.Y + Theme.SF(4), d, d));
                tx += d + Theme.SF(5);
            }
            else
            {
                Glyphs.Draw(g, "image", tx + Theme.SF(7), r.Y + r.Height / 2f, Theme.SF(12), Theme.Danger1);
                tx += Theme.SF(18);
            }
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(Theme.Fade(thumb != null ? Theme.Text : Theme.Danger1, Alpha)))
                g.DrawString(S.Text, Theme.F(S.Kind == StepKind.If ? 10f : 11f, true), b, new RectangleF(tx, r.Y, r.Right - tx - Theme.SF(4), r.Height), sf);
        }

        /// <summary>Find any: up to three thumbnails and how many pictures it looks for.</summary>
        void DrawPicturesPill(Graphics g, RectangleF r)
        {
            bool hot = zone == 7 && !Locked;
            var names = S.Branches().Select(b => b.Name).ToList();
            using (var path = Theme.Round(r, Theme.SF(8)))
            {
                using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                if (names.Count == 0) using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.6f), 1f)) g.DrawPath(pen, path);
            }
            if (names.Count == 0)
            {
                Theme.DrawText(g, "Pick pictures", Theme.F(11f), Theme.Fade(Theme.Accent2, Alpha), r);
                return;
            }
            float tx = r.X + Theme.SF(6), d = r.Height - Theme.SF(8);
            foreach (var n in names.Take(3))
            {
                var thumb = ImageThumb != null ? ImageThumb(n) : null;
                if (thumb != null) g.DrawImage(thumb, new RectangleF(tx, r.Y + Theme.SF(4), d, d));
                else Glyphs.Draw(g, "image", tx + d / 2f, r.Y + r.Height / 2f, Theme.SF(12), Theme.Danger1);
                tx += d - Theme.SF(6);
            }
            tx += Theme.SF(10);
            string t = names.Count == 1 ? names[0] : names.Count + " pics";
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(Theme.Fade(Theme.Text, Alpha)))
                g.DrawString(t, Theme.F(10.5f, true), b, new RectangleF(tx, r.Y, Math.Max(1, r.Right - tx - Theme.SF(4)), r.Height), sf);
        }

        /// <summary>Find any: "Sell → Sell loop · Boss → 9" for the note line.</summary>
        string BranchText()
        {
            var parts = S.Branches().Where(b => b.Target > 0)
                .Select(b => b.Name + " \u2192 " + (string.IsNullOrEmpty(b.Goto) ? b.Target.ToString() : b.Goto)).ToList();
            return parts.Count == 0 ? "" : string.Join("  \u00b7  ", parts);
        }

        string SpotText()
        {
            switch (S.Kind)
            {
                case StepKind.Click: return S.ClicksPicture ? "\u25A3 " + S.Text : S.At ? S.X + ", " + S.Y : "Where the mouse is";
                case StepKind.Move: return S.At ? "to " + S.X + ", " + S.Y : "Pick a spot";
                case StepKind.Drag: return S.At ? S.X + "," + S.Y + "  →  " + S.X2 + "," + S.Y2 : "Pick from and to";
                case StepKind.WaitColor: return S.At ? S.X + ", " + S.Y : "Pick a pixel";
                case StepKind.If: return S.At ? S.X + "," + S.Y : "Pick pixel";
                case StepKind.ReadNumber: return S.At ? (Math.Abs(S.X2 - S.X)) + "\u00d7" + (Math.Abs(S.Y2 - S.Y)) + " area" : "Pick area";
            }
            return "";
        }

        void DrawPill(Graphics g, RectangleF r, string t, bool hot, bool strong, float fontPx = 11.5f)
        {
            using (var path = Theme.Round(r, Theme.SF(8)))
            using (var b = new SolidBrush(hot && !Locked ? Theme.TrackHover : Theme.Track))
                g.FillPath(b, path);
            Theme.DrawText(g, t, Theme.F(fontPx, strong), Theme.Fade(strong ? Theme.Text : Theme.Muted, Alpha), r);
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            {
                using (var b = new SolidBrush(hover || zone >= 0 ? RowColors.RaisedHover : RowColors.Raised)) g.FillPath(b, path);
                if (IsLogicRow && LogicColor != Color.Empty)
                    using (var b = new SolidBrush(Theme.Fade(LogicColor, S.Kind == StepKind.Block ? 0.16f : S.Kind == StepKind.End ? 0.07f : 0.11f))) g.FillPath(b, path);
                if (active) using (var pen = new Pen(Theme.Accent2, Theme.SF(1.5f))) g.DrawPath(pen, path);
                else if (Problem != null) using (var pen = new Pen(Theme.Danger1, Theme.SF(1.5f))) g.DrawPath(pen, path);
            }
            DrawSelected(g);
            if (IsLogicRow)
            {
                DrawBadge(g);
                DrawLogic(g);
                DrawTail(g);
                if (Dim) using (var path = Theme.Round(r, Theme.SF(10))) using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.55f))) g.FillPath(b, path);
                return;
            }
            DrawBadge(g);
            DrawStep(g);
            DrawTail(g);
            if (Dim) using (var path = Theme.Round(r, Theme.SF(10))) using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.55f))) g.FillPath(b, path);
        }

        void DrawBadge(Graphics g)
        {

            var bd = Badge;
            if (active) using (var b = Theme.Grad(bd, false)) Theme.FillDot(g, b, bd);
            else using (var b = new SolidBrush(Theme.Track)) Theme.FillDot(g, b, bd);
            Theme.DrawText(g, (Index + 1).ToString(), Theme.F(Index >= 99 ? 9.5f : 11.5f, true), active ? Theme.OnAccent : S.Off ? Theme.Faint : Theme.Text, bd);
        }

        void DrawStep(Graphics g)
        {

            var kp = KindPill;
            if (S.Off)
            {
                // turned off: a plain grey pill with the action crossed out
                using (var path = Theme.Round(kp, Theme.SF(8)))
                using (var b = new SolidBrush(zone == 0 && !Locked ? Theme.TrackHover : Theme.Track))
                    g.FillPath(b, path);
                Theme.DrawText(g, KindNames[(int)S.Kind], Theme.F(11.5f, true), Theme.Fade(Theme.Muted, Alpha * 0.8f), kp);
                float tw = Math.Min(kp.Width - Theme.SF(8), g.MeasureString(KindNames[(int)S.Kind], Theme.F(11.5f, true)).Width + Theme.SF(4));
                float cx = kp.X + kp.Width / 2f, cy = kp.Y + kp.Height / 2f;
                using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.7f), Theme.SF(1.2f)))
                    g.DrawLine(pen, cx - tw / 2f, cy, cx + tw / 2f, cy);
            }
            else
            {
                // colored by what kind of step it is: a soft tint, a dot and the name in that color
                Color kc = KindColor(S.Kind);
                using (var path = Theme.Round(kp, Theme.SF(9)))
                using (var b = new SolidBrush(Theme.Fade(kc, (Theme.Light ? 0.13f : 0.2f) + (zone == 0 && !Locked ? 0.12f : 0f))))
                    g.FillPath(b, path);
                var kf = Theme.F(11.5f, true);
                string kn = KindNames[(int)S.Kind];
                float ktw = Math.Min(kp.Width - Theme.SF(18), g.MeasureString(kn, kf).Width);
                float dot = Theme.SF(5.5f), kx = kp.X + (kp.Width - (dot + Theme.SF(5) + ktw)) / 2f;
                using (var b = new SolidBrush(Theme.Fade(kc, Alpha))) Theme.FillDot(g, b, kx, kp.Y + (kp.Height - dot) / 2f, dot, dot);
                Theme.DrawText(g, kn, kf, Theme.Fade(kc, Alpha), new RectangleF(kx + dot + Theme.SF(4), kp.Y, ktw + Theme.SF(6), kp.Height), StringAlignment.Near);
            }

            var nr = NoteRect;
            if (!nr.IsEmpty && S.IsJump && !string.IsNullOrEmpty(S.Goto) && (S.Kind != StepKind.Counter || S.Button == 1))
            {
                // where it jumps, by name (right side of the note line)
                Theme.DrawText(g, "\u2192 " + S.Goto, Theme.F(10f, true), Theme.Fade(Theme.Muted, Alpha), nr, StringAlignment.Far);
            }
            if (!nr.IsEmpty && S.Kind == StepKind.FindAny)
            {
                string bt = BranchText();
                var br = string.IsNullOrEmpty(S.Note) && !S.Off ? nr : new RectangleF(nr.X + nr.Width * 0.4f, nr.Y, nr.Width * 0.6f, nr.Height);
                if (bt.Length > 0) Theme.DrawText(g, bt, Theme.F(10f, true), Theme.Fade(Theme.Muted, Alpha), br, StringAlignment.Far);
            }
            if (!nr.IsEmpty && (!string.IsNullOrEmpty(S.Note) || S.Off))
            {
                string nt = (S.Note ?? "") + (S.Off ? (string.IsNullOrEmpty(S.Note) ? "" : "  \u00b7  ") + "off (skipped)" : "");
                Color nc = zone == 9 && !Locked ? Theme.Text : S.Off && string.IsNullOrEmpty(S.Note) ? Theme.Faint : Theme.Accent2;
                Theme.DrawText(g, nt, Theme.F(10f, true), Theme.Fade(nc, Alpha), nr, StringAlignment.Near);
            }
            if (!string.IsNullOrEmpty(S.Note))
            {
                var tg = NoteTag;
                if (!tg.IsEmpty)
                {
                    // the note as a tag after the details
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, (zone == 9 && !Locked ? 0.24f : 0.13f) * Alpha))) g.FillRectangle(b, tg);
                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Center })
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, Alpha)))
                        g.DrawString(S.Note, Theme.F(10.5f, true), b, tg, sf);
                }
                else
                {
                    // no room on this kind of step: a small corner flag (hover the row for the note)
                    float f = Theme.SF(8);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, Alpha)))
                        g.FillPolygon(b, new[] { new PointF(0, 0), new PointF(f, 0), new PointF(0, f) });
                }
            }

            var op = OptPill;
            if (!op.IsEmpty)
            {
                string t = S.Kind == StepKind.Scroll ? (S.Button == 1 ? "Up" : "Down")
                         : S.Kind == StepKind.WaitColor ? (S.Button == 0 ? "Becomes it" : "Changes")
                         : S.Kind == StepKind.WaitImage ? (S.Button == 1 ? "Disappears" : S.Count == 1 ? "Appears + click" : "Appears")
                         : S.Kind == StepKind.If ? (S.Button == 0 ? "Image is" : S.Button == 1 ? "Image not" : S.Button == 2 ? "Color is" : S.Button == 3 ? "Color not" : "Math")
                         : S.Kind == StepKind.ReadNumber ? (S.Button == 1 ? "x/y %" : "123")
                         : S.Kind == StepKind.WaitWindow ? (S.Button == 0 ? "Wait" : S.Button == 1 ? "Wait + front" : "To front")
                         : S.Kind == StepKind.Screenshot ? (S.Button == 1 ? "Window" : "Screen")
                         : S.Kind == StepKind.Counter ? (S.Button == 0 ? "stop" : "go to")
                         : S.Kind == StepKind.FindAny ? (S.Count == 1 ? "Found + click" : "Found")
                         : S.Kind == StepKind.RunMacro ? "\u25b6  " + SlotName(Math.Max(0, S.Count)) + ", then go on"
                         : BtnNames[Math.Max(0, Math.Min(2, S.Button))];
                DrawPill(g, op, t, zone == 1, S.Kind == StepKind.If || S.Kind == StepKind.RunMacro, S.Kind == StepKind.If ? 10.5f : 11.5f);
            }

            var ip = ImagePill;
            if (!ip.IsEmpty) DrawImagePill(g, ip);
            var cp = CondPill;
            if (!cp.IsEmpty)
            {
                bool empty = string.IsNullOrWhiteSpace(S.Text);
                using (var path = Theme.Round(cp, Theme.SF(8)))
                {
                    using (var b = new SolidBrush(zone == 11 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                    if (empty) using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.6f), 1f)) g.DrawPath(pen, path);
                }
                Theme.DrawText(g, empty ? "hp < 30" : S.Text, Theme.F(10.5f, !empty), Theme.Fade(empty ? Theme.Accent2 : Theme.Text, Alpha), cp);
            }

            if (S.Kind == StepKind.If)
                Theme.DrawText(g, "\u2192", Theme.F(12f, true), Theme.Muted, Strip(XF(249), Theme.SF(14)));

            var sp = SpotPill;
            if (!sp.IsEmpty)
            {
                bool set = S.At;
                var tr = sp;
                if ((S.Kind == StepKind.WaitColor || S.Kind == StepKind.If) && set)
                {
                    using (var path = Theme.Round(sp, Theme.SF(8)))
                    using (var b = new SolidBrush(zone == 5 && !Locked ? Theme.TrackHover : Theme.Track))
                        g.FillPath(b, path);
                    float d = Theme.SF(S.Kind == StepKind.If ? 12 : 14);
                    var sw = new RectangleF(sp.X + Theme.SF(S.Kind == StepKind.If ? 6 : 9), sp.Y + (sp.Height - d) / 2f, d, d);
                    using (var b = new SolidBrush(Color.FromArgb(255, Color.FromArgb(S.Color)))) Theme.FillDot(g, b, sw);
                    using (var pen = new Pen(Theme.CardBorder, 1f)) Theme.DrawDot(g, pen, sw);
                    Theme.DrawText(g, SpotText(), Theme.F(S.Kind == StepKind.If ? 9.5f : 11.5f, true), Theme.Fade(Theme.Text, Alpha),
                        new RectangleF(sw.Right + Theme.SF(4), sp.Y, sp.Right - sw.Right - Theme.SF(6), sp.Height));
                }
                else
                {
                    if (S.Kind == StepKind.Click && set) tr = new RectangleF(sp.X, sp.Y, sp.Width - Theme.SF(20), sp.Height);
                    using (var path = Theme.Round(sp, Theme.SF(8)))
                    using (var b = new SolidBrush(zone == 5 && !Locked ? Theme.TrackHover : Theme.Track))
                        g.FillPath(b, path);
                    if (!set && S.Kind != StepKind.Click)
                        using (var path = Theme.Round(sp, Theme.SF(8)))
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.6f), 1f))
                            g.DrawPath(pen, path);
                    Theme.DrawText(g, SpotText(), Theme.F(S.Kind == StepKind.Drag && set ? 10.5f : 11.5f, set),
                        Theme.Fade(set ? Theme.Text : (S.Kind == StepKind.Click ? Theme.Muted : Theme.Accent2), Alpha), tr);
                    var cs = ClearSpot;
                    if (!cs.IsEmpty)
                        Glyphs.Draw(g, "x", cs.X + cs.Width / 2f - Theme.SF(3), cs.Y + cs.Height / 2f, Theme.SF(10),
                            zone == 6 && !Locked ? Theme.Danger1 : Theme.Faint);
                }
            }

            if (HasRange && num != null)
            {
                var rr = RangeRect;
                if (zone == 10 && !Locked) using (var path = Theme.Round(rr, Theme.SF(8))) using (var b = new SolidBrush(Theme.TrackHover)) g.FillPath(b, path);
                Theme.DrawText(g, "to " + (S.Ms2 / 1000.0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " s", Theme.F(11f, true),
                    Theme.Fade(zone == 10 ? Theme.Text : Theme.Muted, Alpha), rr);
            }
            else if (S.Kind == StepKind.Hold && num != null)
                Theme.DrawText(g, "s", Theme.F(11f), Theme.Faint, Strip(num.Right + Theme.SF(3), Theme.SF(12)), StringAlignment.Near);
            else if (S.Kind == StepKind.Wait && num != null && num2 != null)
            {
                Theme.DrawText(g, "to", Theme.F(11f), Theme.Faint, Strip(num.Right, num2.Left - num.Right));
                Theme.DrawText(g, "ms", Theme.F(11f), Theme.Faint, Strip(num2.Right + Theme.SF(3), Theme.SF(22)), StringAlignment.Near);
            }
            else if (S.Kind == StepKind.Scroll && num != null)
                Theme.DrawText(g, "clicks", Theme.F(11f), Theme.Faint, Strip(num.Right + Theme.SF(4), Theme.SF(44)), StringAlignment.Near);
            else if (S.Kind == StepKind.Repeat)
            {
                if (Index == 0)
                    Theme.DrawText(g, "Needs steps above it", Theme.F(11.5f), Theme.Faint, Strip(XF(116), DetailsEnd - XF(116)), StringAlignment.Near);
                else
                {
                    Theme.DrawText(g, "from", Theme.F(11.5f), Theme.Muted, Strip(XF(116), Theme.SF(36)), StringAlignment.Near);
                    Theme.DrawText(g, "×", Theme.F(13f, true), Theme.Muted, Strip(XF(234), Theme.SF(16)));
                }
            }

        }

        /// <summary>The insert strip and the switch / menu columns on the right.</summary>
        void DrawTail(Graphics g)
        {
            if (zone == 12 && !Locked)
            {
                var st = InsertStrip;
                using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, st.X, Height - Theme.SF(2), st.Width, Theme.SF(2));
                var lab = new RectangleF(st.X, Height - Theme.SF(14), Theme.SF(84), Theme.SF(14));   // under the kind (the row draws it, so nothing covers it)
                using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, lab);
                Theme.DrawText(g, "+ insert step", Theme.F(9.5f, true), Theme.Bg, lab);
            }

            for (int k = 0; k < IconCount; k++)
            {
                var ir = Icon(k);
                int z = IconZone(k);
                bool en = ZoneOn(z) && !Locked;
                bool hz = zone == z && en;
                if (hz) using (var b = new SolidBrush(Theme.Fade(Theme.TrackHover, 0.7f))) g.FillRectangle(b, ir);
                Color c = !en ? Theme.Fade(Theme.Faint, 0.5f) : hz ? Theme.Text : Theme.Muted;
                if (k == 0) { if (!NoSwitch) DrawOnSwitch(g, ir, en); }
                else
                {
                    using (var pen = new Pen(Theme.Fade(Theme.Line, Alpha), 1f)) g.DrawLine(pen, ir.X, ir.Y + Theme.SF(8), ir.X, ir.Bottom - Theme.SF(8));
                    Glyphs.Draw(g, IconKinds[k], ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f, Theme.SF(13), c);
                }
            }
        }

        /// <summary>The on/off switch: a small pill with a round knob (switches keep their original look).</summary>
        void DrawOnSwitch(Graphics g, RectangleF col, bool en)
        {
            float w = Theme.SF(30), h = Theme.SF(18);
            var sw = new RectangleF(col.X + (col.Width - w) / 2f, col.Y + (col.Height - h) / 2f, w, h);
            float a = en ? Alpha : 0.5f;
            bool sq = Theme.Square; Theme.Square = false;
            var old = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            try
            {
                using (var path = Theme.Round(sw, h / 2f))
                {
                    if (S.Off) using (var b = new SolidBrush(Theme.Fade(Theme.SwitchOff, a))) g.FillPath(b, path);
                    else using (var b = Theme.Grad(sw, false, a)) g.FillPath(b, path);
                }
                float k = Theme.SF(12);
                using (var b = new SolidBrush(Theme.Fade(Color.White, a)))
                    g.FillEllipse(b, S.Off ? sw.X + Theme.SF(3) : sw.Right - Theme.SF(3) - k, sw.Y + (h - k) / 2f, k, k);
            }
            finally { Theme.Square = sq; g.SmoothingMode = old; }
        }
    }
}
