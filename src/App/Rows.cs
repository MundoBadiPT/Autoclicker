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
    /// One point in the sequence: number (drag it), name and position, its click, how many times,
    /// the wait after it, on/off and a menu. Every part is a full-height column, so it's easy to hit.
    /// </summary>
    class PointRow : SkControl, IListRow
    {
        // ---- pick (Ctrl/Shift click) and drag by the number ----
        bool selectedRow;
        public bool Selected { get { return selectedRow; } set { selectedRow = value; } }
        public bool OnHandle(Point p) { return p.X < Theme.SF(38); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var list = Parent as ScrollList;
            if (list == null || e.Button != MouseButtons.Left || Locked) return;
            if (OnHandle(e.Location)) list.BeginRowDrag(this, e.Location);
            else if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) list.ClickRow(this, ModifierKeys);
        }

        public readonly int Index;
        public readonly ClickPoint P;
        bool active;
        readonly Stepper wait;
        readonly ToolTip tip = new ToolTip();
        int zone = -1;   // 0 handle, 1 name, 2 click, 3 times, 4 on/off, 5 menu
        static readonly string[] ZoneTips =
        {
            "Drag to move it. Ctrl or Shift click to pick several.",
            "Click: show it on screen. Double-click: rename it.",
            "How it clicks: left, right or middle, single, double or hold",
            "How many times it clicks here each round",
            "On or off. An off point is skipped but kept.",
            "Move, duplicate, add a point after it, delete..."
        };

        public event Action<PointRow, string> Act;
        static readonly string[] BtnNames = { "Left", "Right", "Middle" };

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
        protected override void OnKeyActivate() { Raise("ping"); }

        public PointRow(int index, ClickPoint p)
        {
            Index = index;
            P = p;
            AccessibleName = "Point " + (index + 1) + (string.IsNullOrEmpty(p.Name) ? "" : ", " + p.Name) + ", " + ClickText(p) + (p.Off ? ", off" : "");
            AccessibleRole = AccessibleRole.ListItem;
            wait = new Stepper { ZoneScale = 0.78f, Decimals = 0, BackColor = RowColors.Raised };
            wait.FontPx = 12f;
            wait.SetRange(0, 600000);
            wait.StepFn = v => v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 1000;
            wait.Value = p.ExtraMs;
            wait.ValueChanged += (s, e) => { P.ExtraMs = (int)wait.Value; Raise("changed"); };
            Controls.Add(wait);
            tip.SetToolTip(wait, "Wait after this point, in ms (on top of your speed)");
        }

        /// <summary>"Left click", "Right double", "Left hold 0.5 s".</summary>
        public static string ClickText(ClickPoint p)
        {
            string b = BtnNames[Math.Max(0, Math.Min(2, p.Button))];
            if (p.Style == 1) return b + " double";
            if (p.Style == 2) return b + " hold " + (p.HoldMs / 1000.0).ToString("0.##") + " s";
            return b + " click";
        }

        public bool Active
        {
            get { return active; }
            set { if (active != value) { active = value; Invalidate(); } }
        }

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
                case 3: return new RectangleF(R(192), 0, Theme.SF(42), Height);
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
            if (z != zone) { zone = z; Invalidate(); tip.SetToolTip(this, z >= 0 ? ZoneTips[z] : null); }
            base.OnMouseMove(e);
            if (!Locked && z == 0 && Parent is ScrollList && ((ScrollList)Parent).Reorderable) Cursor = Cursors.SizeNS;
        }

        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            // the name stays clickable (to show the spot) even while a run goes
            if (Locked && pressed == false && e.Button == MouseButtons.Left && ZoneAt(e.Location) == 1) { Raise("ping"); return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (!Locked && e.Button == MouseButtons.Left && ZoneAt(e.Location) == 1) Raise("rename");
        }

        protected override void OnPress(Point p)
        {
            if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0) return;   // picking rows, not pressing
            switch (ZoneAt(p))
            {
                case 1: Raise("ping"); break;
                case 2: Raise("style"); break;
                case 3: Raise("times"); break;
                case 4: P.Off = !P.Off; wait.Locked = Locked || P.Off; Invalidate(); Raise("toggle"); break;
                case 5: Raise("menu"); break;
            }
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(hover ? RowColors.RaisedHover : RowColors.Raised)) g.FillRectangle(b, r);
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

            // number (drag handle)
            float d = Theme.SF(24), cy = Height / 2f;
            var bd = new RectangleF(Theme.SF(8), cy - d / 2f, d, d);
            if (active) using (var b = Theme.Grad(bd, false)) g.FillRectangle(b, bd);
            else using (var b = new SolidBrush(zone == 0 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, bd);
            Theme.DrawText(g, (Index + 1).ToString(), Theme.F(11f, true), active ? Color.White : F(Theme.Text), bd);

            // name and position
            var nc = Col(1);
            nc.X += Theme.SF(6); nc.Width -= Theme.SF(8);
            bool named = !string.IsNullOrEmpty(P.Name);
            Theme.DrawText(g, named ? P.Name : "Point " + (Index + 1), Theme.F(12.5f, true), F(zone == 1 ? Theme.Accent2 : named ? Theme.Text : Theme.Muted),
                new RectangleF(nc.X, 0, nc.Width, cy + Theme.SF(1)), StringAlignment.Near, StringAlignment.Far);
            Theme.DrawText(g, P.X + ", " + P.Y + (P.Off ? "  ·  off" : ""), Theme.F(10.5f), F(Theme.Faint),
                new RectangleF(nc.X, cy + Theme.SF(1), nc.Width, cy - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);

            // how it clicks (opens a menu)
            var cc = Col(2); cc.Inflate(-Theme.SF(4), -Theme.SF(10));
            using (var b = new SolidBrush(zone == 2 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, cc);
            Theme.DrawText(g, ClickText(P), Theme.F(11.5f, true), F(Theme.Text), new RectangleF(cc.X + Theme.SF(8), cc.Y, cc.Width - Theme.SF(22), cc.Height), StringAlignment.Near);
            Glyphs.Draw(g, "down", cc.Right - Theme.SF(10), cy, Theme.SF(10), F(Theme.Muted));

            // times
            var tc = Col(3); tc.Inflate(-Theme.SF(3), -Theme.SF(10));
            using (var b = new SolidBrush(zone == 3 && !Locked ? Theme.TrackHover : Theme.Track)) g.FillRectangle(b, tc);
            Theme.DrawText(g, "×" + P.Times, Theme.F(11.5f, true), F(P.Times > 1 ? Theme.Accent2 : Theme.Muted), tc);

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
    class SessionRow : SkControl
    {
        public readonly SessionInfo Info;
        int zone = -1;      // 0 load, 1 more (notes, schedule, export), 2 link, 3 delete
        bool confirm;
        readonly Timer revert = new Timer { Interval = 3000 };
        readonly ToolTip tip = new ToolTip();
        static readonly string[] Icons = { "more", "link", "trash" };
        const int NIcons = 3;

        public event Action<SessionRow, string> Act;

        protected override void OnKeyActivate() { Raise("load"); }
        protected override void OnMenuKey() { Raise("menu"); }

        public SessionRow(SessionInfo info)
        {
            AccessibleRole = AccessibleRole.ListItem;
            Info = info;
            revert.Tick += (s, e) => { revert.Stop(); confirm = false; Invalidate(); };
            string t = (info.Notes ?? "") + (info.ScheduleAt.Length > 0 ? (info.Notes.Length > 0 ? "\n" : "") + "Starts by itself: " + ScheduleForm.Describe(info.ScheduleOn, info.ScheduleAt, info.ScheduleDays) : "");
            if (t.Length > 0) tip.SetToolTip(this, t);
            AccessibleName = info.Name;
            AccessibleDescription = info.Summary;
        }

        // rows are rebuilt often: release the tooltip window and timer, or each rebuild would leak them
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tip.RemoveAll(); tip.Dispose(); revert.Dispose(); }
            base.Dispose(disposing);
        }

        RectangleF IconR(int k)   // k: 0 more, 1 link, 2 delete
        {
            float s = Theme.SF(28);
            return new RectangleF(Width - Theme.SF(8) - (NIcons - k) * Theme.SF(30), (Height - s) / 2f, s, s);
        }
        RectangleF LoadR { get { return new RectangleF(IconR(0).X - Theme.SF(8) - Theme.SF(70), (Height - Theme.SF(32)) / 2f, Theme.SF(70), Theme.SF(32)); } }

        int ZoneAt(Point p)
        {
            if (LoadR.Contains(p)) return 0;
            for (int k = 0; k < NIcons; k++) if (IconR(k).Contains(p)) return 1 + k;
            return -1;
        }
        protected override bool Hit(Point p) { return ZoneAt(p) >= 0; }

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
            if (z == 3 || (z == 0 && confirm))
            {
                if (!confirm) { confirm = true; revert.Start(); Invalidate(); return; }
                revert.Stop();
                Raise("delete");
                return;
            }
            if (z == 0) Raise("load");
            else if (z == 1) Raise("menu");
            else if (z == 2) Raise("link");
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            using (var b = new SolidBrush(zone >= 0 ? RowColors.RaisedHover : RowColors.Raised))
                g.FillPath(b, path);

            bool linked = !string.IsNullOrEmpty(Info.AutoApp);
            float textW = LoadR.X - Theme.SF(20);
            Theme.DrawText(g, Info.Name, Theme.F(13.5f, true), Theme.Text,
                new RectangleF(Theme.SF(14), Theme.SF(7), textW, Height / 2f - Theme.SF(5)), StringAlignment.Near, StringAlignment.Far);
            bool hasNotes = !string.IsNullOrEmpty(Info.Notes);
            bool sched = Info.ScheduleOn && Info.ScheduleAt.Length > 0;
            string rest = hasNotes ? Info.Notes : Info.Summary;
            string sub = confirm ? "Click Delete again to remove it"
                       : sched ? ScheduleForm.Describe(true, Info.ScheduleAt, Info.ScheduleDays) + "  \u00b7  " + rest
                       : linked ? "Auto-loads with " + Info.AutoApp + "  \u00b7  " + rest
                       : rest;
            Theme.DrawText(g, sub, Theme.F(11.5f), confirm ? Theme.Danger1 : linked || sched ? Theme.Accent2 : hasNotes ? Theme.Text : Theme.Muted,
                new RectangleF(Theme.SF(14), Height / 2f + Theme.SF(1), textW, Height / 2f - Theme.SF(6)), StringAlignment.Near, StringAlignment.Near);

            var lr = LoadR;
            using (var path = Theme.Round(lr, Theme.SF(9)))
            {
                using (var b = Theme.Grad(lr, confirm, Alpha)) g.FillPath(b, path);
                if (zone == 0 && !Locked) using (var b = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillPath(b, path);
            }
            Theme.DrawText(g, confirm ? "Delete" : "Load", Theme.F(12.5f, true), Theme.Fade(Color.White, Alpha), lr);

            for (int k = 0; k < NIcons; k++)
            {
                var ir = IconR(k);
                bool hz = zone == k + 1 && !Locked;
                if (hz) using (var b = new SolidBrush(k == 2 ? Color.FromArgb(70, Theme.Danger1) : Theme.TrackHover)) Theme.FillDot(g, b, ir);
                Color c = k == 2 ? ((hz || confirm) ? Theme.Danger1 : Theme.Muted)
                        : (k == 1 && linked) || (k == 0 && (hasNotes || sched)) ? Theme.Accent2
                        : hz ? Theme.Text : Theme.Muted;
                Glyphs.Draw(g, Icons[k], ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f, Theme.SF(15), Theme.Fade(c, Alpha));
            }
        }
    }
}

namespace AC
{
    /// <summary>An image/color target: thumbnail, name, on/off, test (find it now) and delete.</summary>
    class TargetRow : SkControl
    {
        public readonly Template T;
        public readonly ToggleSwitch On;
        readonly bool tooBig;
        int zone = -1;     // 0 test, 1 menu

        public event Action<TargetRow, string> Act;

        protected override void OnKeyActivate() { Raise("menu"); }
        protected override void OnMenuKey() { Raise("menu"); }

        public TargetRow(Template t, bool enabled, bool tooBig)
        {
            T = t;
            AccessibleName = "Picture " + t.Name;
            AccessibleRole = AccessibleRole.ListItem;
            this.tooBig = tooBig;
            On = new ToggleSwitch { BackColor = RowColors.Raised };
            On.Checked = enabled;
            On.Changed += (s, e) => Raise("toggle");
            Controls.Add(On);
        }

        void Raise(string w) { var h = Act; if (h != null) h(this, w); }

        RectangleF Thumb { get { float s = Theme.SF(36); return new RectangleF(Theme.SF(8), (Height - s) / 2f, s, s); } }
        RectangleF IconR(int k) { float s = Theme.SF(28); return new RectangleF(Width - Theme.SF(8) - (2 - k) * Theme.SF(30), (Height - s) / 2f, s, s); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            On.SetBounds(Width - Theme.S(8) - Theme.S(60) - Theme.S(10) - Theme.S(40), (Height - Theme.S(22)) / 2, Theme.S(40), Theme.S(22));
        }

        protected override void OnLockedChanged() { On.Locked = Locked; }

        int ZoneAt(Point p) { return IconR(0).Contains(p) ? 0 : IconR(1).Contains(p) ? 1 : -1; }
        protected override bool Hit(Point p) { return ZoneAt(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone) { zone = z; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        protected override void OnPress(Point p)
        {
            int z = ZoneAt(p);
            if (z == 0) Raise("test");
            else if (z == 1) Raise("menu");
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && !Locked) Raise("menu");
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            using (var b = new SolidBrush(zone >= 0 ? RowColors.RaisedHover : RowColors.Raised))
                g.FillPath(b, path);

            // thumbnail on a checkerboard (shows transparency)
            var th = Thumb;
            using (var path = Theme.Round(th, Theme.SF(6)))
            {
                var st = g.Save();
                g.SetClip(path);
                float c = Theme.SF(6);
                using (var b1 = new SolidBrush(Color.FromArgb(48, 50, 62)))
                using (var b2 = new SolidBrush(Color.FromArgb(36, 38, 48)))
                    for (float yy = th.Y; yy < th.Bottom; yy += c)
                        for (float xx = th.X; xx < th.Right; xx += c)
                            g.FillRectangle(((int)((xx - th.X) / c) + (int)((yy - th.Y) / c)) % 2 == 0 ? b1 : b2, xx, yy, c, c);
                if (T.IsColor)
                    using (var b = new SolidBrush(Color.FromArgb(255, Color.FromArgb(T.Color)))) g.FillRectangle(b, th);
                else if (T.Thumb != null)
                    g.DrawImage(T.Thumb, th);
                g.Restore(st);
            }

            float tx = th.Right + Theme.SF(12);
            float tw = On.Left - tx - Theme.SF(8);
            Color fade = On.Checked ? Theme.Text : Theme.Muted;
            var nameFont = Theme.F(13f, true);
            float nameW = g.MeasureString(T.Name, nameFont).Width;
            Theme.DrawText(g, T.Name, nameFont, fade, new RectangleF(tx, Theme.SF(5), Math.Min(tw, nameW + Theme.SF(2)), Height / 2f - Theme.SF(3)), StringAlignment.Near, StringAlignment.Far);
            if (T.Group.Length > 0)
            {
                bool hid = T.Group == Template.HiddenGroup;
                var cf = Theme.F(10f, true);
                float cw = g.MeasureString(T.Group, cf).Width + Theme.SF(12);
                var chip = new RectangleF(tx + Math.Min(tw, nameW + Theme.SF(2)) + Theme.SF(6), Theme.SF(8), cw, Theme.SF(16));
                if (chip.Right < On.Left - Theme.SF(6))
                {
                    using (var pth = Theme.Round(chip, chip.Height / 2f))
                    using (var b = new SolidBrush(hid ? Theme.Track : Theme.Fade(Theme.Accent1, 0.18f))) g.FillPath(b, pth);
                    Theme.DrawText(g, T.Group, cf, hid ? Theme.Faint : Theme.Fade(Theme.Accent2, 0.9f), chip);
                }
            }
            string sub = tooBig ? "Too big for the search area. Crop it smaller" : T.Describe();
            Theme.DrawText(g, sub, Theme.F(11.5f), tooBig ? Theme.Danger1 : Theme.Muted,
                new RectangleF(tx, Height / 2f + Theme.SF(1), tw, Height / 2f - Theme.SF(4)), StringAlignment.Near, StringAlignment.Near);

            string[] icons = { "eye", "more" };
            for (int k = 0; k < 2; k++)
            {
                var ir = IconR(k);
                bool hz = zone == k && !Locked;
                if (hz) using (var b = new SolidBrush(Theme.TrackHover)) Theme.FillDot(g, b, ir);
                Color col = hz ? Theme.Text : Theme.Muted;
                Glyphs.Draw(g, icons[k], ir.X + ir.Width / 2f, ir.Y + ir.Height / 2f, Theme.SF(15), Theme.Fade(col, Alpha));
            }
        }
    }
}

namespace AC
{
    /// <summary>One macro step: number, action (click to change), its settings, and move/delete.</summary>
    class StepRow : SkControl, IListRow
    {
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
                case StepKind.FindAny: case StepKind.ReadNumber: i = 4; break;
                default: i = 3; break;
            }
            return Theme.Kinds[Math.Min(i, Theme.Kinds.Length - 1)];
        }

        public static readonly string[] KindNames = { "Press", "Hold", "Key down", "Key up", "Type", "Wait", "Click", "Move", "Scroll", "Drag", "Repeat", "Color", "Image", "If", "Counter", "Find any", "Run macro", "Set", "Read", "Window" };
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
            if (k == StepKind.Type || k == StepKind.SetVar || k == StepKind.ReadNumber || k == StepKind.WaitWindow)
            {
                text = new InputBox { BackColor = RowColors.Raised,
                    Placeholder = k == StepKind.SetVar ? "gold = gold + 10" : k == StepKind.ReadNumber ? "into" : k == StepKind.WaitWindow ? "Window title or app" : "Text to type" };
                text.Box.Font = Theme.F(12.5f);
                text.Box.MaxLength = k == StepKind.Type ? 500 : k == StepKind.ReadNumber ? Vars.MaxNameLength : 120;
                if (k == StepKind.SetVar) tip.SetToolTip(text.Box, "Math with variables: gold = gold + 10,  hp -= 5,  count++,  x = random(1, 6)");
                else if (k == StepKind.ReadNumber) tip.SetToolTip(text.Box, "The variable that gets the number (like hp). Use it in If (hp < 30), Set or Type ({hp}).");
                else if (k == StepKind.WaitWindow) tip.SetToolTip(text.Box, "Part of the window's title (Roblox) or its program name (RobloxPlayerBeta). The \u22ef menu lists open windows.");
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
                    case StepKind.WaitWindow: return 270;
                    case StepKind.Click: case StepKind.Drag: return 280;
                }
                return 220;
            }
        }
        /// <summary>The bottom edge of the row, under the controls: click to insert a step below.</summary>
        RectangleF InsertStrip { get { return new RectangleF(Theme.SF(38), Height - Theme.SF(7), ControlsEnd - Theme.SF(38), Theme.SF(7)); } }
        bool NoteFits { get { return noteW > 0 && ControlsEnd - noteW - Theme.SF(4) >= Theme.SF(MinEnd); } }
        /// <summary>The note, as a tag after the details (click to edit).</summary>
        RectangleF NoteTag { get { return NoteFits ? new RectangleF(ControlsEnd - noteW, Mid(Theme.SF(22)), noteW, Theme.SF(22)) : RectangleF.Empty; } }
        /// <summary>Top of the controls: below the note line when the list shows notes.</summary>
        float Top0 { get { return band ? Theme.SF(15) : 0f; } }
        /// <summary>A full-height strip of the controls area (for labels between controls).</summary>
        RectangleF Strip(float x, float w) { return new RectangleF(x, Top0, w, Height - Top0); }
        float Mid(float h) { return Top0 + (Height - Top0 - h) / 2f; }
        float PillY { get { return Mid(Theme.SF(28)); } }
        RectangleF Badge { get { return new RectangleF(Theme.SF(8), Mid(Theme.SF(24)), Theme.SF(24), Theme.SF(24)); } }
        RectangleF KindPill { get { return new RectangleF(Theme.SF(38), PillY, Theme.SF(72), Theme.SF(28)); } }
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
                        return new RectangleF(Theme.SF(116), PillY, Theme.SF(62), Theme.SF(28));
                    case StepKind.WaitColor:
                        return new RectangleF(Theme.SF(242), PillY, DetailsEnd - Theme.SF(242), Theme.SF(28));
                    case StepKind.WaitImage: case StepKind.FindAny:
                        return new RectangleF(Theme.SF(230), PillY, DetailsEnd - Theme.SF(230), Theme.SF(28));
                    case StepKind.RunMacro:
                        return new RectangleF(Theme.SF(116), PillY, DetailsEnd - Theme.SF(116), Theme.SF(28));
                    case StepKind.ReadNumber:
                        return new RectangleF(Theme.SF(212), PillY, Theme.SF(46), Theme.SF(28));
                    case StepKind.WaitWindow:
                        return new RectangleF(Theme.SF(116), PillY, Theme.SF(92), Theme.SF(28));
                    case StepKind.If:
                        return new RectangleF(Theme.SF(116), PillY, Theme.SF(58), Theme.SF(28));
                    case StepKind.Counter:
                        return new RectangleF(Theme.SF(204), PillY, Theme.SF(56), Theme.SF(28));
                }
                return RectangleF.Empty;
            }
        }

        /// <summary>The picture used by Wait for image / If image.</summary>
        RectangleF ImagePill
        {
            get
            {
                if (S.Kind == StepKind.WaitImage || S.Kind == StepKind.FindAny) return new RectangleF(Theme.SF(116), PillY, Theme.SF(110), Theme.SF(28));
                if (S.Kind == StepKind.If && S.Button < 2) return new RectangleF(Theme.SF(178), PillY, Theme.SF(70), Theme.SF(28));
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
                        return new RectangleF(Theme.SF(184), PillY, DetailsEnd - Theme.SF(184), Theme.SF(28));
                    case StepKind.Move:
                        return new RectangleF(Theme.SF(116), PillY, Math.Min(Theme.SF(170), DetailsEnd - Theme.SF(116)), Theme.SF(28));
                    case StepKind.WaitColor:
                        return new RectangleF(Theme.SF(116), PillY, Theme.SF(120), Theme.SF(28));
                    case StepKind.If:
                        if (S.Button == 2 || S.Button == 3) return new RectangleF(Theme.SF(178), PillY, Theme.SF(70), Theme.SF(28));
                        break;
                    case StepKind.ReadNumber:
                        return new RectangleF(Theme.SF(116), PillY, Theme.SF(92), Theme.SF(28));
                }
                return RectangleF.Empty;
            }
        }

        /// <summary>If "Math": the condition, like "hp &lt; 30" (click to edit).</summary>
        RectangleF CondPill { get { return S.IsMathIf ? new RectangleF(Theme.SF(178), PillY, Theme.SF(70), Theme.SF(28)) : RectangleF.Empty; } }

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
            int h = Theme.S(28), y = (int)Mid(h), x = Theme.S(116);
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
                    if (num2 != null) num2.SetBounds(Theme.S(218), y, Theme.S(84), h);
                    break;
                case StepKind.If:
                    if (num != null) num.SetBounds(Theme.S(264), y, Math.Max(Theme.S(58), end - Theme.S(264)), h);
                    break;
                case StepKind.Scroll:
                    if (num != null) num.SetBounds(Theme.S(184), y, Theme.S(100), h);
                    break;
                case StepKind.Counter:
                    if (num != null) num.SetBounds(Theme.S(116), y, Theme.S(84), h);
                    if (num2 != null) num2.SetBounds(Theme.S(264), y, Math.Max(Theme.S(58), end - Theme.S(264)), h);
                    break;
                case StepKind.Repeat:
                    if (num != null) num.SetBounds(Theme.S(152), y, Theme.S(80), h);
                    if (num2 != null) num2.SetBounds(Theme.S(252), y, Math.Min(Theme.S(90), end - Theme.S(252)), h);
                    break;
                case StepKind.Type: case StepKind.SetVar:
                    if (text != null) text.SetBounds(x, y, Math.Max(Theme.S(60), end - x), h);
                    break;
                case StepKind.ReadNumber:
                    if (text != null) text.SetBounds(Theme.S(262), y, Math.Max(Theme.S(50), end - Theme.S(262)), h);
                    break;
                case StepKind.WaitWindow:
                    if (text != null) text.SetBounds(Theme.S(214), y, Math.Max(Theme.S(50), end - Theme.S(214)), h);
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

        bool ZoneOn(int z) { return z >= 0; }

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
                else if (z == 7 && S.Kind == StepKind.FindAny) t = "Its pictures, and the step each one goes to";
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
                case StepKind.Click: return S.At ? S.X + ", " + S.Y : "Where the mouse is";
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
                if (active) using (var pen = new Pen(Theme.Accent2, Theme.SF(1.5f))) g.DrawPath(pen, path);
            }
            DrawSelected(g);

            var bd = Badge;
            if (active) using (var b = Theme.Grad(bd, false)) Theme.FillDot(g, b, bd);
            else using (var b = new SolidBrush(Theme.Track)) Theme.FillDot(g, b, bd);
            Theme.DrawText(g, (Index + 1).ToString(), Theme.F(Index >= 99 ? 9.5f : 11.5f, true), active ? Color.White : S.Off ? Theme.Faint : Theme.Text, bd);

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
                Theme.DrawText(g, "\u2192", Theme.F(12f, true), Theme.Muted, Strip(Theme.SF(249), Theme.SF(14)));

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
                    Theme.DrawText(g, "Needs steps above it", Theme.F(11.5f), Theme.Faint, Strip(Theme.SF(116), DetailsEnd - Theme.SF(116)), StringAlignment.Near);
                else
                {
                    Theme.DrawText(g, "from", Theme.F(11.5f), Theme.Muted, Strip(Theme.SF(116), Theme.SF(36)), StringAlignment.Near);
                    Theme.DrawText(g, "×", Theme.F(13f, true), Theme.Muted, Strip(Theme.SF(234), Theme.SF(16)));
                }
            }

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
                if (k == 0) DrawOnSwitch(g, ir, en);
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
