using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Image tab while it runs (tiles light up and count finds), and the capture key that saves
    // a box around the mouse without leaving the game.
    partial class MainForm
    {
        KeyCapture kcPic;
        Segmented segPicBox;
        bool imgLive;
        int imgLiveTick;

        void BuildImageLiveRows(Card more)
        {
            more.Add(new TextLabel { Text = "Capture key (works in your game)" }, 16, 120, 290, 30);
            kcPic = more.Add(new KeyCapture(), 316, 120, 140, 30);
            tips.SetToolTip(kcPic, "Press it anywhere to save a box around the mouse as a new picture (off until you turn it on)");
            more.Add(new TextLabel { Text = "Box around the mouse" }, 16, 158, 200, 32);
            segPicBox = more.Add(new Segmented("Small", "Medium", "Large"), 236, 158, 220, 32);
            segPicBox.Tooltips = Settings.PicBoxPx.Select(p => p + " × " + p + " pixels").ToArray();
            segPicBox.SelectedIndex = cfg.PicBox;
            segPicBox.Changed += (s, e) => { cfg.PicBox = segPicBox.SelectedIndex; cfg.Save(); };
        }

        /// <summary>The capture key: saves a box around the mouse into the folder you're viewing.</summary>
        void QuickPicture()
        {
            int size = Settings.PicBoxPx[Math.Max(0, Math.Min(2, cfg.PicBox))];
            var p = Cursor.Position;
            var r = Rectangle.Intersect(new Rectangle(p.X - size / 2, p.Y - size / 2, size, size), SystemInformation.VirtualScreen);
            if (r.Width < 4 || r.Height < 4) return;
            try
            {
                string dir = AddFolder();
                string name = FreeName(dir, "Quick", ".png");
                using (var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
                    bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                }
                cfg.SetImgOn(name, false);   // never clicked by surprise in the middle of a run
                cfg.Save();
                Marker.Ping(p);
                if (!ClickEngine.IsRunning) RefreshTargets();
                Flash("Saved \"" + name + "\" (" + r.Width + " × " + r.Height + "). Trim it and turn it on in the Image tab.");
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
        }

        /// <summary>Every tick: while finding pictures, light up the one on screen and count finds on each tile.</summary>
        void UpdateImageLive(bool running)
        {
            if (tileGrid == null) return;
            bool live = running && segMode.SelectedIndex == 3 && !runMacro;
            if (live)
            {
                if (!imgLive) { imgLive = true; picNotes.Clear(); tileGrid.Live = true; }
                if (Environment.TickCount - imgLiveTick < 250) return;
                imgLiveTick = Environment.TickCount;
                string fn; Point fp; int fms;
                ClickEngine.GetFindStatus(out fn, out fp, out fms);
                var counts = ClickEngine.FindCounts();
                foreach (var t in tileGrid.Items)
                {
                    int[] c;
                    bool has = counts.TryGetValue(t.Name, out c);
                    if (!ActiveForSearch(t)) { picNotes.Remove(t.Path); continue; }
                    if (fn != null && string.Equals(fn, t.Name, StringComparison.OrdinalIgnoreCase))
                        picNotes[t.Path] = new PicNote { Text = "Found now" + (has ? " · ×" + c[0] : ""), Kind = 1 };
                    else if (has)
                        picNotes[t.Path] = new PicNote { Text = "×" + c[0] + " · " + Ago(Environment.TickCount - c[1]), Kind = 3 };
                    else
                        picNotes[t.Path] = new PicNote { Text = "Not seen yet", Kind = 2 };
                }
                tileGrid.Invalidate();
                string k = LookKey();
                string where = k == "window" ? "the window in front" : k == "box" ? "your box" : k == "all" ? (PointMap.Screens.Length > 1 ? "all screens" : "the screen") : "screen " + k.Substring(7);
                long f = ClickEngine.Finds;
                imgInfo.Text = "Watching " + where + " · " + fms + " ms a look · " + f.ToString("#,##0") + (f == 1 ? " find" : " finds") + (fn != null ? ". Sees \"" + fn + "\"." : ".");
                imgInfo.IsLink = false;
                imgInfo.Color = Theme.Accent2;
                imgInfo.Invalidate();
            }
            else if (imgLive)
            {
                // the run ended: keep this run's counts on the tiles
                imgLive = false;
                tileGrid.Live = false;
                var counts = ClickEngine.FindCounts();
                foreach (var t in tileGrid.Items)
                {
                    int[] c;
                    if (counts.TryGetValue(t.Name, out c)) picNotes[t.Path] = new PicNote { Text = "×" + c[0] + " last run", Kind = 3 };
                    else picNotes.Remove(t.Path);
                }
                RefreshImgSummary();
                tileGrid.Invalidate();
            }
        }

        static string Ago(int ms)
        {
            ms = Math.Max(0, ms);
            if (ms < 1500) return "just now";
            if (ms < 60000) return (ms / 1000) + " s ago";
            return (ms / 60000) + " min ago";
        }
    }
}
