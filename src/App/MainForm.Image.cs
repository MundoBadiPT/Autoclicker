using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Image tab: a grid of pictures (click to turn on, drag to order), folder chips,
    // Capture / Paste / Import / Test all, where to look (a screen, the window in front, a box), and More options.
    partial class MainForm
    {
        ScrollPanel imgScroll;
        TileGrid tileGrid;
        FolderChips folderChips;
        ScreenMap screenMap;
        Segmented segLook, segScan;
        TextLabel lookInfo;
        PillButton btnPaste, btnImportPic, btnTestAll;
        Card cardImgMore;
        Stepper stepImgAfter;
        string[] lookKeys = new string[0];
        readonly Dictionary<string, PicNote> picNotes = new Dictionary<string, PicNote>(StringComparer.OrdinalIgnoreCase);
        const float ImgWhereY = 412, ImgWhereH = 334;

        void BuildImagePage(Page pg)
        {
            imgScroll = At(pg, new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            var page = imgScroll.Content;

            // ---- the pictures
            var card = At(page, new Card { Title = "PICTURES TO FIND" }, 0, 0, 472, 400, Theme.Bg);
            imgInfo = card.Add(new TextLabel { TextFont = Theme.F(12.5f), Color = Theme.Muted, Wrap = true }, 16, 32, 440, 38);
            imgInfo.Pressed += (s, e) => { if (imgInfo.IsLink && !ClickEngine.IsRunning) { segMode.SelectedIndex = 3; RefreshImgSummary(); } };
            btnCapture = card.Add(new PillButton { Text = "Capture", Icon = "crosshair", Primary = true }, 16, 74, 146, 38);
            btnPaste = card.Add(new PillButton { Text = "Paste" }, 168, 74, 86, 38);
            btnImportPic = card.Add(new PillButton { Text = "Import", Icon = "import" }, 260, 74, 92, 38);
            btnTestAll = card.Add(new PillButton { Text = "Test all", Icon = "search" }, 358, 74, 98, 38);
            foreach (var b in new[] { btnCapture, btnPaste, btnImportPic, btnTestAll }) b.FontPx = 12.5f;
            tips.SetToolTip(btnCapture, "Drag a box around what to find, or click once to pick a single color");
            tips.SetToolTip(btnPaste, "Paste a picture you copied, like a screenshot (Ctrl+V)");
            tips.SetToolTip(btnImportPic, "Add picture files from your PC");
            tips.SetToolTip(btnTestAll, "Look at the screen now and mark each picture Found or Not on screen");
            btnCapture.Pressed += (s, e) => CaptureTarget();
            btnPaste.Pressed += (s, e) => PastePicture();
            btnImportPic.Pressed += (s, e) => ImportPictures();
            btnTestAll.Pressed += (s, e) => TestAllPictures();

            folderChips = card.Add(new FolderChips(), 16, 120, 440, 30);
            folderChips.Picked += k => SelectGroup(k);
            folderChips.NewFolder += () => NewFolder(null);
            folderChips.MoreMenu += p => ShowGroupMenu(folderChips, p);
            folderChips.ChipMenu += (k, p) => ShowChipMenu(k, p);
            tips.SetToolTip(folderChips, "Show one folder. Capturing puts the picture in the folder you're viewing.");

            tileGrid = card.Add(new TileGrid
            {
                EmptyText = "Nothing to find yet.\nPress Capture and drag a box around it, paste a screenshot, or import picture files."
            }, 16, 158, 440, 228);
            tileGrid.IsOn = t => cfg.IsImgOn(t.Name);
            tileGrid.Order = t => SearchOrder(t);
            tileGrid.Sub = t => TileSub(t);
            tileGrid.Note = t => { PicNote n; return picNotes.TryGetValue(t.Path ?? "", out n) ? n : null; };
            tileGrid.Toggle += t => TogglePicture(t);
            tileGrid.Menu += (t, p) => ShowTargetMenu(t, tileGrid, p);
            tileGrid.Moved += (a, b) => MovePicture(a, b);
            tileGrid.AccessibleName = "Pictures";

            // ---- where and how
            var where = At(page, new Card { Title = "WHERE AND HOW" }, 0, ImgWhereY, 472, ImgWhereH, Theme.Bg);
            BuildLookSeg(where);
            screenMap = where.Add(new ScreenMap(), 16, 110, 200, 96);
            screenMap.ScreenClicked += i => { if (i < PointMap.ScreenNumbers.Length) SetLook("screen:" + PointMap.ScreenNumbers[i]); };
            tips.SetToolTip(screenMap, "Click a screen to look only there");
            lookInfo = where.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true }, 228, 108, 228, 56);
            btnArea = where.Add(new PillButton { Text = "Draw a box", Icon = "crosshair" }, 228, 170, 228, 36);
            btnArea.FontPx = 12.5f;
            tips.SetToolTip(btnArea, "Drag a box over the part of the screen to look in (faster)");
            btnArea.Pressed += (s, e) => PickSearchArea();

            where.Add(new TextLabel { Text = "Match" }, 16, 216, 200, 32);
            segLevel = where.Add(new Segmented("Exact", "Close", "Loose"), 236, 216, 220, 32);
            where.Add(new TextLabel { Text = "When found" }, 16, 254, 200, 32);
            segOnce = where.Add(new Segmented("Click once", "Keep clicking"), 236, 254, 220, 32);
            var lblRet = where.Add(new TextLabel { Text = "Put mouse back after clicking", IsLink = true }, 16, 292, 300, 30);
            tglReturn = where.Add(new ToggleSwitch(), 412, 295, 44, 24);
            lblRet.Pressed += (s, e) => { if (!tglReturn.Locked) tglReturn.Checked = !tglReturn.Checked; };
            tips.SetToolTip(segLevel, "Exact: same pixels.  Close: small color changes are OK.  Loose: allows more differences.");
            tips.SetToolTip(segOnce, "Click once: one click each time it appears.  Keep clicking: clicks at your speed while it's visible.");
            tips.SetToolTip(tglReturn, "Your mouse jumps to the picture, clicks, and comes straight back");
            segLevel.Changed += (s, e) => { cfg.ImgLevel = segLevel.SelectedIndex; picNotes.Clear(); tileGrid.Invalidate(); };
            segOnce.Changed += (s, e) => { cfg.ImgOnce = segOnce.SelectedIndex == 0; RefreshImgSummary(); };
            tglReturn.Changed += (s, e) => cfg.ImgReturn = tglReturn.Checked;

            // ---- more (folded away)
            cardImgMore = At(page, new Card { Title = "MORE OPTIONS", Foldable = true, OpenHeight = 204 }, 0, ImgWhereY + ImgWhereH + 12, 472, 204, Theme.Bg);
            cardImgMore.Add(new TextLabel { Text = "Look at the screen" }, 16, 40, 200, 32);
            segScan = cardImgMore.Add(new Segmented("Fast", "Normal", "Light"), 236, 40, 220, 32);
            tips.SetToolTip(segScan, "Fast: looks again right away (more CPU).  Normal: about 15 times a second.  Light: 4 times a second, easy on your PC.");
            cardImgMore.Add(new TextLabel { Text = "Wait after a click (ms)" }, 16, 80, 210, 32);
            stepImgAfter = cardImgMore.Add(new Stepper(), 292, 80, 164, 32);
            stepImgAfter.SetRange(0, 600000);
            stepImgAfter.StepFn = v => v < 100 ? 10 : v < 1000 ? 50 : 250;
            tips.SetToolTip(stepImgAfter, "With Click once: rest this long after each click before looking again");
            segScan.Changed += (s, e) => { cfg.ImgScan = segScan.SelectedIndex; RefreshImgMoreSummary(); };
            stepImgAfter.ValueChanged += (s, e) => { cfg.ImgAfterMs = (int)stepImgAfter.Value; RefreshImgMoreSummary(); };
            BuildImageLiveRows(cardImgMore);
            cardImgMore.Folded = (cfg.ClickFolds & 32) == 0;   // folded unless you opened it
            cardImgMore.FoldChanged += (s, e) =>
            {
                cfg.ClickFolds = cardImgMore.Folded ? cfg.ClickFolds & ~32 : cfg.ClickFolds | 32;
                cfg.Save();
                LayoutImagePage();
            };
            LayoutImagePage();
            BuildImageDetails(pg);

            try
            {
                Directory.CreateDirectory(Template.Folder);
                watcher = new FileSystemWatcher(Template.Folder)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
                    IncludeSubdirectories = true,
                    SynchronizingObject = this
                };
                FileSystemEventHandler h = (s, e) => { watchTimer.Stop(); watchTimer.Start(); };
                watcher.Created += h; watcher.Deleted += h; watcher.Changed += h;
                watcher.Renamed += (s, e) => { watchTimer.Stop(); watchTimer.Start(); };
                watcher.EnableRaisingEvents = true;
            }
            catch { }
            watchTimer.Tick += (s, e) => { watchTimer.Stop(); if (!ClickEngine.IsRunning) RefreshTargets(); };
        }

        void LayoutImagePage()
        {
            if (imgScroll == null) return;
            cardImgMore.Height = Theme.S(cardImgMore.WantHeight);
            imgScroll.ContentHeight = ImgWhereY + ImgWhereH + 12 + cardImgMore.WantHeight + 12;
        }

        /// <summary>The Look in choices: All screens, each screen (up to 3), Window, Box. Rebuilt when screens change.</summary>
        void BuildLookSeg(Card where)
        {
            var nums = PointMap.ScreenNumbers;
            var keys = new List<string> { "all" };
            var labels = new List<string> { nums.Length > 1 ? "All screens" : "Whole screen" };
            if (nums.Length > 1)
                foreach (var n in nums.Take(3)) { keys.Add("screen:" + n); labels.Add("Screen " + n); }
            keys.Add("window"); labels.Add("Window");
            keys.Add("box"); labels.Add("Box");
            lookKeys = keys.ToArray();
            where.Add(new TextLabel { Text = "Look in" }, 16, 32, 200, 30);
            segLook = where.Add(new Segmented(labels.ToArray()), 16, 66, 440, 34);
            segLook.FontPx = 12f;
            segLook.Tooltips = lookKeys.Select(k => k == "all" ? "Look on every screen" : k == "window" ? "Look only inside the window in front (your game), wherever it is"
                                                   : k == "box" ? "Look only inside a box you draw" : "Look only on this screen").ToArray();
            segLook.Changed += (s, e) =>
            {
                string k = lookKeys[Math.Max(0, Math.Min(lookKeys.Length - 1, segLook.SelectedIndex))];
                if (k == LookKey()) return;
                if (k == "box" && cfg.ImgArea.IsEmpty) { PickSearchArea(); return; }
                SetLook(k);
            };
        }

        /// <summary>Where to look, with older settings (a box or the whole screen) read the same as before.</summary>
        string LookKey()
        {
            string k = cfg.ImgLook ?? "";
            if (k.Length == 0) k = cfg.ImgUseArea && !cfg.ImgArea.IsEmpty ? "box" : "all";
            if (k == "box" && cfg.ImgArea.IsEmpty) k = "all";
            if (k.StartsWith("screen:") && ScreenByNumber(k.Substring(7)).IsEmpty) k = "all";   // that screen is unplugged
            return k;
        }

        static Rectangle ScreenByNumber(string n)
        {
            var nums = PointMap.ScreenNumbers;
            var s = PointMap.Screens;
            for (int i = 0; i < nums.Length && i < s.Length; i++) if (nums[i] == n) return s[i];
            return Rectangle.Empty;
        }

        void SetLook(string k)
        {
            cfg.ImgLook = k;
            cfg.ImgUseArea = k == "box";   // older versions understand "box" and "whole screen"
            SyncLookUi();
            RefreshTargets();
            CollectSettings(); cfg.Save();
        }

        void SyncLookUi()
        {
            if (segLook == null) return;
            string k = LookKey();
            int i = Array.IndexOf(lookKeys, k);
            if (i < 0) i = 0;
            if (segLook.SelectedIndex != i) segLook.SelectedIndex = i;
            screenMap.AreaIsWindow = k == "window";
            screenMap.Area = k == "window" ? Rectangle.Empty : SearchArea();
            screenMap.Invalidate();
            var a = SearchArea();
            lookInfo.Text = k == "window" ? "Looks inside the window in front, wherever it is. Click your game before starting."
                          : k == "box" ? "Looks in your box: " + a.Width + " × " + a.Height + ". Smaller areas are faster."
                          : k == "all" ? "Looks on " + (PointMap.Screens.Length > 1 ? "every screen" : "the whole screen") + ": " + a.Width + " × " + a.Height + "."
                          : "Looks on screen " + k.Substring(7) + ": " + a.Width + " × " + a.Height + ".";
            lookInfo.Invalidate();
            btnArea.Text = k == "box" ? "Draw the box again" : "Draw a box";
            btnArea.Invalidate();
        }

        Rectangle SearchArea()
        {
            string k = LookKey();
            if (k == "box") return cfg.ImgArea;
            if (k.StartsWith("screen:")) return ScreenByNumber(k.Substring(7));
            return SystemInformation.VirtualScreen;
        }

        void PickSearchArea()
        {
            if (ClickEngine.IsRunning) return;
            Bitmap c2 = null;
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap c;
                var rr = PickOverlay.PickRegion("Drag a box over the part of the screen to look in.     Esc to cancel", false, out c);
                c2 = c;
                return rr;
            });
            if (c2 != null) c2.Dispose();
            if (r.HasValue)
            {
                cfg.ImgArea = r.Value;
                SetLook("box");
                Flash("Looking in a box: " + r.Value.Width + " × " + r.Value.Height);
            }
            else SyncLookUi();
        }

        void SyncImageUi()
        {
            if (segScan == null) return;
            segScan.SelectedIndex = cfg.ImgScan;
            stepImgAfter.Value = cfg.ImgAfterMs;
            SyncLookUi();
            RefreshImgMoreSummary();
        }

        void RefreshImgMoreSummary()
        {
            if (cardImgMore == null) return;
            string scan = new[] { "Fast looks", "Normal looks", "Light looks" }[Math.Max(0, Math.Min(2, cfg.ImgScan))];
            cardImgMore.Summary = scan + (cfg.ImgAfterMs > 0 ? " · wait " + (cfg.ImgAfterMs < 1000 ? cfg.ImgAfterMs + " ms" : (cfg.ImgAfterMs / 1000.0).ToString("0.##") + " s") : " · no wait")
                                + (cfg.HkPicture != 0 ? " · key " + Settings.KeyName(cfg.HkPicture) : "");
            cardImgMore.Invalidate();
        }

        // ---- the list of pictures

        void RefreshTargets()
        {
            if (tileGrid == null) return;
            var old = targets;
            var loaded = Template.LoadAll(old);   // unchanged pictures are reused, not read from disk again
            cfg.MigrateImgEnabled(loaded.Select(t => t.Name));
            targets = SortBySearchOrder(loaded);
            if (cfg.ImgGroup.Length > 0 && cfg.ImgGroup != Template.HiddenGroup && !targets.Any(t => t.Group == cfg.ImgGroup) && !Template.Groups().Contains(cfg.ImgGroup))
                cfg.ImgGroup = "";   // the folder we were viewing is gone
            tileGrid.SetItems(targets.Where(InView).ToList());
            tileGrid.Locked = ClickEngine.IsRunning;
            var kept = new HashSet<Template>(targets);
            foreach (var o in old)
                if (!kept.Contains(o))
                {
                    if (o.Thumb != null) o.Thumb.Dispose();
                    if (o.Big != null) o.Big.Dispose();
                }
            foreach (var p in picNotes.Keys.ToList()) if (!targets.Any(t => string.Equals(t.Path, p, StringComparison.OrdinalIgnoreCase))) picNotes.Remove(p);
            UpdateImgInfo();
        }

        /// <summary>Pictures in the order you set (the first one found wins); new ones go after, as they were.</summary>
        List<Template> SortBySearchOrder(List<Template> list)
        {
            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cfg.ImgOrder.Count; i++) if (!rank.ContainsKey(cfg.ImgOrder[i])) rank[cfg.ImgOrder[i]] = i;
            return list.Select((t, i) => new { t, i })
                       .OrderBy(x => { int r; return rank.TryGetValue(x.t.Name, out r) ? r : rank.Count + x.i; })
                       .Select(x => x.t).ToList();
        }

        int SearchOrder(Template t)
        {
            if (!ActiveForSearch(t)) return 0;
            int n = 0;
            foreach (var o in targets)
            {
                if (ActiveForSearch(o)) n++;
                if (o == t) return n;
            }
            return 0;
        }

        string TileSub(Template t)
        {
            if (!Fits(t)) return "Bigger than the area";
            if (!cfg.IsImgOn(t.Name)) return t.Group == Template.HiddenGroup ? "Hidden" : "Off";
            string where = cfg.ImgGroup.Length == 0 && t.Group.Length > 0 ? t.Group + " · " : "";
            return where + (OptLine(t) ?? (t.IsColor ? "Color" : t.W + " × " + t.H));
        }

        void TogglePicture(Template t)
        {
            if (ClickEngine.IsRunning) return;
            cfg.SetImgOn(t.Name, !cfg.IsImgOn(t.Name));
            tileGrid.Invalidate();
            UpdateImgInfo();
            cfg.Save();
        }

        /// <summary>A tile was dragged from one place in the grid to another: change the search order.</summary>
        void MovePicture(int from, int to)
        {
            if (ClickEngine.IsRunning) return;
            var view = tileGrid.Items;
            if (from < 0 || to < 0 || from >= view.Count || to >= view.Count || from == to) return;
            var moving = view[from];
            var anchor = view[to];
            var all = targets.ToList();
            all.Remove(moving);
            int at = all.IndexOf(anchor);
            if (at < 0) return;
            all.Insert(to > from ? at + 1 : at, moving);
            cfg.ImgOrder = all.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            targets = all;
            tileGrid.SetItems(targets.Where(InView).ToList());
            tileGrid.ScrollTo(tileGrid.Items.IndexOf(moving));
            UpdateImgInfo();
            cfg.Save();
        }

        void UpdateImgInfo()
        {
            RefreshFolderChips();
            RefreshImgSummary();
            SyncLookUi();
            tileGrid.Invalidate();
            UpdatePositionUi();
        }

        void RefreshFolderChips()
        {
            var chips = new List<FolderChips.Chip> { new FolderChips.Chip { Key = "", Label = "All", Count = targets.Count(t => t.Group != Template.HiddenGroup) } };
            foreach (var g in Template.Groups())
            {
                if (g == Template.HiddenGroup) continue;
                string gg = g;
                chips.Add(new FolderChips.Chip { Key = g, Label = g, Count = targets.Count(t => t.Group == gg) });
            }
            int hidden = targets.Count(t => t.Group == Template.HiddenGroup);
            if (hidden > 0 || cfg.ImgGroup == Template.HiddenGroup) chips.Add(new FolderChips.Chip { Key = Template.HiddenGroup, Label = "Hidden", Count = hidden });
            folderChips.Chips = chips;
            folderChips.Selected = cfg.ImgGroup ?? "";
            folderChips.Invalidate();
        }

        void RefreshImgSummary()
        {
            if (imgInfo == null) return;
            int on = ActiveTargetCount();
            string k = LookKey();
            string where = k == "window" ? "the window in front" : k == "box" ? "your box" : k == "all" ? (PointMap.Screens.Length > 1 ? "all screens" : "the screen") : "screen " + k.Substring(7);
            bool use = segMode.SelectedIndex == 3;
            string text;
            if (targets.Count == 0) text = "No pictures yet. Capture one, paste a screenshot, or import picture files.";
            else if (on == 0) text = "Click the pictures Start should look for to turn them on.";
            else
            {
                text = (use ? "Start looks for " : "Looks for ") + on + (on == 1 ? " picture" : " pictures") + " on " + where
                     + (on > 1 ? ", in the order shown," : "")
                     + (cfg.ImgOnce ? " and clicks once each time one appears." : " and keeps clicking while one is on screen.");
                if (!use) text = "Start clicks something else now. Click here to use pictures: " + char.ToLower(text[0]) + text.Substring(1);
            }
            imgInfo.Text = text;
            imgInfo.IsLink = !use && on > 0;
            imgInfo.Color = imgInfo.IsLink ? Theme.Accent2 : Theme.Muted;
            imgInfo.Invalidate();
        }

        // ---- adding pictures

        /// <summary>The folder new pictures go into: the one you're viewing (not Hidden).</summary>
        string AddFolder()
        {
            string dest = Template.Folder;
            if (cfg.ImgGroup.Length > 0 && cfg.ImgGroup != Template.HiddenGroup) dest = Path.Combine(Template.Folder, cfg.ImgGroup);
            Directory.CreateDirectory(dest);
            return dest;
        }

        static string FreeName(string dir, string baseName, string ext)
        {
            int n = 1;
            string name = baseName + " " + n;
            while (File.Exists(Path.Combine(dir, name + ext))) name = baseName + " " + ++n;
            return name;
        }

        void PastePicture()
        {
            if (ClickEngine.IsRunning) return;
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
                    AddPictureFiles(files);
                    return;
                }
                if (!Clipboard.ContainsImage()) { Flash("Copy a picture first (like a screenshot with Win+Shift+S), then press Paste"); return; }
                using (var img = Clipboard.GetImage())
                {
                    if (img == null) { Flash("Copy a picture first, then press Paste"); return; }
                    string dir = AddFolder();
                    string name = FreeName(dir, "Pasted", ".png");
                    using (var bmp = new Bitmap(img)) bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    cfg.SetImgOn(name, true);
                    RefreshTargets();
                    cfg.Save();
                    Flash("Pasted as \"" + name + "\". Rename it from its ··· menu");
                }
            }
            catch (Exception ex) { Flash("Couldn't paste the picture: " + ex.Message); }
        }

        void ImportPictures()
        {
            if (ClickEngine.IsRunning) return;
            using (var d = new OpenFileDialog { Title = "Add pictures to find", Multiselect = true, Filter = "Pictures|*.png;*.bmp;*.jpg;*.jpeg;*.gif|All files|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                AddPictureFiles(d.FileNames);
            }
        }

        void AddPictureFiles(string[] files)
        {
            string dir = AddFolder();
            int added = 0; string last = null;
            foreach (var f in files ?? new string[0])
            {
                try
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (!new[] { ".png", ".bmp", ".jpg", ".jpeg", ".gif" }.Contains(ext) || !File.Exists(f)) continue;
                    if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileNameWithoutExtension(f);
                    if (File.Exists(Path.Combine(dir, name + ext))) name = FreeName(dir, name, ext);
                    File.Copy(f, Path.Combine(dir, name + ext));
                    cfg.SetImgOn(name, true);
                    added++; last = name;
                }
                catch { }
            }
            RefreshTargets();
            cfg.Save();
            Flash(added == 0 ? "No pictures were added (PNG, BMP, JPG or GIF files)" : added == 1 ? "Added \"" + last + "\"" : "Added " + added + " pictures");
        }

        // ---- testing

        /// <summary>Looks at the screen now for every picture in view, and marks each Found or Not on screen.</summary>
        void TestAllPictures()
        {
            if (ClickEngine.IsRunning) return;
            var list = tileGrid.Items.ToList();
            if (list.Count == 0) { Flash("Add a picture first"); return; }
            int found = 0;
            Cursor = Cursors.WaitCursor;
            try
            {
                using (var f = new ImageFinder())
                    foreach (var t in list) if (TestPicture(f, t)) found++;
            }
            catch (Exception ex) { Flash("Couldn't look at the screen: " + ex.Message); return; }
            finally { Cursor = Cursors.Default; }
            testAllCount++;
            tileGrid.Invalidate();
            Flash(found == 0 ? "None of them is on screen right now" : found + " of " + list.Count + " found on screen now");
        }

        bool TestPicture(ImageFinder f, Template t)
        {
            var area = SearchArea();
            var ex = Visible ? Bounds : Rectangle.Empty;
            Point c; Template w;
            var one = new List<Template> { t };
            if (!Fits(t)) { picNotes[t.Path] = new PicNote { Text = "Bigger than the area", Kind = 2 }; return false; }
            if (f.Find(one, area, segLevel.SelectedIndex, ex, out c, out w))
            {
                picNotes[t.Path] = new PicNote { Text = "Found at " + c.X + ", " + c.Y + " · " + f.LastScore + "%", Kind = 1 };
                Marker.Ping(c);
                return true;
            }
            if (segLevel.SelectedIndex < 2 && f.Find(one, area, 2, ex, out c, out w))
                picNotes[t.Path] = new PicNote { Text = "Only with Loose · " + f.LastScore + "%", Kind = 3 };
            else
                picNotes[t.Path] = new PicNote { Text = "Not on screen", Kind = 2 };
            return false;
        }

        // ---- a picture's menu

        void ShowTargetMenu(Template t, Control c, Point at)
        {
            if (ClickEngine.IsRunning) return;
            bool hidden = t.Group == Template.HiddenGroup;
            var m = DarkMenu();
            AddItem(m, "Details: click spot, action, trim...", () => OpenPictureDetails(t), true, true);
            AddItem(m, cfg.IsImgOn(t.Name) ? "Turn off" : "Turn on", () => TogglePicture(t));
            AddItem(m, "Test now", () =>
            {
                try { using (var f = new ImageFinder()) Flash(TestPicture(f, t) ? "Found \"" + t.Name + "\"" : "\"" + t.Name + "\" isn't on screen right now"); }
                catch (Exception ex) { Flash("Couldn't look at the screen: " + ex.Message); }
                tileGrid.Invalidate();
            });
            AddItem(m, "Rename...", () => RenamePicture(t));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, hidden ? "Unhide (back to All)" : "Hide (keep the file)", () => { MoveTarget(t, hidden ? "" : Template.HiddenGroup); Flash(hidden ? "\"" + t.Name + "\" is back" : "\"" + t.Name + "\" hidden. Find it under Hidden."); });
            var move = new ToolStripMenuItem("Move to folder") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            var dd = move.DropDown as ToolStripDropDownMenu;
            move.DropDown.Renderer = new Tray.DarkRenderer();
            move.DropDown.Font = Theme.F(12.5f);
            if (dd != null) dd.ShowImageMargin = false;
            Action<string, string, bool> addMove = (label, group, enabled) =>
            {
                var it = new ToolStripMenuItem(label) { Enabled = enabled, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(new Action(() => MoveTarget(t, group)));
                move.DropDown.Items.Add(it);
            };
            addMove("Root (All)", "", t.Group.Length != 0);
            foreach (var g in Template.Groups())
            {
                if (g == Template.HiddenGroup) continue;
                addMove(g, g, t.Group != g);
            }
            move.DropDown.Items.Add(new ToolStripSeparator());
            var nf = new ToolStripMenuItem("New folder...") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            nf.Click += (s, e) => BeginInvoke(new Action(() => NewFolder(t)));
            move.DropDown.Items.Add(nf);
            m.Items.Add(move);
            AddItem(m, "Show in folder", () => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + t.Path + "\""); } catch { } });
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Delete", () => DeletePicture(t));
            m.Show(c, at);
        }

        void DeletePicture(Template t)
        {
            if (detT == t) { edDirty = false; ClosePictureDetails(); }
            try
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(t.Path,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch { try { File.Delete(t.Path); } catch { } }
            RefreshTargets();
            Flash("Moved \"" + t.Name + "\" to the Recycle Bin");
        }

        /// <summary>Asks for a new name and renames the file. Gives its new path (null if nothing changed).</summary>
        string RenamePicture(Template t)
        {
            if (t == null) return null;
            string raw = PromptForm.Ask(this, "Rename picture", "New name", t.Name);
            string name = CleanFolderName(raw);
            if (name == null || name == t.Name) { if (raw != null && name == null) Flash("That name can't be used"); return null; }
            string dest = Path.Combine(Path.GetDirectoryName(t.Path), name + Path.GetExtension(t.Path));
            if (File.Exists(dest)) { Flash("There's already a picture named \"" + name + "\" there"); return null; }
            try { File.Move(t.Path, dest); }
            catch (Exception ex) { Flash("Couldn't rename it: " + ex.Message); return null; }
            RenamePictureUses(t.Name, name);
            RefreshTargets();
            cfg.Save();
            Flash("Renamed to \"" + name + "\". Macro steps that use it were updated.");
            return dest;
        }

        /// <summary>Keeps everything that names a picture pointing at it after a rename: on/off, order, macro steps, the stop picture.</summary>
        void RenamePictureUses(string oldName, string newName)
        {
            bool wasOn = cfg.IsImgOn(oldName);
            cfg.SetImgOn(oldName, false);
            cfg.SetImgOn(newName, wasOn);
            for (int i = 0; i < cfg.ImgOrder.Count; i++) if (cfg.ImgOrder[i] == oldName) cfg.ImgOrder[i] = newName;
            if (cfg.StopImg == oldName) cfg.StopImg = newName;
            PicOpt po;
            if (cfg.ImgOpts.TryGetValue(oldName, out po)) { cfg.ImgOpts.Remove(oldName); cfg.ImgOpts[newName] = po; }
            foreach (var slot in cfg.Slots)
                foreach (var st in slot)
                {
                    if (st.NeedsImage && st.Text == oldName) st.Text = newName;
                    else if (st.Kind == StepKind.FindAny && !string.IsNullOrEmpty(st.Text))
                        st.Text = string.Join("\n", st.Text.Split('\n').Select(line =>
                        {
                            var f = line.Split('\t');
                            if (f[0].Trim() == oldName) { f[0] = newName; return string.Join("\t", f); }
                            return line;
                        }));
                }
            RebuildSteps();
        }

        // ---- folders

        void ShowChipMenu(string key, Point p)
        {
            if (ClickEngine.IsRunning) return;
            var m = DarkMenu();
            AddItem(m, "Show this folder", () => SelectGroup(key), true, true);
            AddItem(m, "Turn all on", () => SetFolderOn(key, true));
            AddItem(m, "Turn all off", () => SetFolderOn(key, false));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Open in Explorer", () =>
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "\"" + (key.Length == 0 ? Template.Folder : Path.Combine(Template.Folder, key)) + "\""); }
                catch (Exception ex) { Flash("Couldn't open the folder: " + ex.Message); }
            });
            m.Show(folderChips, p);
        }

        void SetFolderOn(string key, bool on)
        {
            foreach (var t in targets)
            {
                bool inIt = key.Length == 0 ? t.Group != Template.HiddenGroup : t.Group == key;
                if (inIt) cfg.SetImgOn(t.Name, on);
            }
            UpdateImgInfo();
            cfg.Save();
        }
    }
}
