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
        TextLabel title, sub, err, page, moreLbl, skipNote, closeNote;
        PillButton skip, onClose;
        TextBox notes;
        PillButton btnUpdate, btnLater;
        IconButton btnClose;
        volatile int pct = -1;
        volatile bool cancel;
        const int W = 460, H = 480, HShort = 380;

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
                Text = Clean(whatsNew ? rel.Notes : SkipDownloadLine(rel.Notes))
            };
            notes.Bounds = new Rectangle(Theme.S(16), Theme.S(32), Theme.S(W - 48 - 26), Theme.S(128));
            box.Controls.Add(notes);

            // "See it on GitHub" sits on the notes card it belongs to
            page = new TextLabel { Text = "See it on GitHub", TextFont = Theme.F(11.5f), Color = Theme.Muted, IsLink = true, Align = StringAlignment.Far, BackColor = Theme.Card };
            page.Bounds = new Rectangle(Theme.S(W - 48 - 180), Theme.S(6), Theme.S(166), Theme.S(22));
            box.Controls.Add(page);

            err = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Danger1, Wrap = true, Align = StringAlignment.Center }, 24, 280, W - 48, 34);

            // the main choice: big buttons, Update now the biggest
            btnLater = Put(new PillButton { Text = "Later", FontPx = 14f }, 24, 318, 140, 48);
            btnUpdate = Put(new PillButton { Text = "Update now", Primary = true, FontPx = 15f }, 176, 318, W - 200, 48);
            btnLater.Pressed += (s, e) => { cancel = true; Close(); };
            btnUpdate.Pressed += (s, e) => StartDownload(running ? 1 : 0);

            // the other two choices: real buttons with a line that says what each one does
            moreLbl = Put(new TextLabel { Text = "OR", TextFont = Theme.F(10.5f, true), Color = Theme.Faint, Align = StringAlignment.Center }, 24, 374, W - 48, 18);
            onClose = Put(new PillButton { Text = "Update when I close it", FontPx = 13f }, 24, 396, 200, 42);
            skip = Put(new PillButton { Text = "Skip version " + rel.Ver, FontPx = 13f }, W - 224, 396, 200, 42);
            closeNote = Put(new TextLabel { Text = "Installs when you exit the app", TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Center }, 24, 442, 200, 22);
            skipNote = Put(new TextLabel { Text = "No reminders until the next one", TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Center }, W - 224, 442, 200, 22);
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
                ShowMore(false);
                btnUpdate.Text = "Got it";
                btnUpdate.Bounds = new Rectangle(Theme.S(W / 2 - 110), Theme.S(306), Theme.S(220), Theme.S(48));
                page.Text = "All versions on GitHub";
                ClientSize = new Size(Theme.S(W), Theme.S(HShort));
                return;
            }
            if (string.IsNullOrEmpty(rel.AssetUrl))
            {
                btnUpdate.Text = "Open GitHub";
                onClose.Visible = closeNote.Visible = false;
                skip.Left = Theme.S(W / 2 - 100);
                skipNote.Left = Theme.S(W / 2 - 100);
                err.Text = "This version has no installer attached. Download it from GitHub.";
            }
        }

        /// <summary>The "or" row: Update when I close it / Skip this version, with what each one does.</summary>
        void ShowMore(bool on)
        {
            moreLbl.Visible = skip.Visible = skipNote.Visible = on;
            onClose.Visible = closeNote.Visible = on && !string.IsNullOrEmpty(rel.AssetUrl);
        }

        /// <summary>Turns the "What's new" view into the full changelog.</summary>
        public void AsChangelog()
        {
            Text = AppInfo.Name + " changelog";
            title.Text = "Changelog";
            sub.Text = "What changed in every version. You have " + AppInfo.Version + ".";
        }

        /// <summary>Older notes on GitHub start with "Download the setup below and run it": that makes no sense in the app.
        /// Newer ones don't have it, and nothing of those may be left out.</summary>
        internal static string SkipDownloadLine(string md)
        {
            if (string.IsNullOrEmpty(md)) return md;
            int cut = md.IndexOf("### ", StringComparison.Ordinal);
            return cut > 0 && md.IndexOf("**Download `", 0, cut, StringComparison.Ordinal) >= 0 ? md.Substring(cut) : md;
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
                // a wrapped line (indented, not a new item) goes on with the line above it
                bool wrapped = l.Length > 0 && char.IsWhiteSpace(l[0]) && !Regex.IsMatch(l, @"^\s*([-*+]|\d+\.)\s") && sb.Length > 2
                               && !sb.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal);
                l = Regex.Replace(l, @"^\s{0,3}#{1,6}\s*", "");
                l = Regex.Replace(l, @"^(\s*)[-*+]\s+", "$1• ");
                l = Regex.Replace(l, @"\*\*(.+?)\*\*|__(.+?)__", "$1$2");
                l = Regex.Replace(l, @"`([^`]*)`", "$1");
                l = Regex.Replace(l, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
                if (wrapped) { sb.Length -= 2; sb.Append(' ').Append(l.Trim()).Append("\r\n"); }
                else sb.Append(l).Append("\r\n");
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
            ShowMore(false);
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
                            ShowMore(true);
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
