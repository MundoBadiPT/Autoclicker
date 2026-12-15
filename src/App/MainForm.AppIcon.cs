using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The app icon follows the theme's colors (or a preset, or your own two colors):
    /// the title bar, taskbar, tray, mini window, and the shortcuts on the desktop, Start menu and taskbar pins.
    /// </summary>
    partial class MainForm
    {
        IconChoice iconChoice;
        IconSwatch iconTopDot, iconBottomDot;

        /// <summary>The "App icon" row in the Look card: a menu of choices, then the two colors (click one to pick your own).</summary>
        void BuildIconRow(Card look, float y)
        {
            look.Add(new TextLabel { Text = "App icon" }, 16, y, 80, 32);
            iconChoice = look.Add(new IconChoice { AccessibleName = "App icon colors" }, 96, y, 236, 32);
            iconChoice.Pressed += (s, e) => ShowIconMenu();
            iconTopDot = look.Add(new IconSwatch { AccessibleName = "Icon top color" }, 340, y, 54, 32);
            iconBottomDot = look.Add(new IconSwatch { AccessibleName = "Icon bottom color" }, 402, y, 54, 32);
            iconTopDot.Pressed += (s, e) => PickIconColor(true);
            iconBottomDot.Pressed += (s, e) => PickIconColor(false);
            tips.SetToolTip(iconChoice, "The icon on the taskbar, tray and shortcuts. It can follow your theme's colors.");
            tips.SetToolTip(iconTopDot, "Top color. Click to pick your own.");
            tips.SetToolTip(iconBottomDot, "Bottom color. Click to pick your own.");
            UpdateIconRow();
        }

        string IconChoiceName()
        {
            if (cfg.IconPick == Settings.IconOwn) return "My colors";
            if (cfg.IconPick >= 0 && cfg.IconPick < Theme.Accents.Length) return Theme.Accents[cfg.IconPick].Name;
            return "Match my theme";
        }

        void UpdateIconRow()
        {
            if (iconChoice == null) return;
            Color a, b;
            Theme.LogoColors(out a, out b);
            iconChoice.Text = IconChoiceName();
            iconChoice.SetLogo(a, b);
            iconTopDot.Value = a;
            iconBottomDot.Value = b;
            iconTopDot.Invalidate();
            iconBottomDot.Invalidate();
        }

        /// <summary>Every choice, each with a little picture of how the icon will look.</summary>
        void ShowIconMenu()
        {
            var m = DarkMenu();
            m.ShowImageMargin = true;
            m.ImageScalingSize = new Size(Theme.S(22), Theme.S(22));
            var pics = new System.Collections.Generic.List<Bitmap>();
            m.Closed += (s, e) => BeginInvoke(new Action(() => { foreach (var p in pics) p.Dispose(); }));
            Action<string, Color, Color, int> add = (text, a, b, pick) =>
            {
                var pic = Theme.Logo(Theme.S(22), a, b);
                pics.Add(pic);
                AddItem(m, (cfg.IconPick == pick ? "✓  " : "") + text, () => SetIconPick(pick), true, cfg.IconPick == pick);
                m.Items[m.Items.Count - 1].Image = pic;
            };
            add("Match my theme", Theme.Accent1, Theme.Accent2, Settings.IconMatch);
            m.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < Theme.Accents.Length; i++) add(Theme.Accents[i].Name, Theme.Accents[i].A, Theme.Accents[i].B, i);
            m.Items.Add(new ToolStripSeparator());
            add("My colors", cfg.IconTop, cfg.IconBottom, Settings.IconOwn);
            AddItem(m, "Pick my own colors...", () => PickIconColor(true));
            m.Show(iconChoice, new Point(0, iconChoice.Height + Theme.S(4)));
        }

        void SetIconPick(int pick)
        {
            cfg.IconPick = pick;
            cfg.Save();
            RefreshAppIcon();
        }

        void PickIconColor(bool top)
        {
            Color a, b;
            Theme.LogoColors(out a, out b);
            using (var d = new ColorDialog { FullOpen = true, AnyColor = true, Color = top ? a : b })
            {
                d.CustomColors = new[] { Bgr(a), Bgr(b) };
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var c = Color.FromArgb(d.Color.R, d.Color.G, d.Color.B);
                // start from the colors you see now, then change the one you clicked
                cfg.IconTop = top ? c : a;
                cfg.IconBottom = top ? b : c;
            }
            SetIconPick(Settings.IconOwn);
        }

        static int Bgr(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        string shownIconKey;

        /// <summary>Redraws the icon everywhere after the theme, accent or icon choice changed.</summary>
        void RefreshAppIcon()
        {
            Theme.IconColors = cfg.IconColors();
            UpdateIconRow();
            string key = Theme.LogoKey;
            if (key == shownIconKey) return;
            shownIconKey = key;
            foreach (Form f in Application.OpenForms)
                try { f.Icon = Theme.AppIcon(); } catch { }
            var old = titleIcon;
            titleIcon = Theme.AppBitmap(Theme.S(20));
            if (old != null) old.Dispose();
            Invalidate(new Rectangle(0, 0, Theme.S(60), Theme.S(44)));
            if (mini != null) mini.RefreshIcon();
            tray.RefreshIcon();
            SyncShortcutIcons();
        }

        // ---- shortcuts: they keep their own icon, so point them at a copy of ours ----

        static int shortcutJob;

        /// <summary>Gives the app's shortcuts (desktop, Start menu, taskbar pins) the current icon. Runs in the background; the newest request wins.</summary>
        void SyncShortcutIcons()
        {
            int job = Interlocked.Increment(ref shortcutJob);
            bool shipped = Theme.LogoIsShipped;
            string key = Theme.LogoKey;
            byte[] ico = shipped ? null : Theme.IconFile();
            string exe = Application.ExecutablePath;
            var t = new Thread(() =>
            {
                Thread.Sleep(600);   // clicking through the presets: only the last one is written
                if (job != shortcutJob) return;
                try { WriteShortcutIcons(exe, shipped, key, ico); }
                catch (Exception ex) { Log.Info("Shortcut icons: " + ex.Message); }
            }) { IsBackground = true, Name = "Shortcut icons" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static void WriteShortcutIcons(string exe, bool shipped, string key, byte[] ico)
        {
            string iconLoc = exe + ",0";
            string dir = Settings.Folder;
            if (!shipped)
            {
                // a new file name for every look: Windows keeps old icons by file name
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "app-icon-" + key + ".ico");
                if (!File.Exists(file)) File.WriteAllBytes(file, ico);
                iconLoc = file + ",0";
            }
            int changed = 0;
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType != null)
            {
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    foreach (string lnk in ShortcutFiles())
                        try { if (SetShortcutIcon(shell, lnk, exe, iconLoc)) { changed++; ShellNotify(lnk); } }
                        catch { }
                }
                finally { try { Marshal.ReleaseComObject(shell); } catch { } }
            }
            // tidy up icon files that no shortcut uses any more
            try
            {
                string keep = shipped ? "" : "app-icon-" + key + ".ico";
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "app-icon-*.ico"))
                        if (!string.Equals(Path.GetFileName(f), keep, StringComparison.OrdinalIgnoreCase)) try { File.Delete(f); } catch { }
            }
            catch { }
            if (changed > 0) Log.Info("Shortcut icons updated: " + changed);
        }

        /// <summary>Where Windows keeps the shortcuts you see: Start menu, desktop, taskbar and Start pins.</summary>
        static System.Collections.Generic.IEnumerable<string> ShortcutFiles()
        {
            var dirs = new System.Collections.Generic.List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            };
            string pins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch");
            dirs.Add(pins);
            dirs.Add(Path.Combine(pins, @"User Pinned\TaskBar"));
            dirs.Add(Path.Combine(pins, @"User Pinned\StartMenu"));
            foreach (var d in dirs)
            {
                if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                string[] files;
                try { files = Directory.GetFiles(d, "*.lnk"); } catch { continue; }
                foreach (var f in files) yield return f;
            }
        }

        /// <summary>Points one shortcut at the icon, only if it opens this app. True when it changed.</summary>
        static bool SetShortcutIcon(object shell, string lnk, string exe, string iconLoc)
        {
            object sc = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            try
            {
                var t = sc.GetType();
                string target = t.InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string;
                if (string.IsNullOrEmpty(target) || !SamePath(target, exe)) return false;
                string now = t.InvokeMember("IconLocation", BindingFlags.GetProperty, null, sc, null) as string ?? "";
                if (string.Equals(now, iconLoc, StringComparison.OrdinalIgnoreCase)) return false;
                // a shortcut with no icon set shows the exe's own icon: leave it that way when we want that
                if (iconLoc == exe + ",0" && (now == "" || now == ",0")) return false;
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconLoc });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                return true;
            }
            finally { try { Marshal.ReleaseComObject(sc); } catch { } }
        }

        static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern void SHChangeNotify(int eventId, uint flags, string item1, IntPtr item2);

        /// <summary>Tells Explorer the shortcut changed, so it shows the new icon.</summary>
        static void ShellNotify(string path)
        {
            try { SHChangeNotify(0x00002000 /* SHCNE_UPDATEITEM */, 0x0005 /* SHCNF_PATHW */, path, IntPtr.Zero); } catch { }
        }

        /// <summary>The menu button: a small icon preview, the choice's name, and an arrow.</summary>
        class IconChoice : SkControl
        {
            Bitmap logo;
            Color la, lb;

            public void SetLogo(Color a, Color b)
            {
                int size = Theme.S(20);
                if (logo != null && la == a && lb == b && logo.Width == size) { Invalidate(); return; }
                la = a; lb = b;
                if (logo != null) logo.Dispose();
                logo = Theme.Logo(size, a, b);
                Invalidate();
            }

            protected override void Dispose(bool disposing) { if (disposing && logo != null) logo.Dispose(); base.Dispose(disposing); }
            protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

            protected override void Draw(Graphics g)
            {
                var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                if (pressed) r.Inflate(-Theme.SF(1), -Theme.SF(1));
                bool hot = hover && !Locked;
                using (var p = Theme.Round(r, 0))
                {
                    if (Backdrop.Active(this))
                    {
                        Theme.FillGlassHover(g, p, hot);
                        using (var pen = new Pen(hot ? Theme.Fade(Theme.Accent1, 0.55f) : Theme.Line, 1f)) g.DrawPath(pen, p);
                    }
                    else
                    {
                        using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                        using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, p);
                    }
                }
                float pad = Theme.SF(8);
                if (logo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(logo, pad, (Height - logo.Height) / 2f, logo.Width, logo.Height);
                }
                float tx = pad + Theme.SF(20) + Theme.SF(8);
                Theme.DrawText(g, Text, Theme.F(12f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(tx, 0, Width - tx - Theme.SF(26), Height), StringAlignment.Near);
                Glyphs.Draw(g, "down", Width - Theme.SF(15), Height / 2f, Theme.SF(12), Theme.Fade(Theme.Muted, Alpha));
            }
        }

        /// <summary>A square color button (clickable regions are square).</summary>
        class IconSwatch : SkControl
        {
            public Color Value = Color.White;

            protected override void Draw(Graphics g)
            {
                var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                if (pressed) r.Inflate(-Theme.SF(1), -Theme.SF(1));
                var inner = RectangleF.Inflate(r, -Theme.SF(4), -Theme.SF(4));
                bool hot = hover && !Locked;
                using (var p = Theme.Round(r, 0))
                {
                    if (Backdrop.Active(this)) Theme.FillGlassHover(g, p, hot);
                    else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                }
                using (var b = new SolidBrush(Value)) g.FillRectangle(b, inner);
                using (var pen = new Pen(hot ? Theme.Text : Theme.Line.A > 0 ? Theme.Mix(Theme.CardBorder, Theme.Text, 0.3f) : Theme.CardBorder, Theme.SF(hot ? 2f : 1f)))
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            }
        }
    }
}
