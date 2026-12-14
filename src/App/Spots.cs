using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace AC
{
    /// <summary>One spot to show on screen: where, its label (number) and color.</summary>
    struct Spot
    {
        public Point At;
        public string Label;
        public Color Color;
        public Spot(Point at, string label, Color color) { At = at; Label = label; Color = color; }
    }

    /// <summary>
    /// "Show my spots": small numbered pins on the screen, one per spot (fixed spot, sequence points,
    /// macro spots). They're click-through, never take focus, and are hidden while a run is going.
    /// </summary>
    static class SpotPins
    {
        static readonly List<Pin> pins = new List<Pin>();
        static string shown = "";

        public static bool Visible { get { return pins.Count > 0; } }

        /// <summary>Shows exactly these spots (reuses pins that didn't change).</summary>
        public static void Show(List<Spot> spots)
        {
            string key = Key(spots);
            if (key == shown) return;
            shown = key;
            int i = 0;
            for (; i < spots.Count && i < 200; i++)
            {
                if (i < pins.Count) pins[i].Set(spots[i]);
                else
                {
                    var p = new Pin(spots[i]);
                    pins.Add(p);
                    try { p.Show(); } catch { }
                }
            }
            while (pins.Count > i)
            {
                var p = pins[pins.Count - 1];
                pins.RemoveAt(pins.Count - 1);
                try { p.Close(); p.Dispose(); } catch { }
            }
        }

        public static void Hide() { Show(new List<Spot>()); }

        static string Key(List<Spot> s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var x in s) sb.Append(x.At.X).Append(',').Append(x.At.Y).Append(',').Append(x.Label).Append(',').Append(x.Color.ToArgb()).Append(';');
            return sb.ToString();
        }

        class Pin : Form
        {
            Spot spot;
            readonly int size;

            public Pin(Spot s)
            {
                size = Theme.S(30);
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                spot = s;
                Bounds = new Rectangle(s.At.X - size / 2, s.At.Y - size / 2, size, size);
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; // layered, click-through, toolwindow, noactivate, topmost
                    return cp;
                }
            }

            protected override void OnShown(EventArgs e) { base.OnShown(e); Draw(); }

            public void Set(Spot s)
            {
                if (s.At == spot.At && s.Label == spot.Label && s.Color == spot.Color) return;
                spot = s;
                Draw();
            }

            void Draw()
            {
                if (!IsHandleCreated) return;
                using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        float c = size / 2f, r = size / 2f - 2;
                        using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) g.FillEllipse(b, c - r - 1, c - r - 1, r * 2 + 2, r * 2 + 2);
                        using (var b = new SolidBrush(Color.FromArgb(235, spot.Color))) g.FillEllipse(b, c - r + 1, c - r + 1, r * 2 - 2, r * 2 - 2);
                        // a tiny cross in the middle shows the exact pixel
                        using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1f))
                        {
                            g.DrawLine(pen, c, 2, c, Theme.SF(6));
                            g.DrawLine(pen, c, size - 2, c, size - Theme.SF(6));
                        }
                        string t = spot.Label ?? "";
                        Theme.DrawText(g, t, Theme.F(t.Length > 2 ? 8.5f : 10.5f, true), Color.White, new RectangleF(0, 0, size, size));
                    }
                    Native.SetLayeredBitmap(Handle, bmp, spot.At.X - size / 2, spot.At.Y - size / 2);
                }
            }
        }
    }

    /// <summary>
    /// Dry run: walks through what a run would do and shows each spot with a ping, without clicking
    /// or pressing anything. A little badge says what each step would do.
    /// </summary>
    class DryRun
    {
        public struct Item
        {
            public Point? At;       // where it would click / move (null: no spot)
            public string Label;    // pin label
            public string Text;     // what it would do
            public int Ms;          // how long to show it
        }

        readonly List<Item> items;
        readonly Timer timer = new Timer();
        readonly OverlayForm badge = new OverlayForm();
        readonly Rectangle screen;
        readonly int pos;
        int idx;
        public event Action Finished;
        public bool Running { get; private set; }

        public DryRun(List<Item> items, Rectangle screen, int pos)
        {
            this.items = items;
            this.screen = screen;
            this.pos = pos;
            timer.Tick += (s, e) => Next();
        }

        public void Start()
        {
            Running = true;
            idx = 0;
            Next();
        }

        void Next()
        {
            timer.Stop();
            if (!Running) return;
            if (idx >= items.Count) { Stop(); return; }
            var it = items[idx++];
            badge.Set("Dry run · " + it.Text, Theme.Accent2, screen, pos);
            if (it.At.HasValue) Marker.Ping(it.At.Value, it.Label);
            timer.Interval = Math.Max(250, Math.Min(2000, it.Ms));
            timer.Start();
        }

        public void Stop()
        {
            if (!Running) return;
            Running = false;
            timer.Stop();
            timer.Dispose();
            try { badge.HideBadge(); badge.Close(); badge.Dispose(); } catch { }
            var h = Finished;
            if (h != null) h();
        }
    }
}
