using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AC
{
    /// <summary>Notification-area icon with a dark menu: open, start/stop, load a session, exit.</summary>
    sealed class Tray : IDisposable
    {
        readonly NotifyIcon ni = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        Icon idleIcon, runIcon;
        ToolStripMenuItem miOpen, miToggle, miMacros, miSessions, miExit;
        bool shownRunning;
        string lastText = "";

        public event Action OpenRequested, ToggleRequested, ExitRequested;
        public event Action<SessionInfo> SessionRequested;
        /// <summary>A macro picked under "Play macro" (its slot number, from 0).</summary>
        public event Action<int> MacroRequested;
        /// <summary>The macros to list: slot, name, hotkey text ("" = none). Starred ones first.</summary>
        public Func<List<Tuple<int, string, string>>> Macros = () => new List<Tuple<int, string, string>>();
        public Func<bool> IsRunning = () => false;
        public Func<string> StartKey = () => "F6";
        public event Action BalloonClicked;

        public Tray()
        {
            ni.BalloonTipClicked += (s, e) => { var h = BalloonClicked; if (h != null) h(); };
            ni.Text = AppInfo.Name;
            ni.ContextMenuStrip = menu;
            ni.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Fire(OpenRequested); };
            // the menu is made the first time it opens (an empty one is cancelled by default)
            ni.MouseDown += (s, e) => { if (e.Button == MouseButtons.Right) BuildMenu(); };
            menu.Opening += (s, e) => { BuildMenu(); RefreshMenu(); e.Cancel = false; };
        }

        /// <summary>Puts the icon in the notification area (once the window is up, so it opens sooner).</summary>
        public void Show()
        {
            if (ni.Visible) return;
            idleIcon = MakeIcon(false);
            ni.Icon = idleIcon;
            ni.Visible = true;
        }

        Icon RunIcon { get { return runIcon ?? (runIcon = MakeIcon(true)); } }

        void BuildMenu()
        {
            if (miOpen != null) return;
            menu.Renderer = new DarkRenderer();
            menu.ShowImageMargin = false;
            menu.Font = Theme.F(13f);
            miOpen = new ToolStripMenuItem("Open " + AppInfo.Name) { Font = Theme.F(13f, true) };
            miToggle = new ToolStripMenuItem("Start  (F6)");
            miMacros = new ToolStripMenuItem("Play macro");
            miSessions = new ToolStripMenuItem("Load session");
            miExit = new ToolStripMenuItem("Exit");
            miSessions.DropDown.Renderer = menu.Renderer;
            ((ToolStripDropDownMenu)miSessions.DropDown).ShowImageMargin = false;
            miMacros.DropDown.Renderer = menu.Renderer;
            ((ToolStripDropDownMenu)miMacros.DropDown).ShowImageMargin = false;
            menu.Items.AddRange(new ToolStripItem[] { miOpen, miToggle, new ToolStripSeparator(), miMacros, miSessions, new ToolStripSeparator(), miExit });
            foreach (ToolStripItem it in menu.Items) it.Padding = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(3));

            miOpen.Click += (s, e) => Fire(OpenRequested);
            miToggle.Click += (s, e) => Fire(ToggleRequested);
            miExit.Click += (s, e) => Fire(ExitRequested);
        }

        static void Fire(Action a) { if (a != null) a(); }

        /// <summary>Takes out the lines of a part of the menu and frees them (they're made again each time it opens).</summary>
        static void Empty(ToolStripMenuItem part)
        {
            var old = new ToolStripItem[part.DropDownItems.Count];
            part.DropDownItems.CopyTo(old, 0);
            part.DropDownItems.Clear();
            foreach (var it in old) it.Dispose();
        }

        void RefreshMenu()
        {
            bool run = IsRunning();
            miToggle.Text = (run ? "Stop  (" : "Start  (") + StartKey() + ")";
            miSessions.Enabled = !run;
            miMacros.Enabled = !run;
            Empty(miMacros);
            var macros = Macros();
            if (macros.Count == 0)
                miMacros.DropDownItems.Add(new ToolStripMenuItem("No macros yet") { Enabled = false });
            foreach (var mc in macros)
            {
                int slot = mc.Item1;
                var it = new ToolStripMenuItem(mc.Item2 + (mc.Item3.Length > 0 ? "   (" + mc.Item3 + ")" : ""));
                it.Padding = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(3));
                it.Click += (s, e) => { var h = MacroRequested; if (h != null) h(slot); };
                miMacros.DropDownItems.Add(it);
            }
            Empty(miSessions);
            List<SessionInfo> list = Settings.ListSessions();
            if (list.Count == 0)
                miSessions.DropDownItems.Add(new ToolStripMenuItem("No saved sessions") { Enabled = false });
            foreach (var si in list)
            {
                var info = si;
                var it = new ToolStripMenuItem(si.Name);
                it.Padding = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(3));
                it.Click += (s, e) => { var h = SessionRequested; if (h != null) h(info); };
                miSessions.DropDownItems.Add(it);
            }
        }

        /// <summary>Redraws the tray icon in the current icon colors.</summary>
        public void RefreshIcon()
        {
            if (!ni.Visible) return;   // not shown yet: Show draws it in the right colors
            Icon oldIdle = idleIcon, oldRun = runIcon;
            idleIcon = MakeIcon(false);
            runIcon = null;   // made when it's needed
            ni.Icon = shownRunning ? RunIcon : idleIcon;
            Free(oldIdle);
            Free(oldRun);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        /// <summary>Icons made with GetHicon own a handle that Dispose doesn't free.</summary>
        static void Free(Icon i)
        {
            if (i == null) return;
            IntPtr h = i.Handle;
            i.Dispose();
            try { DestroyIcon(h); } catch { }
        }

        public void SetState(bool running, string tooltip)
        {
            if (running != shownRunning) { Show(); ni.Icon = running ? RunIcon : idleIcon; shownRunning = running; }
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            if (tooltip != lastText) { ni.Text = tooltip; lastText = tooltip; }
        }

        public void Balloon(string title, string text)
        {
            Show();
            try { ni.ShowBalloonTip(4000, title, text, ToolTipIcon.Info); } catch { }
        }

        static Icon MakeIcon(bool running)
        {
            int sz = Math.Max(16, SystemInformation.SmallIconSize.Width);
            using (var bmp = Theme.AppBitmap(sz))
            {
                if (running)
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        float d = sz * 0.5f;
                        using (var b = new SolidBrush(Theme.Bg)) g.FillEllipse(b, sz - d - 0.5f, sz - d - 0.5f, d + 0.5f, d + 0.5f);
                        using (var b = new SolidBrush(Theme.Good)) g.FillEllipse(b, sz - d + sz * 0.07f, sz - d + sz * 0.07f, d - sz * 0.14f, d - sz * 0.14f);
                    }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        public void Dispose()
        {
            ni.Visible = false;
            ni.Dispose();
            menu.Dispose();
        }

        class DarkColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Color.Transparent; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuBorder { get { return Theme.CardBorder; } }
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color SeparatorDark { get { return Theme.CardBorder; } }
            public override Color SeparatorLight { get { return Theme.Card; } }
        }

        /// <summary>Themed menus: rounded window, accent-tinted highlight with a glowing side bar.</summary>
        public class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

            protected override void Initialize(ToolStrip ts)
            {
                base.Initialize(ts);
                ts.BackColor = Theme.Card;
                ts.ForeColor = Theme.Text;
                var dd = ts as ToolStripDropDown;
                if (dd != null)
                {
                    dd.Padding = new Padding(Theme.S(4), Theme.S(6), Theme.S(4), Theme.S(6));
                    dd.Opened += (s, e) => { try { Native.RoundCorners(dd.Handle); } catch { } };
                }
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var b = new SolidBrush(Theme.Card)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, r.Width), Math.Max(2, r.Height)),
                    Theme.Mix(Theme.CardBorder, Theme.Accent1, 0.5f), Theme.CardBorder, 70f))
                using (var pen = new Pen(lg, 1f))
                    e.Graphics.DrawRectangle(pen, r);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var g = e.Graphics;
                Theme.Hi(g);
                // square and edge to edge: a clickable region has no rounded corners, and the whole row is the target
                var r = new RectangleF(0, 0, e.Item.Width, e.Item.Height);
                using (var p = Theme.Round(r, 0))
                {
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Fade(Theme.Accent1, 0.30f), Theme.Fade(Theme.Accent2, 0.14f), 0f))
                        g.FillPath(b, p);
                }
                var bar = new RectangleF(r.X + Theme.SF(4), r.Y + r.Height * 0.25f, Theme.SF(3), r.Height * 0.5f);
                using (var p = Theme.Round(bar, 0))
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), Theme.Accent1, Theme.Accent2, 90f))
                    g.FillPath(b, p);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var pen = new Pen(Theme.CardBorder, 1f))
                    e.Graphics.DrawLine(pen, Theme.S(10), y, e.Item.Width - Theme.S(10), y);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = !e.Item.Enabled ? Theme.Faint : e.Item.Selected ? Theme.Text : Theme.Mix(Theme.Text, Theme.Muted, 0.15f);
                var r = e.TextRectangle;
                r.X += Theme.S(6);
                e.TextRectangle = r;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = Theme.Muted;
                base.OnRenderArrow(e);
            }
        }
    }

    /// <summary>"Start with Windows" via the per-user Run key (starts hidden in the tray).</summary>
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "Autoclicker";

        public static bool IsEnabled
        {
            get
            {
                if (StoreApp.IsStore) return StoreTaskOn;
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
                catch { return false; }
            }
        }

        /// <summary>Id of the startup task in the Store package's manifest (store/AppxManifest.xml).</summary>
        const string StoreTaskId = "AutoclickerStartup";

        /// <summary>
        /// The Store copy starts with Windows through its package's startup task, which only the person can turn on
        /// (Settings > Apps > Startup). Windows keeps its state here: 2 = on, 4 = on by policy, anything else = off.
        /// </summary>
        static bool StoreTaskOn
        {
            get
            {
                try
                {
                    string key = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\"
                        + StoreApp.FamilyName + "\\" + StoreTaskId;
                    using (var k = Registry.CurrentUser.OpenSubKey(key))
                    {
                        object v = k == null ? null : k.GetValue("State");
                        return v is int && ((int)v == 2 || (int)v == 4);
                    }
                }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
            if (StoreApp.IsStore)
            {
                if (on != StoreTaskOn) StoreApp.OpenStartupSettings();   // only Windows can switch a Store app's startup task
                return;
            }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(Name, "\"" + Application.ExecutablePath + "\" --background");
                    else if (k.GetValue(Name) != null) k.DeleteValue(Name, false);
                }
            }
            catch { }
        }
    }
}
