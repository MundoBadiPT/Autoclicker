using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // A picture's details, in place of the grid: click spot, trim and erase, what to do when found,
    // its own match level, a cooldown, and "must be on screen for".
    partial class MainForm
    {
        ScrollPanel detScroll;
        Template detT;
        PicEditor picEd;
        TextLabel detTitle, edHint, actHint, areaHint;
        Segmented segEdMode, segAction, segPicLevel, segPicArea;
        PillButton btnBack, btnEdUndo, btnEdSave, btnPicKey, btnPicRename, btnPicMove, btnPicRecap, btnPicArea, btnPicAreaShow;
        Stepper stepCool, stepStable;
        bool edDirty, detSyncing;
        Action<int> picKeyCap;   // waiting for the key a picture should press

        static readonly string[] EdHints =
        {
            "Click where it should click. Right-click puts it back in the middle.",
            "Drag a box around the part to keep. The rest is cut off.",
            "Paint over parts that change, like a timer or a background. They're ignored when matching."
        };

        void BuildImageDetails(Page pg)
        {
            detScroll = At(pg, new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            detScroll.Visible = false;
            detScroll.ContentHeight = 822;
            var page = detScroll.Content;

            var card = At(page, new Card { Title = "PICTURE" }, 0, 0, 472, 330, Theme.Bg);
            btnBack = card.Add(new PillButton { Text = "Back", Icon = "left" }, 16, 32, 150, 36);
            btnBack.FontPx = 12.5f;
            btnBack.Pressed += (s, e) => ClosePictureDetails();
            tips.SetToolTip(btnBack, "Back to the grid (Esc). Edits are saved.");
            detTitle = card.Add(new TextLabel { TextFont = Theme.F(14f, true) }, 178, 32, 278, 36);
            picEd = card.Add(new PicEditor(), 16, 76, 440, 168);
            picEd.SpotChanged += () => { var o = cfg.Opt(detT.Name).Clone(); o.SpotX = picEd.Spot.X; o.SpotY = picEd.Spot.Y; cfg.SetOpt(detT.Name, o); cfg.Save(); UpdateDetHint(); };
            picEd.Edited += () => { edDirty = true; UpdateDetButtons(); };
            segEdMode = card.Add(new Segmented("Click spot", "Trim", "Erase"), 16, 252, 250, 34);
            segEdMode.Changed += (s, e) => { picEd.Mode = segEdMode.SelectedIndex; picEd.Invalidate(); UpdateDetHint(); };
            btnEdUndo = card.Add(new PillButton { Text = "Undo", Icon = "undo" }, 272, 252, 88, 34);
            btnEdSave = card.Add(new PillButton { Text = "Save", Primary = true }, 366, 252, 90, 34);
            btnEdUndo.Pressed += (s, e) => { picEd.Undo(); edDirty = picEd.CanUndo; UpdateDetButtons(); };
            btnEdSave.Pressed += (s, e) => SavePictureEdits(true);
            edHint = card.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true }, 16, 290, 440, 34);

            // its own part of the screen
            var look = At(page, new Card { Title = "WHERE TO LOOK FOR IT" }, 0, 342, 472, 120, Theme.Bg);
            segPicArea = look.Add(new Segmented("Where the tab looks", "Its own box"), 16, 34, 262, 34);
            segPicArea.Tooltips = new[] { "Look for it wherever the Image tab looks (Look in)", "Look for it only inside a box you draw. Faster, and no clicks on look-alikes elsewhere." };
            btnPicArea = look.Add(new PillButton { Text = "Draw its box", Icon = "crosshair" }, 284, 34, 172, 34);
            btnPicArea.FontPx = 12.5f;
            tips.SetToolTip(btnPicArea, "Drag a box over the part of the screen where this picture shows up");
            areaHint = look.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true }, 16, 74, 300, 38);
            btnPicAreaShow = look.Add(new PillButton { Text = "Show me", Icon = "eye" }, 322, 76, 134, 32);
            btnPicAreaShow.FontPx = 12.5f;
            tips.SetToolTip(btnPicAreaShow, "Flashes a frame on your screen around where it looks for this picture");
            segPicArea.Changed += (s, e) =>
            {
                if (detSyncing || detT == null) return;
                if (segPicArea.SelectedIndex == 0) EditOpt(o => o.Area = Rectangle.Empty);
                else if (cfg.Opt(detT.Name).Area.IsEmpty) PickPictureArea();
            };
            btnPicArea.Pressed += (s, e) => PickPictureArea();
            btnPicAreaShow.Pressed += (s, e) =>
            {
                if (detT == null) return;
                var o = cfg.Opt(detT.Name);
                if (o.Area.IsEmpty) ShowLookArea(); else AreaFlash.Show(o.Area, "\"" + detT.Name + "\"");
            };

            var act = At(page, new Card { Title = "WHEN IT'S FOUND" }, 0, 474, 472, 242, Theme.Bg);
            segAction = act.Add(new Segmented("Default", "Left", "Right", "Double", "Move", "Key"), 16, 34, 440, 34);
            segAction.FontPx = 11.5f;
            segAction.Tooltips = new[] { "Do what the Click tab says", "Left click", "Right click", "Double click", "Only move the mouse there", "Press a key (the mouse stays)" };
            actHint = act.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true }, 16, 74, 270, 36);
            btnPicKey = act.Add(new PillButton { Text = "Pick a key" }, 292, 76, 164, 32);
            btnPicKey.Pressed += (s, e) => PickPictureKey();
            act.Add(new TextLabel { Text = "Match" }, 16, 116, 200, 32);
            segPicLevel = act.Add(new Segmented("Tab's", "Exact", "Close", "Loose"), 236, 116, 220, 32);
            tips.SetToolTip(segPicLevel, "Tab's: use the Match setting of the Image tab. Or pick one just for this picture.");
            act.Add(new TextLabel { Text = "Wait before clicking it again (s)" }, 16, 156, 270, 32);
            stepCool = act.Add(new Stepper { Decimals = 1 }, 292, 156, 164, 32);
            stepCool.SetRange(0, 3600);
            stepCool.StepFn = v => v < 5 ? 0.5 : v < 60 ? 5 : 30;
            tips.SetToolTip(stepCool, "After clicking it, ignore this picture for this long (others are still found)");
            act.Add(new TextLabel { Text = "Must be on screen for (ms)" }, 16, 196, 270, 32);
            stepStable = act.Add(new Stepper(), 292, 196, 164, 32);
            stepStable.SetRange(0, 60000);
            stepStable.StepFn = v => v < 500 ? 50 : 250;
            tips.SetToolTip(stepStable, "Only click it once it has stayed in place this long. Skips things that flash by.");

            segAction.Changed += (s, e) => { if (detSyncing) return; EditOpt(o => o.Action = segAction.SelectedIndex); if (segAction.SelectedIndex == 5 && cfg.Opt(detT.Name).Vk == 0) PickPictureKey(); };
            segPicLevel.Changed += (s, e) => { if (!detSyncing) EditOpt(o => o.Level = segPicLevel.SelectedIndex - 1); };
            stepCool.ValueChanged += (s, e) => { if (!detSyncing) EditOpt(o => o.CooldownMs = (int)Math.Round(stepCool.Value * 1000)); };
            stepStable.ValueChanged += (s, e) => { if (!detSyncing) EditOpt(o => o.StableMs = (int)stepStable.Value); };

            var file = At(page, new Card { Title = "FILE" }, 0, 728, 472, 82, Theme.Bg);
            btnPicRename = file.Add(new PillButton { Text = "Rename", Icon = "pencil" }, 16, 34, 140, 36);
            btnPicMove = file.Add(new PillButton { Text = "Move", Icon = "folder" }, 162, 34, 140, 36);
            btnPicRecap = file.Add(new PillButton { Text = "Capture again", Icon = "crosshair" }, 308, 34, 148, 36);
            btnPicRename.Pressed += (s, e) => { SavePictureEdits(false); ReopenDetails(RenamePicture(detT)); };
            btnPicMove.Pressed += (s, e) => { SavePictureEdits(false); ShowTargetMenu(detT, btnPicMove, new Point(0, btnPicMove.Height)); };
            btnPicRecap.Pressed += (s, e) => RecapturePicture();
            tips.SetToolTip(btnPicRecap, "Drag a new box on screen. The picture keeps its name and settings.");
        }

        /// <summary>Drag a box on screen: this picture is looked for only in there.</summary>
        void PickPictureArea()
        {
            if (detT == null || ClickEngine.IsRunning) return;
            var t = detT;
            Bitmap c2 = null;
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap c;
                var rr = PickOverlay.PickRegion("Drag a box where \"" + t.Name + "\" shows up. It's looked for only in there.     Esc to cancel", false, out c);
                c2 = c;
                return rr;
            });
            if (c2 != null) c2.Dispose();
            if (detT != t) return;
            if (r.HasValue && r.Value.Width >= 4 && r.Value.Height >= 4)
            {
                if (r.Value.Width < t.W || r.Value.Height < t.H) Flash("That box is smaller than the picture (" + t.W + " × " + t.H + "). Draw a bigger one.");
                else { EditOpt(o => o.Area = r.Value); Flash("\"" + t.Name + "\" is looked for only in your box: " + r.Value.Width + " × " + r.Value.Height); }
            }
            SyncPicArea();
        }

        void SyncPicArea()
        {
            if (detT == null || segPicArea == null) return;
            var o = cfg.Opt(detT.Name);
            detSyncing = true;
            segPicArea.SelectedIndex = o.Area.IsEmpty ? 0 : 1;
            detSyncing = false;
            btnPicArea.Text = o.Area.IsEmpty ? "Draw its box" : "Redraw its box";
            btnPicArea.Invalidate();
            if (o.Area.IsEmpty)
                areaHint.Text = "Looks where the Image tab looks. Draw a box to look only where this picture shows up.";
            else
            {
                string k = LookKey();
                var both = k == "window" ? o.Area : Rectangle.Intersect(o.Area, SearchArea());
                areaHint.Text = both.Width < detT.W || both.Height < detT.H
                    ? "Its box is outside where the tab looks (Look in). It won't be found. Redraw it or change Look in."
                    : "Only in its box: " + o.Area.Width + " × " + o.Area.Height + " at " + o.Area.X + ", " + o.Area.Y + ". Smaller is faster.";
            }
            areaHint.Color = !o.Area.IsEmpty && areaHint.Text.StartsWith("Its box is outside") ? Color.FromArgb(248, 113, 113) : Theme.Muted;
            areaHint.Invalidate();
        }

        void EditOpt(Action<PicOpt> change)
        {
            if (detT == null) return;
            var o = cfg.Opt(detT.Name).Clone();
            change(o);
            cfg.SetOpt(detT.Name, o);
            cfg.Save();
            UpdateDetHint();
            tileGrid.Invalidate();
        }

        void OpenPictureDetails(Template t)
        {
            if (ClickEngine.IsRunning || t == null) return;
            detT = t;
            Bitmap copy = null;
            try
            {
                byte[] bytes = File.ReadAllBytes(t.Path);
                using (var src = new Bitmap(new MemoryStream(bytes)))
                {
                    copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(copy))
                    {
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
                    }
                }
            }
            catch (Exception ex) { if (copy != null) copy.Dispose(); Flash("Couldn't open the picture: " + ex.Message); return; }
            picEd.Pic = copy;
            var o = cfg.Opt(t.Name);
            picEd.Spot = new Point(o.SpotX, o.SpotY);
            edDirty = false;
            segEdMode.SelectedIndex = 0;
            picEd.Mode = 0;
            segEdMode.Locked = t.IsColor;
            detSyncing = true;
            segAction.SelectedIndex = o.Action;
            segPicLevel.SelectedIndex = o.Level + 1;
            stepCool.Value = o.CooldownMs / 1000.0;
            stepStable.Value = o.StableMs;
            detSyncing = false;
            detTitle.Text = t.Name;
            detTitle.Invalidate();
            UpdateDetHint();
            UpdateDetButtons();
            SyncPicArea();
            detScroll.Visible = true;
            detScroll.BringToFront();
            imgScroll.Visible = false;
        }

        /// <summary>After a rename or move: show the same picture again, at its new path.</summary>
        void ReopenDetails(string path)
        {
            if (path == null || !detScroll.Visible) return;
            var now = targets.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            if (now != null) OpenPictureDetails(now);
        }

        void ClosePictureDetails()
        {
            if (detScroll == null || !detScroll.Visible) return;
            SavePictureEdits(false);
            detScroll.Visible = false;
            imgScroll.Visible = true;
            picPickCancel();
            detT = null;
            picEd.Pic = null;
            RefreshTargets();
        }

        void picPickCancel() { if (picKeyCap != null) { picKeyCap = null; btnPicKey.Text = KeyText(); btnPicKey.Invalidate(); } }

        string KeyText()
        {
            int vk = detT == null ? 0 : cfg.Opt(detT.Name).Vk;
            return vk == 0 ? "Pick a key" : "Key: " + Settings.KeyName(vk);
        }

        void PickPictureKey()
        {
            if (detT == null || ClickEngine.IsRunning) return;
            btnPicKey.Text = "Press a key...";
            btnPicKey.Invalidate();
            var t = detT;
            picKeyCap = vk =>
            {
                picKeyCap = null;
                if (vk == 0x1B || detT != t) { btnPicKey.Text = KeyText(); btnPicKey.Invalidate(); return; }   // Esc cancels
                EditOpt(o => { o.Vk = vk; o.Action = 5; });
                detSyncing = true; segAction.SelectedIndex = 5; detSyncing = false;
                btnPicKey.Text = KeyText();
                btnPicKey.Invalidate();
            };
        }

        void UpdateDetHint()
        {
            if (detT == null) return;
            edHint.Text = detT.IsColor ? "A color: it's clicked in the middle of the colored area." : EdHints[Math.Max(0, Math.Min(2, picEd.Mode))];
            edHint.Invalidate();
            var o = cfg.Opt(detT.Name);
            string click = (cfg.Button == 1 ? "Right" : cfg.Button == 2 ? "Middle" : "Left") + (cfg.Double ? " double" : "") + " click";
            actHint.Text = o.Action == 0 ? "As the Click tab says: " + click.ToLower() + "."
                         : o.Action == 4 ? "Only moves the mouse there."
                         : o.Action == 5 ? (o.Vk == 0 ? "Pick the key to press." : "Presses " + Settings.KeyName(o.Vk) + ". The mouse stays put.")
                         : "Clicks " + (o.SpotX >= 0 ? "your spot" : "the middle") + " of the picture.";
            actHint.Invalidate();
            btnPicKey.Visible = o.Action == 5;
            btnPicKey.Text = picKeyCap != null ? "Press a key..." : KeyText();
            btnPicKey.Invalidate();
        }

        void UpdateDetButtons()
        {
            btnEdUndo.Locked = !picEd.CanUndo;
            btnEdSave.Locked = !edDirty;
            btnEdUndo.Invalidate(); btnEdSave.Invalidate();
        }

        /// <summary>Writes trims and erases to the file. The first version is kept in "Picture backups".</summary>
        void SavePictureEdits(bool say)
        {
            if (detT == null || !edDirty || picEd.Pic == null) return;
            try
            {
                BackupPicture(detT);
                string dest = Path.ChangeExtension(detT.Path, ".png");
                picEd.Pic.Save(dest, ImageFormat.Png);
                if (!string.Equals(dest, detT.Path, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(detT.Path); } catch { } detT.Path = dest; }
                var o = cfg.Opt(detT.Name).Clone();
                o.SpotX = picEd.Spot.X; o.SpotY = picEd.Spot.Y;
                cfg.SetOpt(detT.Name, o);
                cfg.Save();
                edDirty = false;
                UpdateDetButtons();
                if (say) Flash("Saved \"" + detT.Name + "\". The first version is in Picture backups.");
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
        }

        static void BackupPicture(Template t)
        {
            try
            {
                string dir = Path.Combine(AppInfo.DataDir, "Picture backups", t.Group ?? "");
                Directory.CreateDirectory(dir);
                string b = Path.Combine(dir, Path.GetFileName(t.Path));
                if (!File.Exists(b)) File.Copy(t.Path, b);
            }
            catch { }
        }

        void RecapturePicture()
        {
            if (detT == null || ClickEngine.IsRunning) return;
            var t = detT;
            Bitmap crop = null;
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap c;
                var rr = PickOverlay.PickRegion("Drag a new box around \"" + t.Name + "\".     Esc to cancel", true, out c);
                crop = c;
                return rr;
            });
            if (!r.HasValue || crop == null) return;
            try
            {
                BackupPicture(t);
                string dest = Path.ChangeExtension(t.Path, ".png");
                crop.Save(dest, ImageFormat.Png);
                if (!string.Equals(dest, t.Path, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(t.Path); } catch { } }
                var o = cfg.Opt(t.Name).Clone();
                if (o.SpotX >= crop.Width || o.SpotY >= crop.Height) { o.SpotX = -1; o.SpotY = -1; }
                cfg.SetOpt(t.Name, o);
                cfg.Save();
                edDirty = false;
                RefreshTargets();
                var now = targets.FirstOrDefault(x => string.Equals(x.Path, dest, StringComparison.OrdinalIgnoreCase));
                if (now != null) OpenPictureDetails(now);
                Flash("Captured \"" + t.Name + "\" again. The old version is in Picture backups.");
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
            finally { crop.Dispose(); }
        }

        /// <summary>The small line on a tile: what happens when it's found, if it isn't the usual click.</summary>
        string OptLine(Template t)
        {
            var o = cfg.Opt(t.Name);
            if (o.IsDefault) return null;
            var parts = new List<string>();
            if (o.Action == 1) parts.Add("Left click");
            else if (o.Action == 2) parts.Add("Right click");
            else if (o.Action == 3) parts.Add("Double click");
            else if (o.Action == 4) parts.Add("Just moves");
            else if (o.Action == 5) parts.Add(o.Vk == 0 ? "Pick a key" : "Press " + Settings.KeyName(o.Vk));
            if (!o.Area.IsEmpty) parts.Add("own box");
            if (o.SpotX >= 0 && o.Action != 5) parts.Add("own spot");
            if (o.Level >= 0) parts.Add(new[] { "Exact", "Close", "Loose" }[o.Level]);
            if (o.CooldownMs > 0) parts.Add((o.CooldownMs / 1000.0).ToString("0.#") + " s wait");
            if (o.StableMs > 0) parts.Add("steady " + o.StableMs + " ms");
            return string.Join(" · ", parts.Take(2));
        }
    }
}
