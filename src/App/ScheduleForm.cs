using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Pick when a session starts by itself: a time, and which days.</summary>
    class ScheduleForm : Form
    {
        readonly InputBox time;
        readonly Segmented days;
        readonly ToggleSwitch on;
        readonly TextLabel err;
        public bool On { get { return on.Checked; } }
        public string At { get; private set; }
        public int Days { get { return days.SelectedIndex; } }
        public bool Removed { get; private set; }
        const int W = 400, H = 304;

        public ScheduleForm(string session, bool isOn, string at, int dayMode)
        {
            Text = "Schedule";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Start \"" + session + "\" by itself", Align = StringAlignment.Near }, 24, 20, W - 48, 26);
            Put(new TextLabel { Text = "At (time)" }, 24, 62, 110, 34);
            time = Put(new InputBox { Placeholder = "03:00" }, 140, 62, 120, 34);
            time.BackColor = Theme.Card;
            time.Box.TextAlign = HorizontalAlignment.Center;
            time.Box.Text = string.IsNullOrEmpty(at) ? "" : at;
            on = Put(new ToggleSwitch(), W - 24 - 44, 67, 44, 24);
            on.Checked = string.IsNullOrEmpty(at) || isOn;
            on.AccessibleName = "Schedule on";
            Put(new TextLabel { Text = "Days" }, 24, 108, 110, 34);
            days = Put(new Segmented("Every day", "Weekdays", "Weekends") { FontPx = 11.5f }, 140, 108, W - 164, 34);
            days.SelectedIndex = Math.Max(0, Math.Min(2, dayMode));
            Put(new TextLabel
            {
                Text = "It loads the session and presses Start for you. Autoclicker must be open then (the tray is fine). "
                     + "Turn on Settings > Start with Windows so it's always ready. Use the session's timer to make it stop.",
                TextFont = Theme.F(11.5f), Color = Theme.Faint, Wrap = true, VAlign = StringAlignment.Near
            }, 24, 154, W - 48, 64);
            err = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Danger1 }, 24, 218, W - 48, 22);

            var remove = Put(new PillButton { Text = "Remove", FontPx = 13f }, 24, H - 52, 96, 36);
            var cancel = Put(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 200, H - 52, 96, 36);
            var ok = Put(new PillButton { Text = "Save", Primary = true, FontPx = 13f }, W - 24 - 96, H - 52, 96, 36);
            remove.Visible = !string.IsNullOrEmpty(at);
            remove.Pressed += (s, e) => { Removed = true; DialogResult = DialogResult.OK; Close(); };
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            ok.Pressed += (s, e) => Save();
            time.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Save(); } };
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return; }
            base.OnKeyDown(e);
        }

        void Save()
        {
            string t = Clean(time.Box.Text);
            if (t == null) { err.Text = "Type a time like 03:00 or 18:30"; err.Invalidate(); return; }
            At = t;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>"3", "3:5", "0300", "18.30" -> "03:00", "03:05", "03:00", "18:30". Null if it isn't a time.</summary>
        public static string Clean(string s)
        {
            s = (s ?? "").Trim().Replace('.', ':').Replace('h', ':').Replace('H', ':');
            if (s.EndsWith(":")) s += "00";
            if (s.Length == 4 && !s.Contains(":")) s = s.Substring(0, 2) + ":" + s.Substring(2);
            if (s.Length <= 2 && !s.Contains(":")) s += ":00";
            var p = s.Split(':');
            int h, m;
            if (p.Length != 2 || !int.TryParse(p[0], out h) || !int.TryParse(p[1], out m) || h < 0 || h > 23 || m < 0 || m > 59) return null;
            return h.ToString("00", CultureInfo.InvariantCulture) + ":" + m.ToString("00", CultureInfo.InvariantCulture);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            if (c.BackColor != Theme.Card) c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); time.Box.Focus(); time.Box.SelectAll(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>True if the schedule is due on this day.</summary>
        public static bool DayMatches(int days, DayOfWeek d)
        {
            bool weekend = d == DayOfWeek.Saturday || d == DayOfWeek.Sunday;
            return days == 0 || (days == 1 && !weekend) || (days == 2 && weekend);
        }

        public static string Describe(bool on, string at, int days)
        {
            if (string.IsNullOrEmpty(at)) return "";
            return (on ? "" : "Off: ") + at + " " + (days == 1 ? "weekdays" : days == 2 ? "weekends" : "daily");
        }
    }
}
