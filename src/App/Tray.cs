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
        readonly Icon idleIcon, runIcon;
        readonly ToolStripMenuItem miOpen, miToggle, miSessions, miExit;
        bool shownRunning;
        string lastText = "";

        public event Action OpenRequested, ToggleRequested, ExitRequested;
        public event Action<SessionInfo> SessionRequested;
        public Func<bool> IsRunning = () => false;
        public Func<string> StartKey = () => "F6";
        public event Action BalloonClicked;

        public Tray()
        {
            idleIcon = MakeIcon(false);
            runIcon = MakeIcon(true);

            ni.BalloonTipClicked += (s, e) => { var h = BalloonClicked; if (h != null) h(); };
            menu.Renderer = new DarkRenderer();
            menu.ShowImageMargin = false;
            menu.Font = Theme.F(13f);
            miOpen = new ToolStripMenuItem("Open Autoclicker") { Font = Theme.F(13f, true) };
            miToggle = new ToolStripMenuItem("Start  (F6)");
            miSessions = new ToolStripMenuItem("Load session");
            miExit = new ToolStripMenuItem("Exit");
            miSessions.DropDown.Renderer = menu.Renderer;
            ((ToolStripDropDownMenu)miSessions.DropDown).ShowImageMargin = false;
            menu.Items.AddRange(new ToolStripItem[] { miOpen, miToggle, new ToolStripSeparator(), miSessions, new ToolStripSeparator(), miExit });
            foreach (ToolStripItem it in menu.Items) it.Padding = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(3));

            miOpen.Click += (s, e) => Fire(OpenRequested);
            miToggle.Click += (s, e) => Fire(ToggleRequested);
            miExit.Click += (s, e) => Fire(ExitRequested);
            menu.Opening += (s, e) => RefreshMenu();

            ni.Icon = idleIcon;
            ni.Text = "Autoclicker";
            ni.ContextMenuStrip = menu;
            ni.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Fire(OpenRequested); };
            ni.Visible = true;
        }

        static void Fire(Action a) { if (a != null) a(); }

        void RefreshMenu()
        {
            bool run = IsRunning();
            miToggle.Text = (run ? "Stop  (" : "Start  (") + StartKey() + ")";
            miSessions.Enabled = !run;
            miSessions.DropDownItems.Clear();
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

        public void SetState(bool running, string tooltip)
        {
            if (running != shownRunning) { ni.Icon = running ? runIcon : idleIcon; shownRunning = running; }
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            if (tooltip != lastText) { ni.Text = tooltip; lastText = tooltip; }
        }

        public void Balloon(string title, string text)
        {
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
            static readonly Color Hi = Color.FromArgb(44, 47, 62);
            public override Color MenuItemSelected { get { return Hi; } }
            public override Color MenuItemBorder { get { return Hi; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hi; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hi; } }
            public override Color MenuItemPressedGradientBegin { get { return Hi; } }
            public override Color MenuItemPressedGradientEnd { get { return Hi; } }
            public override Color MenuBorder { get { return Theme.CardBorder; } }
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color SeparatorDark { get { return Theme.CardBorder; } }
            public override Color SeparatorLight { get { return Theme.Card; } }
        }

        public class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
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
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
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
