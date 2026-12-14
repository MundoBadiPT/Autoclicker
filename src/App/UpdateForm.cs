using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>"Update available" prompt: shows what's new, downloads the installer and starts it.</summary>
    class UpdateForm : Form
    {
        public enum Choice { Later, Skip, Installing, AfterRun, OnClose }
        public Choice Result = Choice.Later;
        /// <summary>The downloaded installer, for "after this run" and "when I close the app".</summary>
        public string Downloaded;
        readonly bool running;      // a run is going: never install now, only after it ends
        int mode;                   // 0 now, 1 after this run, 2 when the app closes

        readonly Updater.Release rel;
        readonly bool whatsNew;
        readonly Bitmap icon;
        TextLabel title, sub, err, skip, page, onClose;
        TextBox notes;
        PillButton btnUpdate, btnLater;
        IconButton btnClose;
        volatile int pct = -1;
        volatile bool cancel;
        const int W = 460, H = 404;

        /// <summary>"What's new" after an update: shows the notes of the version you now have.</summary>
        public UpdateForm(string version, string notes) : this(new Updater.Release
        {
            Ver = Updater.Parse(version), Tag = "v" + version, Notes = notes, Page = AppInfo.RepoUrl + "/releases"
        }, true, false) { }

        public UpdateForm(Updater.Release r, bool running = false) : this(r, false, running) { }

        UpdateForm(Updater.Release r, bool whatsNew, bool running = false)
        {
            rel = r;
            this.running = running;
            this.whatsNew = whatsNew;
            Text = AppInfo.Name + " update";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ShowInTaskbar = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            icon = Theme.AppBitmap(Theme.S(48));
            Build();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && icon != null) icon.Dispose();
            base.Dispose(disposing);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            TopMost = true;
            Activate();
            ActiveControl = null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Native.DragWindow(Handle);
            base.OnMouseDown(e);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        void Build()
        {
            btnClose = Put(new IconButton { Glyph = IconButton.Kind.Close }, W - 46, 0, 46, 40);
            btnClose.Pressed += (s, e) => { cancel = true; Close(); };

            title = Put(new TextLabel { TextFont = Theme.F(19f, true), Text = "Update available" }, 90, 30, 330, 30);
            sub = Put(new TextLabel { TextFont = Theme.F(12.5f), Color = Theme.Muted,
                Text = "Version " + rel.Ver + " is ready. You have " + AppInfo.Version + "." }, 90, 60, 340, 22);

            var box = Put(new Card { Title = "WHAT'S NEW" }, 24, 100, W - 48, 172);
            notes = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.F(12f),
                TabStop = false,
                Text = Clean(rel.Notes)
            };
            notes.Bounds = new Rectangle(Theme.S(16), Theme.S(32), Theme.S(W - 48 - 26), Theme.S(128));
            box.Controls.Add(notes);

            err = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Danger1, Wrap = true, Align = StringAlignment.Center }, 24, 280, W - 48, 34);

            btnLater = Put(new PillButton { Text = "Later", FontPx = 14f }, W / 2 - 156, 318, 150, 44);
            btnUpdate = Put(new PillButton { Text = "Update now", Primary = true, FontPx = 14f }, W / 2 + 6, 318, 150, 44);
            btnLater.Pressed += (s, e) => { cancel = true; Close(); };
            btnUpdate.Pressed += (s, e) => StartDownload(running ? 1 : 0);

            skip = Put(new TextLabel { Text = "Skip this version", TextFont = Theme.F(11.5f), Color = Theme.Faint, IsLink = true, Align = StringAlignment.Near }, 24, 372, 112, 22);
            onClose = Put(new TextLabel { Text = "Update when I close it", TextFont = Theme.F(11.5f), Color = Theme.Faint, IsLink = true, Align = StringAlignment.Center }, 148, 372, 164, 22);
            page = Put(new TextLabel { Text = "See it on GitHub", TextFont = Theme.F(11.5f), Color = Theme.Faint, IsLink = true, Align = StringAlignment.Far }, W - 136, 372, 112, 22);
            onClose.Pressed += (s, e) => StartDownload(2);
            if (running)
            {
                btnUpdate.Text = "After this run";
                sub.Text = "Version " + rel.Ver + " is ready. Your run keeps going.";
                var tip = new ToolTip();
                Disposed += (s, e) => tip.Dispose();
                tip.SetToolTip(btnUpdate, "Downloads now, then installs when the run stops. The run is never interrupted.");
            }
            skip.Pressed += (s, e) => { Result = Choice.Skip; cancel = true; Close(); };
            page.Pressed += (s, e) => { try { System.Diagnostics.Process.Start(rel.Page); } catch { } };
            if (whatsNew)
            {
                Text = "What's new in " + AppInfo.Name;
                title.Text = "What's new in " + AppInfo.Version;
                sub.Text = AppInfo.Name + " was updated. Here's what changed.";
                btnLater.Visible = false;
                skip.Visible = false;
                onClose.Visible = false;
                btnUpdate.Text = "Got it";
                btnUpdate.Bounds = new Rectangle(Theme.S(W / 2 - 90), Theme.S(318), Theme.S(180), Theme.S(44));
                page.Text = "All versions on GitHub";
                page.Bounds = new Rectangle(Theme.S(W - 204), Theme.S(372), Theme.S(180), Theme.S(22));
                return;
            }
            if (string.IsNullOrEmpty(rel.AssetUrl))
            {
                btnUpdate.Text = "Open GitHub";
                onClose.Visible = false;
                err.Text = "This version has no installer attached. Download it from GitHub.";
            }
        }

        /// <summary>Turns the "What's new" view into the full changelog.</summary>
        public void AsChangelog()
        {
            Text = AppInfo.Name + " changelog";
            title.Text = "Changelog";
            sub.Text = "What changed in every version. You have " + AppInfo.Version + ".";
        }

        /// <summary>GitHub notes are Markdown: keep the words, drop the symbols.</summary>
        static string Clean(string md)
        {
            if (string.IsNullOrWhiteSpace(md)) return "Bug fixes and improvements.";
            var lines = md.Replace("\r\n", "\n").Split('\n');
            var sb = new System.Text.StringBuilder();
            foreach (var raw in lines)
            {
                string l = raw.TrimEnd();
                l = Regex.Replace(l, @"^\s{0,3}#{1,6}\s*", "");
                l = Regex.Replace(l, @"^(\s*)[-*+]\s+", "$1• ");
                l = Regex.Replace(l, @"\*\*(.+?)\*\*|__(.+?)__", "$1$2");
                l = Regex.Replace(l, @"`([^`]*)`", "$1");
                l = Regex.Replace(l, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
                sb.Append(l).Append("\r\n");
            }
            return sb.ToString().Trim();
        }

        void StartDownload(int how)
        {
            if (whatsNew) { Close(); return; }
            if (string.IsNullOrEmpty(rel.AssetUrl))
            {
                try { System.Diagnostics.Process.Start(rel.Page); } catch { }
                Close();
                return;
            }
            if (pct >= 0) return;
            mode = how;
            pct = 0;
            err.Text = "";
            btnUpdate.Locked = true;
            skip.Visible = false;
            onClose.Visible = false;
            btnLater.Text = "Cancel";
            var ui = new System.Windows.Forms.Timer { Interval = 60 };
            ui.Tick += (s, e) => { if (pct >= 0) btnUpdate.Text = "Downloading " + pct + "%"; Invalidate(); };
            ui.Start();
            var t = new Thread(() =>
            {
                string path = null, problem = null;
                try { path = Updater.Download(rel, p => pct = p, () => cancel); }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { problem = ex.Message; }
                if (cancel || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        ui.Stop();
                        if (problem != null)
                        {
                            pct = -1;
                            err.Text = "Couldn't download the update: " + problem;
                            btnUpdate.Text = "Try again";
                            btnUpdate.Locked = false;
                            btnLater.Text = "Later";
                            skip.Visible = true;
                            onClose.Visible = true;
                            Invalidate();
                            return;
                        }
                        if (mode != 0)
                        {
                            Downloaded = path;
                            Result = mode == 1 ? Choice.AfterRun : Choice.OnClose;
                            Close();
                            return;
                        }
                        try
                        {
                            Updater.RunInstaller(path);
                            Result = Choice.Installing;
                            Close();
                        }
                        catch (Exception ex)
                        {
                            pct = -1;
                            err.Text = "Couldn't start the installer: " + ex.Message;
                            btnUpdate.Text = "Try again";
                            btnUpdate.Locked = false;
                        }
                    }));
                }
                catch { }
            }) { IsBackground = true };
            t.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.DrawImage(icon, Theme.S(26), Theme.S(32));
            if (pct >= 0)
            {
                var bar = new RectangleF(Theme.SF(24), Theme.SF(296), Theme.SF(W - 48), Theme.SF(6));
                using (var p = Theme.Round(bar, bar.Height / 2f)) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
                if (pct > 0)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * pct / 100f), bar.Height);
                    using (var p = Theme.Round(fill, bar.Height / 2f)) using (var b = Theme.Grad(fill, false)) g.FillPath(b, p);
                }
            }
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
