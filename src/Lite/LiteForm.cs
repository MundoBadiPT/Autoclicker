using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AC.Lite
{
    /// <summary>The whole app: one small window. Four questions, one big button.</summary>
    sealed class LiteForm : Form
    {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr module, IntPtr id, uint type, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static readonly string[] Units = { "second", "minute", "hour" };

        readonly LiteSettings cfg = LiteSettings.Load();
        readonly ChoiceRow per = new ChoiceRow("Per", Units);
        readonly NumberBox count = new NumberBox("How many clicks");
        readonly ChoiceRow button = new ChoiceRow("Mouse button", "Left", "Right", "Middle", "Double");
        readonly ChoiceRow where = new ChoiceRow("Where", "At my mouse", "On one spot");
        readonly ChoiceRow until = new ChoiceRow("Stop by itself", "Never", "After clicks:");
        readonly NumberBox limit = new NumberBox("Stop after this many clicks") { Max = LiteSettings.MaxClicks };
        readonly GoButton go = new GoButton();
        readonly FlatBtn key = new FlatBtn("") { AsLink = true, Align = ContentAlignment.MiddleLeft };
        readonly Switch onTop = new Switch("Stay on top");
        readonly Label[] heads = { Head("Speed"), Head("Click"), Head("Where"), Head("Stop by itself") };
        readonly Label speedHint = Hint(), spotHint = Hint(), status = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
        readonly Timer watch = new Timer { Interval = 100 };   // only while it clicks

        LiteRun run;
        HotKey hotKey;
        bool asking;               // waiting for you to press the new key
        Font font, small, big;

        static Label Head(string t) { return new Label { Text = t, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft }; }
        static Label Hint() { return new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleRight }; }

        public LiteForm()
        {
            Text = LiteInfo.Name;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;

            count.Max = LiteSettings.MaxCount[cfg.Per];
            count.Value = cfg.Count;
            per.Index = cfg.Per;
            button.Index = cfg.Button;
            where.Index = cfg.Spot ? 1 : 0;
            until.Index = cfg.Limit ? 1 : 0;
            limit.Value = cfg.LimitClicks;
            onTop.Checked = TopMost = cfg.OnTop;

            count.Changed += () => { cfg.Count = count.Value; ShowState(); };
            per.Picked += () => { cfg.Per = per.Index; count.Max = LiteSettings.MaxCount[cfg.Per]; cfg.Count = count.Value; ShowState(); };
            button.Picked += () => cfg.Button = button.Index;
            where.Picked += () => { if (where.Index == 1) BeginInvoke(new Action(PickSpot)); else { cfg.Spot = false; ShowState(); } };
            where.PickedAgain += () => { if (where.Index == 1) PickSpot(); };
            until.Picked += () => { cfg.Limit = until.Index == 1; ShowState(); };
            limit.Changed += () => cfg.LimitClicks = limit.Value;
            onTop.CheckedChanged += (s, e) => cfg.OnTop = TopMost = onTop.Checked;
            go.Click += (s, e) => Toggle();
            key.Click += (s, e) => { if (asking) EndAsk(cfg.Key); else Ask(); };
            key.LostFocus += (s, e) => { if (asking) EndAsk(cfg.Key); };
            watch.Tick += (s, e) => ShowRun();

            // in the order Tab goes
            Controls.AddRange(new Control[] { heads[0], speedHint, count, per, heads[1], button, heads[2], spotHint, where, heads[3], until, limit, go, status, key, onTop });
            ActiveControl = go;
        }

        // ---------- the look

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            StartPosition = FormStartPosition.Manual;
            float dpi = 96;
            try { dpi = GetDpiForWindow(Handle); } catch { using (var g = CreateGraphics()) dpi = g.DpiX; }   // before Windows 10
            Arrange(dpi / 96);
            var at = new Rectangle(cfg.X, cfg.Y, Width, Height);
            bool seen = false;
            foreach (var s in Screen.AllScreens) if (s.WorkingArea.Contains(at)) seen = true;
            if (seen) Location = at.Location;
            else
            {
                var a = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(a.X + (a.Width - Width) / 2, a.Y + (a.Height - Height) / 2);
            }
            UseKey(cfg.Key);
        }

        void Arrange(float scale)
        {
            Look.Pick();
            // new fonts only for a new size: a control keeps its font when the new one is equal, so the old one must stay alive
            Font[] old = { };
            if (font == null || Look.Scale != Math.Max(1, scale))
            {
                old = new[] { font, small, big };
                Look.Scale = Math.Max(1, scale);
                font = Look.Font(13.5f); small = Look.Font(12); big = Look.Font(21, true);
            }
            SuspendLayout();
            BackColor = Look.Bg;
            ForeColor = Look.Text;
            Font = font;
            Func<float, int> S = Look.S;
            int x = S(20), w = S(320), row = S(38);
            ClientSize = new Size(x * 2 + w, S(436));

            int[] top = { S(14), S(88), S(162), S(236) };
            for (int i = 0; i < 4; i++) { heads[i].SetBounds(x, top[i], i == 3 ? w : S(80), S(24)); heads[i].ForeColor = Look.Muted; }
            speedHint.SetBounds(x + S(80), top[0], w - S(80), S(24));
            spotHint.SetBounds(x + S(80), top[2], w - S(80), S(24));
            speedHint.ForeColor = spotHint.ForeColor = Look.Muted;
            speedHint.Font = spotHint.Font = status.Font = small;
            int num = S(122), gap = S(8);
            foreach (var n in new[] { count, limit }) n.Restyle(font, Font);
            count.Place(x, top[0] + S(26), num, row);
            per.Place(x + num + gap, top[0] + S(26), w - num - gap, row);
            button.Place(x, top[1] + S(26), w, row);
            where.Place(x, top[2] + S(26), w, row);
            until.Place(x, top[3] + S(26), w - num - gap, row);
            limit.Place(x + w - num, top[3] + S(26), num, row);
            go.Font = big; go.SubFont = small;
            go.SetBounds(x, S(316), w, S(62));
            status.SetBounds(x, S(380), w, S(22));
            key.SetBounds(x - S(6), S(402), S(190), S(26));
            onTop.SetBounds(x + w - S(126), S(402), S(126), S(26));
            foreach (var f in new Control[] { key, onTop }) f.Font = small;
            ResumeLayout();
            foreach (var f in old) if (f != null) f.Dispose();

            int dark = Look.Light ? 0 : 1;
            try { if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref dark, 4); } catch { }
            // the exe's own icon at the exact sizes Windows wants
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    int px = i == 0 ? S(16) : S(32);
                    IntPtr icon = LoadImage(GetModuleHandle(null), (IntPtr)1, 1, px, px, 0);
                    if (icon == IntPtr.Zero) continue;
                    IntPtr was = icons[i];
                    icons[i] = icon;
                    if (i == 1) Icon = Icon.FromHandle(icon);
                    if (was != IntPtr.Zero) DestroyIcon(was);   // each time Windows goes light or dark they're made again
                }
                if (icons[0] != IntPtr.Zero) SendMessage(Handle, 0x80 /* WM_SETICON */, IntPtr.Zero, icons[0]);
            }
            catch { }
            ShowState();
            Invalidate(true);
        }
        readonly IntPtr[] icons = new IntPtr[2];   // small, big

        /// <summary>The texts that say what your picks mean.</summary>
        void ShowState()
        {
            bool on = run != null;
            speedHint.Text = (cfg.Count == 1 ? "1 click" : cfg.Count.ToString("N0") + " clicks") + " every " + Units[cfg.Per];
            spotHint.Text = cfg.Spot ? cfg.SpotX + ", " + cfg.SpotY + "  (click again to change)" : "";
            foreach (Control c in new Control[] { count, per, button, where, until, key }) c.Enabled = !on;
            limit.Enabled = !on && cfg.Limit;
            go.Running = on;
            go.Text = on ? "Stop" : "Start";
            go.Sub = "or press " + HotKey.Name(cfg.Key);
            go.Invalidate();
            key.Text = asking ? "Press the new key..." : "Key: " + HotKey.Name(cfg.Key) + "  (change)";
        }

        void Say(string text) { if (status.Text != text) { status.Text = text; status.ForeColor = Look.Muted; } }

        // ---------- clicking

        void Toggle()
        {
            if (run != null) { Finish(run, true); return; }
            if (asking) EndAsk(cfg.Key);
            Point? spot = null;
            if (cfg.Spot) spot = new Point(cfg.SpotX, cfg.SpotY);
            run = new LiteRun(cfg.Button, spot, cfg.Interval, cfg.Limit ? cfg.LimitClicks : 0, r =>
            {
                try { BeginInvoke(new Action(() => Finish(r, false))); } catch { }   // the window is closing
            });
            ShowState();
            go.Focus();
            run.Start();
            watch.Start();
            ShowRun();
        }

        void Finish(LiteRun r, bool byYou)
        {
            if (run != r) return;   // already handled
            run = null;
            watch.Stop();
            r.Stop();
            ShowState();
            Say(r.Error != null ? "It stopped: " + r.Error.Message
                : (r.ReachedMax ? "Done: " : "Stopped after ") + Count(r.Clicks));
        }

        static string Count(long n) { return n == 1 ? "1 click" : n.ToString("N0") + " clicks"; }

        void ShowRun()
        {
            var r = run;
            if (r == null) return;
            if (r.Waiting) Say(cfg.Spot ? "This window covers the spot. Move it away." : "Move your mouse to where it should click");
            else Say(Count(r.Clicks));
        }

        // ---------- the spot

        void PickSpot()
        {
            if (run != null) return;
            bool had = cfg.Spot;
            using (var p = new SpotPicker())
            {
                Hide();
                bool ok = p.ShowDialog() == DialogResult.OK;
                Show();
                Activate();
                var at = p.Spot;
                if (ok) { cfg.Spot = true; cfg.SpotX = at.X; cfg.SpotY = at.Y; }
                else if (!had) where.Index = 0;
            }
            ShowState();
        }

        // ---------- the key

        void UseKey(int vk)
        {
            if (hotKey != null) hotKey.Dispose();
            cfg.Key = vk;
            hotKey = new HotKey(Handle, vk, Toggle);
            ShowState();
            Say(hotKey.Shared ? "Another app uses " + HotKey.Name(vk) + " too. Better pick another key." : "Ready");
        }

        void Ask()
        {
            asking = true;
            if (hotKey != null) { hotKey.Dispose(); hotKey = null; }   // so you can press the same one again
            ShowState();
            Say("For example F8, Insert or Num 0. Esc cancels.");
        }

        void EndAsk(int vk)
        {
            asking = false;
            UseKey(vk);
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (!asking || (m.Msg != 0x100 && m.Msg != 0x104)) return base.ProcessCmdKey(ref m, k);
            int vk = (int)(k & Keys.KeyCode);
            if (vk == (int)Keys.Escape) EndAsk(cfg.Key);
            else if (HotKey.Allowed(vk)) EndAsk(vk);
            else if (vk == 0x7B) Say("Windows keeps F12 for itself. Try F8.");
            else if (vk != (int)Keys.ShiftKey && vk != (int)Keys.ControlKey && vk != (int)Keys.Menu) Say("You need that key for typing. Try F8 or Insert.");
            return true;
        }

        // ---------- the window

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == HotKey.Message) { if (hotKey != null) hotKey.OnMessage(); return; }
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 /* WM_DPICHANGED: moved to a screen with another scale */)
            {
                Arrange((m.WParam.ToInt32() & 0xFFFF) / 96f);
                Location = new Point(Marshal.ReadInt32(m.LParam), Marshal.ReadInt32(m.LParam, 4));
            }
            else if (m.Msg == 0x001A /* WM_SETTINGCHANGE */ && m.LParam != IntPtr.Zero && Marshal.PtrToStringAuto(m.LParam) == "ImmersiveColorSet")
                Arrange(Look.Scale);   // Windows went light or dark
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (run != null) Finish(run, true);
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            cfg.X = b.X; cfg.Y = b.Y;
            cfg.Save();
            if (hotKey != null) { hotKey.Dispose(); hotKey = null; }
            base.OnFormClosing(e);
        }
    }
}
