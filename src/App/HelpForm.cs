using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A small scrollable tutorial: what each part of the window does.</summary>
    class HelpForm : Form
    {
        const int W = 540, H = 560;
        readonly Bitmap icon;

        struct Sec { public string Glyph, Title; public string[] Lines; }
        static readonly Sec[] Sections =
        {
            new Sec { Glyph = "eye", Title = "Stay safe", Lines = new[] {
                "Emergency stop: push the mouse into the top-left corner of your main screen.",
                "Online games can ban autoclickers. Check each game's rules first.",
                "For Roblox, stay at 20 clicks per second or less. Recommended (Speed card) has presets." } },
            new Sec { Glyph = "target", Title = "The big round button", Lines = new[] {
                "Starts and stops. Press it, or F6 from anywhere, even inside a game.",
                "It counts down first so your first click doesn't land on this window." } },
            new Sec { Glyph = "keyboard", Title = "Hotkeys (left side)", Lines = new[] {
                "F6 start / stop, F9 pause / resume, F7 set the fixed spot, F8 add a point.",
                "They work even while your game is the active window.",
                "In the app: Ctrl+1 to Ctrl+7 switch tabs, Ctrl+S saves, Ctrl+F searches settings, F1 opens this.",
                "Tab moves between buttons, Enter or Space presses them, arrows change a choice." } },
            new Sec { Glyph = "crosshair", Title = "Click tab", Lines = new[] {
                "Pick what to do: Follow mouse, Fixed spot, Sequence, Find image, or Macro.",
                "Set speed, mouse button, double-click, hold, a timer, and Humanize for random timing.",
                "Spots pins your click spots on screen. Dry run shows them in order without clicking.",
                "Stop when it sees: ends the run when a picture shows up, like a full inventory.",
                "Spots follow the game window: Link your game and spots move when its window moves.",
                "Take short breaks (Humanize): rests a few minutes about every hour, like a person." } },
            new Sec { Glyph = "list", Title = "Sequence tab", Lines = new[] {
                "A list of spots clicked in order. Add one with F8 over a spot.",
                "Drag a number to move a point. Ctrl or Shift click to pick several, then Delete.",
                "Give each point its own extra wait." } },
            new Sec { Glyph = "image", Title = "Image tab", Lines = new[] {
                "Finds a picture on your screen and clicks it. Capture drags a box around it.",
                "Organize pictures into folders. The ... menu hides, moves or deletes one.",
                "The On switch picks which to search; Match controls how exact it must be." } },
            new Sec { Glyph = "record", Title = "Macro tab", Lines = new[] {
                "Keyboard and mouse macros. Record your inputs, or add steps by hand:",
                "press, hold, type, wait, click, move, scroll, drag, repeat, if, counter, wait for image.",
                "4 macros per session (Farm, Sell...). The ... button renames them and gives each a hotkey.",
                "Drag a step's number to move it. Ctrl or Shift click picks several: Delete, Ctrl+C, Ctrl+D.",
                "Share copies the macro as a code you can paste to a friend." } },
            new Sec { Glyph = "bookmark", Title = "Sessions tab", Lines = new[] {
                "Save a whole setup and load it later. Export or import to share it.",
                "Auto-load makes a session open when its game comes to the front.",
                "The ... button adds notes or a schedule (start by itself at 03:00, say).",
                "Starters: ready-made setups to begin with. Adjust one, then save it as yours." } },
            new Sec { Glyph = "gear", Title = "Settings", Lines = new[] {
                "Themes, light mode by Windows or by daytime, bigger text, sounds and your hotkeys.",
                "Auto-pause, pause when you use the mouse, stop when the game closes, the status badge,",
                "a key to record a new macro from anywhere, backups, updates and Report a bug." } },
            new Sec { Glyph = "chart", Title = "Stats tab", Lines = new[] {
                "Your totals, plus a dashboard of every run: runs per day, hours you play, how runs end, and a trend.",
                "Session buttons filter it like slicers. Hover a chart for exact numbers. Table view sorts and exports." } },
            new Sec { Glyph = "eye", Title = "Runs in the tray", Lines = new[] {
                "Closing the window keeps it running with your hotkeys.",
                "The tray icon, by the Windows clock, reopens it or quits." } },
        };

        protected override void Dispose(bool disposing)
        {
            if (disposing && icon != null) icon.Dispose();
            base.Dispose(disposing);
        }

        public HelpForm()
        {
            Text = AppInfo.Name + " tutorial";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            icon = Theme.AppBitmap(Theme.S(28));

            var close = new IconButton { Glyph = IconButton.Kind.Close };
            close.Bounds = new Rectangle(Theme.S(W - 46), 0, Theme.S(46), Theme.S(44));
            close.BackColor = Theme.Bg;
            close.Pressed += (s, e) => Close();
            Controls.Add(close);

            var panel = new ScrollPanel();
            panel.Bounds = new Rectangle(Theme.S(24), Theme.S(58), Theme.S(472) + Theme.S(8), Theme.S(H - 58 - 60));
            Controls.Add(panel);

            var body = new SecView();
            body.Bounds = new Rectangle(0, 0, Theme.S(472), 10);
            int total = body.Measure();
            panel.Content.Controls.Add(body);
            body.Width = Theme.S(472);
            body.Height = total;
            panel.ContentHeight = total / Theme.Scale;

            var ok = new PillButton { Text = "Got it", Primary = true, FontPx = 13.5f };
            ok.Bounds = new Rectangle(Theme.S(W / 2 - 80), Theme.S(H - 48), Theme.S(160), Theme.S(38));
            ok.BackColor = Theme.Bg;
            ok.Pressed += (s, e) => Close();
            Controls.Add(ok);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); ActiveControl = null; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.DrawImage(icon, Theme.S(22), Theme.S(12));
            Theme.DrawText(g, "How " + AppInfo.Name + " works", Theme.F(16f, true), Theme.Text,
                new RectangleF(Theme.SF(60), Theme.SF(14), Theme.SF(W - 110), Theme.SF(26)), StringAlignment.Near);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>Paints all the tutorial sections stacked vertically.</summary>
        class SecView : Control
        {
            public SecView() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); BackColor = Theme.Bg; }

            float Pad { get { return Theme.SF(14); } }
            float TextX { get { return Theme.SF(26) + Theme.SF(14); } }
            float TextW { get { return Math.Max(Theme.SF(100), Width - TextX - Theme.SF(6)); } }

            float LineHeight(Graphics g, string line)
            {
                var sz = g.MeasureString(line, Theme.F(12f), new SizeF(TextW, 1000f));
                return Math.Max(Theme.SF(18), (float)Math.Ceiling(sz.Height) + Theme.SF(2));
            }

            float SecHeight(Graphics g, Sec s)
            {
                float h = Theme.SF(26);
                foreach (var line in s.Lines) h += LineHeight(g, line);
                return h + Pad;
            }

            public int Measure()
            {
                using (var bmp = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(bmp))
                {
                    float y = 0;
                    foreach (var s in Sections) y += SecHeight(g, s);
                    return (int)(y + Theme.SF(4));
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                Theme.Hi(g);
                float y = 0, icoD = Theme.SF(26);
                foreach (var s in Sections)
                {
                    var ico = new RectangleF(0, y + Theme.SF(1), icoD, icoD);
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(ico, Theme.Accent1, Theme.Accent2, 35f)) g.FillEllipse(b, ico);
                    Glyphs.Draw(g, s.Glyph, ico.X + icoD / 2f, ico.Y + icoD / 2f, Theme.SF(14), Color.White);
                    Theme.DrawText(g, s.Title, Theme.F(13.5f, true), Theme.Text,
                        new RectangleF(TextX, y, Width - TextX, Theme.SF(24)), StringAlignment.Near);
                    float ly = y + Theme.SF(26);
                    foreach (var line in s.Lines)
                    {
                        float lh = LineHeight(g, line);
                        Theme.DrawText(g, line, Theme.F(12f), Theme.Muted,
                            new RectangleF(TextX, ly, TextW, lh), StringAlignment.Near, StringAlignment.Near, true);
                        ly += lh;
                    }
                    y += SecHeight(g, s);
                }
            }
        }
    }
}
