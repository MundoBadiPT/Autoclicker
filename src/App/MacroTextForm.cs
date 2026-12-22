using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The macro as text, in a window next to the main one. Typing checks every line; Apply puts the steps in the list.
    /// While the text has no changes of its own, it follows edits made in the step list.
    /// </summary>
    class MacroTextForm : Form
    {
        readonly TextBox box, help;
        readonly TextLabel title, status;
        readonly PillButton apply, reload, helpBtn;
        readonly System.Windows.Forms.Timer check = new System.Windows.Forms.Timer { Interval = 350 };
        bool syncing, dirty;
        List<MacroStep> parsed;
        public const int W = 470;

        /// <summary>The text has changes that aren't in the step list yet.</summary>
        public bool Dirty { get { return dirty; } }
        /// <summary>Apply was pressed with these steps (the text has no mistakes).</summary>
        public event Action<List<MacroStep>> ApplyRequested;
        public event Action ReloadRequested;

        public MacroTextForm()
        {
            Text = AppInfo.Name + " macro text";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(528));

            title = Put(new TextLabel { TextFont = Theme.F(13.5f, true), Text = "Macro as text" }, 16, 10, W - 72, 26);
            var close = Put(new IconButton { Glyph = IconButton.Kind.Close }, W - 46, 0, 46, 40);
            close.Pressed += (s, e) => Hide();
            box = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                AcceptsTab = false,
                WordWrap = false,
                ScrollBars = ScrollBars.Both,
                BorderStyle = BorderStyle.None,
                Font = new Font(FontFamily.GenericMonospace, Theme.SF(13f), FontStyle.Regular, GraphicsUnit.Pixel),
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                HideSelection = false
            };
            try { box.Font = new Font("Consolas", Theme.SF(13f), FontStyle.Regular, GraphicsUnit.Pixel); } catch { }
            box.Bounds = new Rectangle(Theme.S(16), Theme.S(44), Theme.S(W - 32), Theme.S(330));
            Controls.Add(box);
            help = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                WordWrap = false,
                ScrollBars = ScrollBars.Both,
                BorderStyle = BorderStyle.None,
                Font = box.Font,
                BackColor = Theme.Card,
                ForeColor = Theme.Muted,
                Text = MacroScript.Help,
                Visible = false,
                TabStop = false
            };
            help.Bounds = box.Bounds;
            Controls.Add(help);
            status = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 16, 382, W - 32, 40);
            Put(new TextLabel { Text = "Apply puts the steps in the list (Undo there takes it back). One step per line.", TextFont = Theme.F(11f), Color = Theme.Faint, Wrap = true }, 16, 424, W - 32, 34);
            helpBtn = Put(new PillButton { Text = "Help", Icon = "list", FontPx = 12.5f }, 16, 472, 92, 36);
            reload = Put(new PillButton { Text = "Reload", Icon = "undo", FontPx = 12.5f }, 116, 472, 110, 36);
            apply = Put(new PillButton { Text = "Apply", Primary = true, FontPx = 13f }, W - 16 - 120, 472, 120, 36);
            helpBtn.Pressed += (s, e) => { help.Visible = !help.Visible; box.Visible = !help.Visible; helpBtn.Text = help.Visible ? "Back" : "Help"; helpBtn.Invalidate(); };
            reload.Pressed += (s, e) => { var h = ReloadRequested; if (h != null) h(); };
            apply.Pressed += (s, e) => Apply();
            var tips = new ToolTip();
            Disposed += (s, e) => tips.Dispose();
            tips.SetToolTip(reload, "Throw away the changes here and show the steps from the list");
            tips.SetToolTip(helpBtn, "Every kind of step, written as text");
            box.TextChanged += (s, e) =>
            {
                if (syncing) return;
                FixLineEnds();
                dirty = true;
                apply.Locked = false;   // pressing Apply right after typing works (Apply checks the text first)
                apply.Invalidate();
                check.Stop();
                check.Start();
            };
            check.Tick += (s, e) => { check.Stop(); Check(); };
        }

        /// <summary>
        /// Text pasted from another app can have bare line feeds, which the box shows as one long line.
        /// Turns them into real line breaks (keeping the caret where it was).
        /// </summary>
        void FixLineEnds()
        {
            string t = box.Text;
            if (t.IndexOf('\n') < 0) return;
            bool bare = false;
            for (int i = 0; i < t.Length && !bare; i++) if (t[i] == '\n' && (i == 0 || t[i - 1] != '\r')) bare = true;
            if (!bare) return;
            int caret = box.SelectionStart, added = 0;
            var sb = new System.Text.StringBuilder(t.Length + 16);
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\n' && (i == 0 || t[i - 1] != '\r')) { sb.Append('\r'); if (i < caret) added++; }
                sb.Append(t[i]);
            }
            syncing = true;
            box.Text = sb.ToString();
            box.SelectionStart = Math.Min(box.TextLength, caret + added);
            syncing = false;
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        /// <summary>Shows a macro (and forgets unapplied changes).</summary>
        public void SetSteps(string macroName, IList<MacroStep> steps)
        {
            title.Text = macroName + " as text";
            title.Invalidate();
            syncing = true;
            int keep = box.SelectionStart;
            box.Text = MacroScript.ToText(steps);
            box.SelectionStart = Math.Min(keep, box.TextLength);
            syncing = false;
            dirty = false;
            Check();
        }

        /// <summary>Checks the text; shows the first mistake, or how many steps it makes.</summary>
        bool Check()
        {
            int line; string err;
            List<MacroStep> steps;
            bool ok = MacroScript.TryParse(box.Text, out steps, out line, out err);
            parsed = ok ? steps : null;
            status.Color = ok ? (dirty ? Theme.Accent2 : Theme.Muted) : Theme.Danger1;
            status.Text = ok ? steps.Count + (steps.Count == 1 ? " step" : " steps") + (dirty ? ". Not applied yet." : ", same as the list.") : "Line " + line + ": " + err;
            status.Invalidate();
            apply.Locked = !ok || !dirty;
            apply.Invalidate();
            return ok;
        }

        void Apply()
        {
            if (!Check())
            {
                int line;
                if (int.TryParse(status.Text.Substring(5).Split(':')[0], out line)) SelectLine(line);
                return;
            }
            var h = ApplyRequested;
            if (h != null) h(parsed);
        }

        void SelectLine(int line)
        {
            if (line < 1 || line > box.Lines.Length) return;
            int at = box.GetFirstCharIndexFromLine(line - 1);
            if (at < 0) return;
            box.Focus();
            box.Select(at, box.Lines[line - 1].Length);
            box.ScrollToCaret();
        }

        /// <summary>A run is going: the text can be read but not applied.</summary>
        public void SetLocked(bool locked)
        {
            box.ReadOnly = locked;
            if (locked) { apply.Locked = true; apply.Invalidate(); }
            else Check();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Hide(); return; }
            if (e.KeyData == (Keys.Control | Keys.Enter) || e.KeyData == (Keys.Control | Keys.S)) { e.SuppressKeyPress = true; Apply(); return; }
            if (e.KeyData == (Keys.Control | Keys.A) && box.Focused) { box.SelectAll(); e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var r = new Rectangle(box.Left - Theme.S(6), box.Top - Theme.S(6), box.Width + Theme.S(12), box.Height + Theme.S(12));
            using (var path = Theme.Round(r, Theme.SF(10)))
            {
                using (var b = new SolidBrush(Theme.Card)) e.Graphics.FillPath(b, path);
                using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) check.Dispose();
            base.Dispose(disposing);
        }
    }
}
