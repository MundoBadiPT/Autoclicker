using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    class SetupForm : Form, IGlassHost
    {
        enum Stage { Ready, Done, Failed }

        readonly bool uninstall, update, noLaunch;
        Stage stage = Stage.Ready;
        bool removed;
        readonly Bitmap bigIcon, titleIcon;

        IconButton btnClose;
        TextLabel title, subtitle, footnote, desktopLbl;
        ToggleSwitch tglDesktop;
        PillButton mainBtn, cancelBtn;

        const int W = 460, H = 400;

        public SetupForm(bool uninstall, bool update = false, bool noLaunch = false)
        {
            this.uninstall = uninstall;
            this.update = update && Installer.IsInstalled;
            this.noLaunch = noLaunch;
            Text = uninstall ? "Uninstall " + AppInfo.Name : AppInfo.Name + " Setup";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            if (this.update)
            {
                // open on the app's screen (with two screens it otherwise follows the mouse)
                var area = Installer.AppScreen();
                if (area.HasValue)
                {
                    var a = area.Value;
                    StartPosition = FormStartPosition.Manual;
                    Location = new Point(a.X + (a.Width - Width) / 2, a.Y + (a.Height - Height) / 2);
                }
            }
            Backdrop.Track(this);   // the app's glass look: theme color with its glows
            bigIcon = Theme.AppBitmap(Theme.S(84));
            titleIcon = Theme.AppBitmap(Theme.S(18));
            Build();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                cp.Style |= 0x00020000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        // Always open in front (even above an Autoclicker window that's pinned on top).
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            TopMost = true;
            Activate();
            if (update) BeginInvoke(new Action(OnMain));   // started by the app's "Update now": no clicks needed
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Native.DragWindow(Handle);
            base.OnMouseDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.DrawImage(titleIcon, Theme.S(14), Theme.S(11));
            Theme.DrawText(g, Text, Theme.F(12.5f, true), Theme.Muted,
                new RectangleF(Theme.SF(40), 0, Theme.SF(260), Theme.SF(40)), StringAlignment.Near);

            // soft glow behind the icon (not on glass: the labels below show the backdrop, so a glow here would leave boxes around them)
            float cx = Width / 2f, cy = Theme.SF(104), r = Theme.SF(96);
            if (!Backdrop.Active(this))
            {
                using (var gp = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    gp.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                    using (var pb = new System.Drawing.Drawing2D.PathGradientBrush(gp))
                    {
                        pb.CenterColor = Theme.Fade(uninstall && stage == Stage.Ready ? Theme.Danger1 : Theme.Accent1, 0.28f);
                        pb.SurroundColors = new[] { Theme.Fade(Theme.Accent1, 0f) };
                        g.FillPath(pb, gp);
                    }
                }
            }
            g.DrawImage(bigIcon, (int)(cx - bigIcon.Width / 2f), (int)(cy - bigIcon.Height / 2f));

            using (var pen = new Pen(Theme.CardBorder, 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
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
            btnClose.Pressed += (s, e) => Close();

            title = Put(new TextLabel { TextFont = Theme.F(24f, true), Align = StringAlignment.Center, Text = AppInfo.Name }, 20, 156, W - 40, 36);
            Put(new TextLabel { TextFont = Theme.F(11.5f, true), Color = Theme.Muted, Align = StringAlignment.Center, Text = "by " + AppInfo.Author }, 20, 190, W - 40, 16);
            subtitle = Put(new TextLabel { TextFont = Theme.F(13f), Color = Theme.Muted, Align = StringAlignment.Center, Wrap = true }, 30, 206, W - 60, 34);

            desktopLbl = Put(new TextLabel { Text = "Add a Desktop shortcut", TextFont = Theme.F(13f) }, 128, 242, 170, 28);
            tglDesktop = Put(new ToggleSwitch(), 300, 244, 44, 24);
            tglDesktop.Checked = true;

            mainBtn = Put(new PillButton { Primary = true, FontPx = 15f }, 120, 286, 220, 48);
            mainBtn.Pressed += (s, e) => OnMain();
            cancelBtn = Put(new PillButton { Text = "Cancel" }, 0, 0, 0, 0);
            cancelBtn.Visible = false;
            cancelBtn.Pressed += (s, e) => Close();

            footnote = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Center, Wrap = true }, 30, 344, W - 60, 40);

            if (uninstall)
            {
                subtitle.Text = "Remove " + AppInfo.Name + " from this PC?";
                desktopLbl.Visible = tglDesktop.Visible = false;
                mainBtn.Primary = false;
                mainBtn.Danger = true;
                mainBtn.Text = "Uninstall";
                mainBtn.Bounds = new Rectangle(Theme.S(W / 2 + 6), Theme.S(270), Theme.S(150), Theme.S(46));
                cancelBtn.Bounds = new Rectangle(Theme.S(W / 2 - 156), Theme.S(270), Theme.S(150), Theme.S(46));
                cancelBtn.FontPx = 14f;
                cancelBtn.Visible = true;
                footnote.Text = "This also removes its shortcuts and saved settings.";
            }
            else if (update)
            {
                subtitle.Text = "Updating to version " + Installer.Version + "...";
                desktopLbl.Visible = tglDesktop.Visible = false;
                tglDesktop.Checked = Installer.HasDesktopShortcut;
                mainBtn.Text = "Updating...";
                mainBtn.Locked = true;
                footnote.Text = "Your settings and sessions are kept.";
            }
            else if (Installer.IsInstalled)
            {
                subtitle.Text = AppInfo.Name + " is already installed. This will update it.";
                mainBtn.Text = "Update";
                footnote.Text = "Installs just for you. No admin rights needed.";
            }
            else
            {
                subtitle.Text = "Pick a spot, choose a speed, press Start.";
                mainBtn.Text = "Install";
                footnote.Text = "Installs just for you. No admin rights needed.";
            }
        }

        void OnMain()
        {
            if (stage == Stage.Done || stage == Stage.Failed)
            {
                if (stage == Stage.Done && !uninstall)
                {
                    try { Installer.Launch(); } catch { }
                }
                Close();
                return;
            }

            mainBtn.Locked = true;
            cancelBtn.Locked = true;
            mainBtn.Text = uninstall ? "Removing..." : "Installing...";
            Cursor = Cursors.WaitCursor;
            Application.DoEvents();

            try
            {
                if (uninstall)
                {
                    Installer.Uninstall();
                    removed = true;
                    subtitle.Text = AppInfo.Name + " was removed from this PC.";
                    mainBtn.Text = "Close";
                    footnote.Text = "Thanks for using it!";
                }
                else if (update)
                {
                    Installer.Install(tglDesktop.Checked);
                    title.Text = "Updated";
                    subtitle.Text = AppInfo.Name + " " + Installer.Version + (noLaunch ? " is installed. It's ready next time you open it." : " is ready. Opening it...");
                    footnote.Text = "";
                    stage = Stage.Done;
                    Application.DoEvents();
                    if (!noLaunch) try { Installer.Launch(Installer.ReopenInTray); } catch { }
                    var t = new Timer { Interval = noLaunch ? 2500 : 1200 };
                    t.Tick += (s, e) => { t.Stop(); Close(); };
                    t.Start();
                    mainBtn.Visible = false;
                    Cursor = Cursors.Default;
                    Invalidate();
                    return;
                }
                else
                {
                    Installer.Install(tglDesktop.Checked);
                    subtitle.Text = "All set! Find " + AppInfo.Name + " in your Start menu" + (tglDesktop.Checked ? " and on your Desktop." : ".");
                    mainBtn.Text = "Open " + AppInfo.Name;
                    footnote.Text = "To remove it later: Windows Settings > Apps > " + AppInfo.Name + ".";
                }
                title.Text = uninstall ? "Uninstalled" : "Installed";
                stage = Stage.Done;
            }
            catch (Exception ex)
            {
                Log.Error(ex, uninstall ? "uninstall" : update ? "update install" : "install");
                stage = Stage.Failed;
                title.Text = "Something went wrong";
                subtitle.Text = ex.Message;
                subtitle.Color = Theme.Danger1;
                mainBtn.Text = "Close";
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            desktopLbl.Visible = tglDesktop.Visible = false;
            cancelBtn.Visible = false;
            mainBtn.Primary = true;
            mainBtn.Danger = false;
            mainBtn.Bounds = new Rectangle(Theme.S(120), Theme.S(270), Theme.S(220), Theme.S(48));
            mainBtn.Locked = false;
            Invalidate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (removed) Installer.CleanupAfterExit();
        }
    }
}
