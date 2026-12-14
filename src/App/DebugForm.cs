using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Step by step: a small window on top that shows the next step, what the last one did and the variables.</summary>
    class DebugForm : Form
    {
        public PillButton Next, RunOn, StopBtn, AskAi;
        readonly TextLabel title, next, last, vars;
        public const int W = 400, H = 222;

        public event Action NextRequested, RunOnRequested, StopRequested, AskAiRequested;

        public DebugForm()
        {
            Text = AppInfo.Name + " step by step";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ShowInTaskbar = false;
            TopMost = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            title = Put(new TextLabel { TextFont = Theme.F(13f, true), Text = "Step by step" }, 16, 10, W - 128, 24);
            AskAi = Put(new PillButton { Text = "Ask AI", Icon = "spark", FontPx = 12f }, W - 106, 6, 94, 30);
            AskAi.Pressed += (s, e) => { var h = AskAiRequested; if (h != null) h(); };
            Put(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "NEXT" }, 16, 40, 60, 18);
            next = Put(new TextLabel { TextFont = Theme.F(12f, true), Wrap = true, VAlign = StringAlignment.Near }, 80, 38, W - 96, 38);
            Put(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "LAST" }, 16, 82, 60, 18);
            last = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near, Text = "Nothing ran yet" }, 80, 80, W - 96, 38);
            Put(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "VARIABLES" }, 16, 124, 64, 18);
            vars = Put(new TextLabel { TextFont = Theme.F(11.5f, true), Color = Theme.Accent2, Wrap = true, VAlign = StringAlignment.Near, Text = "none yet" }, 80, 122, W - 96, 38);
            Next = Put(new PillButton { Text = "Next", Icon = "down", Primary = true, FontPx = 13f }, 16, H - 52, 150, 36);
            RunOn = Put(new PillButton { Text = "Run on", FontPx = 13f }, 174, H - 52, 104, 36);
            StopBtn = Put(new PillButton { Text = "Stop", Icon = "stop", Danger = true, FontPx = 13f }, 286, H - 52, W - 302, 36);
            Next.Pressed += (s, e) => { var h = NextRequested; if (h != null) h(); };
            RunOn.Pressed += (s, e) => { var h = RunOnRequested; if (h != null) h(); };
            StopBtn.Pressed += (s, e) => { var h = StopRequested; if (h != null) h(); };
            var tips = new ToolTip();
            tips.SetToolTip(RunOn, "Stop going step by step: the macro carries on by itself");
            tips.SetToolTip(AskAi, "Stop here and ask the AI why this step isn't working (AI window, Fix)");
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;       // drop shadow
                cp.ExStyle |= 0x08000000;       // WS_EX_NOACTIVATE: pressing Next leaves your game in front
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ActiveControl = null; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Native.DragWindow(Handle);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using (var pen = new Pen(Theme.Line, 1f)) e.Graphics.DrawLine(pen, Theme.S(16), Theme.S(H - 62), Width - Theme.S(16), Theme.S(H - 62));
        }

        static void Set(TextLabel l, string t)
        {
            if (l.Text == t) return;
            l.Text = t;
            l.Invalidate();
        }

        /// <summary>Shows where the run is. <paramref name="waiting"/>: it waits for Next (otherwise a step is running).</summary>
        public void SetState(string titleText, string nextText, bool waiting, string lastText, string varsText, string nextKey)
        {
            Set(title, titleText);
            Set(next, nextText);
            Set(last, string.IsNullOrEmpty(lastText) ? "Nothing ran yet" : lastText);
            Set(vars, string.IsNullOrEmpty(varsText) ? "none yet" : varsText);
            string nt = waiting ? "Next  (" + nextKey + ")" : "Running...";
            if (Next.Text != nt || Next.Locked == waiting) { Next.Text = nt; Next.Locked = !waiting; Next.Invalidate(); }
        }
    }
}
