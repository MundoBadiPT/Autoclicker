using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The help hub: three hands-on tours (Macro, Image, Logic) as big tiles on top, and a short guide to every other part below.
    /// <see cref="Picked"/> says which tour to start when it closes (-1: none).
    /// </summary>
    class HelpForm : Form
    {
        const int W = 580, H = 620;
        readonly Bitmap icon;
        public int Picked = -1;

        struct Sec { public string Glyph, Title; public string[] Lines; }
        static readonly Sec[] Sections =
        {
            new Sec { Glyph = "eye", Title = "Stay safe", Lines = new[] {
                "Emergency stop: push the mouse into the top-left corner of your main screen.",
                "Online games can ban autoclickers. Check each game's rules first.",
                "For Roblox, stay at 20 clicks a second or less. The Speed card has presets." } },
            new Sec { Glyph = "list", Title = "The menu", Lines = new[] {
                "Every page is on the left. Click one, use the Up and Down keys, or press Ctrl+1 to Ctrl+8.",
                "Search everything (Ctrl+K) finds any page, setting, macro or session by name.",
                "At the bottom: the theme, help, the mini window and keep on top." } },
            new Sec { Glyph = "target", Title = "The big round button", Lines = new[] {
                "Starts and stops. Press it, or F6 from anywhere, even inside a game.",
                "It counts down first, so your first click doesn't land on this window." } },
            new Sec { Glyph = "keyboard", Title = "Hotkeys (next to Start)", Lines = new[] {
                "F6 start / stop, F9 pause / resume, F7 set the fixed spot, F8 add a point. Change them in Settings.",
                "They work even while your game is the active window.",
                "In the app: Ctrl+1 to Ctrl+8 switch tabs, Ctrl+S saves the session, F1 opens this." } },
            new Sec { Glyph = "crosshair", Title = "Click tab", Lines = new[] {
                "What to click: Follow mouse clicks wherever your cursor is, Fixed spot clicks one spot you pick.",
                "For a sequence, pictures or a macro, open that page and Start uses it. The line next to Start shows which.",
                "Speed: tap 1 to 100 clicks a second, or turn on Random for a range.",
                "The line at the top says exactly what Start will do.",
                "Fold-away cards: Click style, Start & stop (timer, limit, stop when a picture shows), Humanize, Game window.",
                "Spots pins your click spots on screen. Dry run shows them in order without clicking." } },
            new Sec { Glyph = "list", Title = "Sequence tab", Lines = new[] {
                "Spots clicked in order. Add one with F8 over a spot, or record your clicks. Each point keeps a small picture of its spot.",
                "A point can click, press a key, drag or scroll. Double-click its name for options: random wait, every N rounds, chance, spread, wait for a color.",
                "When it plays: in its turn, once at the start, once at the end, or alongside, at the same time as the round and in its own rhythm.",
                "Follow its picture: the point finds its button again when it moved. It can also only play if a color shows, or if it doesn't.",
                "Groups (Ctrl+G) play points together, several times, every N rounds or until a color shows. They can shuffle, pick one, take turns, or hold a key meanwhile.",
                "Big editor: Rehearse shows a run without clicking, Report says how the last run went, and Ready-made has 11 sequences to start from.",
                "Beat: a grid like a drum machine. Every point has a line, every box is a moment. Play it in: tap along with keys 1 to 9 and your taps land on the grid.",
                "On screen: edit right on your game. Drag a point, click an empty place to add one, turn the wheel over a point to change its wait, Space plays it without clicking.",
                "Smart waits (speed menu): it goes on as soon as the next button shows up. A saved sequence can have its own key, to play it once on top of what runs.",
                "Ctrl+Z undoes. The picker on top keeps several sequences. Big editor: the map and points side by side; drag a point on the map to move it.",
                "Right-click a point to test it, play from there, or make a group. ... copies a sequence code or turns it into a macro." } },
            new Sec { Glyph = "image", Title = "Image tab", Lines = new[] {
                "Finds pictures on your screen and clicks them. Take the Image tour above to learn it hands-on." } },
            new Sec { Glyph = "record", Title = "Macro tab", Lines = new[] {
                "Keyboard and mouse macros, " + Settings.SlotCount + " per session. Take the Macro tour above to build your first one.",
                "Record the same thing a few times in a row and it offers to loop it. For a macro you already have: ··· > Find a repeat and loop it.",
                "Blocks make it decide: If / Else, Loop, Wait until, Random and more. The Logic tour shows how.",
                "Map: teach it your game's screens by playing once. Then Play the map visits them by itself, and Go to place finds its own way from any screen." } },
            new Sec { Glyph = "bookmark", Title = "Sessions tab", Lines = new[] {
                "A session saves your whole setup. Click a row to load it; the bar on top shows unsaved changes.",
                "Star, sort, search, and filter by game. The ··· button opens a session's page: notes, schedule, auto-load and stats.",
                "Playlist runs sessions one after another. Deleted sessions wait 30 days in Recently deleted.",
                "Starters: ready-made setups to begin with." } },
            new Sec { Glyph = "gear", Title = "Settings", Lines = new[] {
                "Themes, light mode by Windows or by time of day, bigger text, sounds and hotkeys.",
                "Auto-pause, stop when the game closes, the status badge, backups, portable mode, updates and Report a bug." } },
            new Sec { Glyph = "chart", Title = "Stats tab", Lines = new[] {
                "Your totals and every run: runs per day, the hours you play, how runs end, and a trend.",
                "Session buttons filter it. Hover a chart for exact numbers. Table view sorts and exports." } },
            new Sec { Glyph = "eye", Title = "Runs in the tray", Lines = new[] {
                "Closing the window keeps it running with your hotkeys. The tray icon by the clock reopens it or quits." } },
        };

        protected override void Dispose(bool disposing)
        {
            if (disposing && icon != null) icon.Dispose();
            base.Dispose(disposing);
        }

        /// <param name="tours">Settings.Tours (which tours you finished)</param>
        /// <param name="suggest">The tour for the tab you're on (it gets the bright Start)</param>
        public HelpForm(int tours, int suggest)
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

            // the two tours: big tiles, first thing you see (Fitts: large, together, near the top)
            const int TileW = 170, TileGap = 11;
            var macro = new TourTile
            {
                Glyph = "keyboard", Title = "Macro tour", Sub = "Build a practice macro: add steps, loop them, record and play.",
                Meta = "3 min", Done = (tours & 4) != 0, Bright = suggest == 0
            };
            macro.Bounds = new Rectangle(Theme.S(24), Theme.S(84), Theme.S(TileW), Theme.S(140));
            macro.Pressed += (s, e) => { Picked = 0; Close(); };
            Controls.Add(macro);
            var image = new TourTile
            {
                Glyph = "image", Title = "Image tour", Sub = "Capture a picture, test it, and choose where and how it clicks.",
                Meta = "3 min", Done = (tours & 8) != 0, Bright = suggest == 1
            };
            image.Bounds = new Rectangle(Theme.S(24 + TileW + TileGap), Theme.S(84), Theme.S(TileW), Theme.S(140));
            image.Pressed += (s, e) => { Picked = 1; Close(); };
            Controls.Add(image);
            var logic = new TourTile
            {
                Glyph = "route", Title = "Logic tour", Sub = "If / Else, loops, waits, variables: macros that decide.",
                Meta = "3 min", Done = (tours & 16) != 0, Bright = false
            };
            logic.Bounds = new Rectangle(Theme.S(W - 24 - TileW), Theme.S(84), Theme.S(TileW), Theme.S(140));
            logic.Pressed += (s, e) => { Picked = 2; Close(); };
            Controls.Add(logic);

            var panel = new ScrollPanel();
            panel.Bounds = new Rectangle(Theme.S(24), Theme.S(270), Theme.S(W - 48) + Theme.S(8), Theme.S(H - 270 - 64));
            Controls.Add(panel);

            var body = new SecView();
            body.Bounds = new Rectangle(0, 0, Theme.S(W - 48), 10);
            int total = body.Measure();
            panel.Content.Controls.Add(body);
            body.Width = Theme.S(W - 48);
            body.Height = total;
            panel.ContentWidth = W - 48;
            panel.ContentHeight = total / Theme.Scale;

            var ok = new PillButton { Text = "Got it", Primary = suggest < 0, FontPx = 13.5f };
            ok.Bounds = new Rectangle(Theme.S(W / 2 - 90), Theme.S(H - 52), Theme.S(180), Theme.S(40));
            ok.BackColor = Theme.Bg;
            ok.Pressed += (s, e) => Close();
            Controls.Add(ok);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); ActiveControl = null; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.DrawImage(icon, Theme.S(22), Theme.S(12));
            Theme.DrawText(g, "How " + AppInfo.Name + " works", Theme.F(16f, true), Theme.Text,
                new RectangleF(Theme.SF(60), Theme.SF(14), Theme.SF(W - 110), Theme.SF(26)), StringAlignment.Near);
            Theme.DrawText(g, "LEARN BY DOING", Theme.F(10.5f, true), Theme.Muted,
                new RectangleF(Theme.SF(24), Theme.SF(58), Theme.SF(200), Theme.SF(20)), StringAlignment.Near);
            Theme.DrawText(g, "Each tour lights up the real window. You try it, it checks.", Theme.F(11.5f), Theme.Faint,
                new RectangleF(Theme.SF(150), Theme.SF(58), Theme.SF(W - 174), Theme.SF(20)), StringAlignment.Far);
            Theme.DrawText(g, "EVERYTHING ELSE, IN SHORT", Theme.F(10.5f, true), Theme.Muted,
                new RectangleF(Theme.SF(24), Theme.SF(242), Theme.SF(300), Theme.SF(20)), StringAlignment.Near);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>A big square tile that starts a tour.</summary>
        class TourTile : SkControl
        {
            public string Glyph, Title, Sub, Meta;
            public bool Done, Bright;

            public TourTile() { BackColor = Theme.Bg; }

            protected override void Draw(Graphics g)
            {
                var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (var b = new SolidBrush(hover ? Theme.RaisedHover : Theme.Card)) g.FillRectangle(b, r);
                using (var pen = new Pen(hover || Bright ? Theme.Fade(Theme.Accent2, hover ? 1f : 0.6f) : Theme.CardBorder, Theme.SF(hover ? 2f : 1f)))
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);

                float p = Theme.SF(16);
                var ico = new RectangleF(p, p, Theme.SF(36), Theme.SF(36));
                using (var b = new LinearGradientBrush(ico, Theme.Accent1, Theme.Accent2, 35f)) g.FillRectangle(b, ico);
                Glyphs.Draw(g, Glyph, ico.X + ico.Width / 2f, ico.Y + ico.Height / 2f, Theme.SF(18), Theme.OnAccent);
                Theme.DrawText(g, Title, Theme.F(15.5f, true), Theme.Text,
                    new RectangleF(ico.Right + Theme.SF(12), p - Theme.SF(1), Width - ico.Right - p * 2, Theme.SF(22)), StringAlignment.Near);
                Theme.DrawText(g, Done ? "✓ Done. Take it again any time." : Meta, Theme.F(10.5f, Done), Done ? Theme.Good : Theme.Faint,
                    new RectangleF(ico.Right + Theme.SF(12), p + Theme.SF(20), Width - ico.Right - p * 2, Theme.SF(18)), StringAlignment.Near);
                Theme.DrawText(g, Sub, Theme.F(12f), Theme.Muted,
                    new RectangleF(p, Theme.SF(62), Width - p * 2, Theme.SF(36)), StringAlignment.Near, StringAlignment.Near, true);

                // the start strip across the bottom: the whole tile is the button, this just says so
                var bar = new RectangleF(p, Height - p - Theme.SF(28), Width - p * 2, Theme.SF(28));
                if (Bright || hover) using (var b = Theme.Grad(bar, false)) g.FillRectangle(b, bar);
                else using (var b = new SolidBrush(Theme.Chip)) g.FillRectangle(b, bar);
                Theme.DrawText(g, Done ? "Take it again" : "Start the tour", Theme.F(12.5f, true), Bright || hover ? Theme.OnAccent : Theme.Text,
                    new RectangleF(bar.X, bar.Y, bar.Width, bar.Height));
                Glyphs.Draw(g, "right", bar.Right - Theme.SF(18), bar.Y + bar.Height / 2f, Theme.SF(12), Bright || hover ? Theme.OnAccent : Theme.Text);
            }
        }

        /// <summary>Paints all the short guide's sections stacked vertically.</summary>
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
                    using (var b = new LinearGradientBrush(ico, Theme.Accent1, Theme.Accent2, 35f)) g.FillEllipse(b, ico);
                    Glyphs.Draw(g, s.Glyph, ico.X + icoD / 2f, ico.Y + icoD / 2f, Theme.SF(14), Theme.OnAccent);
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
