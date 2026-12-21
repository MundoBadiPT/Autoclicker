using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The playlist (run sessions one after another) and the bin (deleted sessions, kept 30 days).
    // Each replaces the list card while it's open; Esc or "All sessions" goes back.
    partial class MainForm
    {
        Card plCard, binCard;
        ScrollList plList, binList;
        PillButton btnPlaylist, btnBin, btnPlAdd, btnPlStart, btnPlBack, btnBinBack, btnBinEmpty;
        Stepper stepPlGap, stepPlRounds;
        TextLabel lblPlStatus, lblBinHint;

        // the playlist run
        bool playOn, playSawRun, playStopping, playWaiting;
        int playIdx, playRound, playStepAt, playWaitUntil;

        static readonly double[] PlayMinutes = { 0, 1, 5, 10, 20, 30, 60, 120 };

        void BuildSessionExtras(Page pg)
        {
            btnPlaylist = sesListCard.Add(new PillButton { Text = "Playlist", Icon = "route" }, 160, 6, 80, 24);
            btnPlaylist.FontPx = 11f;
            btnPlaylist.Pressed += (s, e) => OpenPlaylist();
            tips.SetToolTip(btnPlaylist, "Run several sessions one after another");
            btnBin = sesListCard.Add(new PillButton { Text = "Bin", Icon = "trash" }, 246, 6, 52, 24);
            btnBin.FontPx = 11f;
            btnBin.Pressed += (s, e) => OpenBin();
            tips.SetToolTip(btnBin, "Recently deleted sessions (kept for 30 days)");

            // ---- playlist
            plCard = At(pg, new Card { Title = "PLAYLIST" }, 0, 96, 472, 312, Theme.Bg);
            plCard.Visible = false;
            btnPlBack = plCard.Add(new PillButton { Text = "All sessions", Icon = "list" }, 352, 6, 104, 24);
            btnPlBack.FontPx = 11f;
            btnPlBack.Pressed += (s, e) => ClosePlaylist();
            tips.SetToolTip(btnPlBack, "Back to the list (Esc). The playlist keeps running.");
            plList = plCard.Add(new ScrollList
            {
                RowH = Theme.S(40),
                Gap = Theme.S(4),
                Reorderable = true,
                EmptyText = "Nothing in the playlist yet.\nAdd sessions below, in the order they should run."
            }, 16, 38, 440, 166);
            plList.Reordered += (a, b) =>
            {
                if (playOn) { RefreshPlaylist(); return; }
                var it = cfg.Playlist[a];
                cfg.Playlist.RemoveAt(a);
                cfg.Playlist.Insert(Math.Min(b, cfg.Playlist.Count), it);
                cfg.Save();
                RefreshPlaylist();
            };
            btnPlAdd = plCard.Add(new PillButton { Text = "Add a session", Icon = "plus", FontPx = 12f }, 16, 210, 140, 34);
            btnPlAdd.Pressed += (s, e) => ShowPlaylistAdd();
            lblPlStatus = plCard.Add(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true }, 166, 208, 290, 38);
            plCard.Add(new TextLabel { Text = "Wait (s)", TextFont = Theme.F(12f) }, 16, 256, 60, 36);
            stepPlGap = plCard.Add(new Stepper { Decimals = 0 }, 76, 256, 96, 36);
            stepPlGap.SetRange(0, 3600);
            stepPlGap.StepFn = v => v < 10 ? 1 : v < 60 ? 5 : 30;
            stepPlGap.Value = cfg.PlayGapSec;
            stepPlGap.ValueChanged += (s, e) => { if (applying) return; cfg.PlayGapSec = stepPlGap.Value; cfg.Save(); };
            tips.SetToolTip(stepPlGap, "Seconds between one session ending and the next starting");
            plCard.Add(new TextLabel { Text = "Rounds", TextFont = Theme.F(12f) }, 180, 256, 56, 36);
            stepPlRounds = plCard.Add(new Stepper { Decimals = 0 }, 236, 256, 96, 36);
            stepPlRounds.SetRange(0, 999);
            stepPlRounds.Value = cfg.PlayRounds;
            stepPlRounds.ValueChanged += (s, e) => { if (applying) return; cfg.PlayRounds = stepPlRounds.Value; cfg.Save(); RefreshPlaylist(); };
            tips.SetToolTip(stepPlRounds, "Times through the whole list. 0 = again and again until you stop it.");
            btnPlStart = plCard.Add(new PillButton { Text = "Start", Primary = true, FontPx = 13f }, 340, 254, 116, 40);
            btnPlStart.Pressed += (s, e) => { if (playOn) StopPlaylist("Playlist stopped"); else StartPlaylist(); };

            // ---- bin
            binCard = At(pg, new Card { Title = "RECENTLY DELETED" }, 0, 96, 472, 312, Theme.Bg);
            binCard.Visible = false;
            btnBinBack = binCard.Add(new PillButton { Text = "All sessions", Icon = "list" }, 352, 6, 104, 24);
            btnBinBack.FontPx = 11f;
            btnBinBack.Pressed += (s, e) => CloseBin();
            binList = binCard.Add(new ScrollList
            {
                RowH = Theme.S(44),
                Gap = Theme.S(4),
                EmptyText = "Nothing deleted lately.\nDeleted sessions wait here for 30 days."
            }, 16, 38, 440, 208);
            lblBinHint = binCard.Add(new TextLabel { Text = "Kept for 30 days, then removed for good.", TextFont = Theme.F(11.5f), Color = Theme.Faint }, 16, 256, 260, 36);
            btnBinEmpty = binCard.Add(new PillButton { Text = "Empty the bin", Icon = "trash", Danger = true, FontPx = 12f }, 320, 256, 136, 36);
            btnBinEmpty.Pressed += (s, e) => EmptyBin();
        }

        void ShowSessionList()
        {
            plCard.Visible = false;
            binCard.Visible = false;
            sesListCard.Visible = true;
        }

        void UpdateBinButton()
        {
            if (btnBin == null) return;
            int n = BinFiles().Count;
            btnBin.Text = n > 0 ? "Bin " + n : "Bin";
            btnBin.Invalidate();
        }

        // ---------------- the bin ----------------

        static List<FileInfo> BinFiles()
        {
            try
            {
                var d = new DirectoryInfo(Settings.BinDir);
                return d.Exists ? d.GetFiles("*.ini").OrderByDescending(f => f.LastWriteTime).ToList() : new List<FileInfo>();
            }
            catch { return new List<FileInfo>(); }
        }

        /// <summary>Removes sessions deleted more than 30 days ago.</summary>
        static void PurgeBin()
        {
            foreach (var f in BinFiles())
                if ((DateTime.Now - f.LastWriteTime).TotalDays > 30) { try { f.Delete(); } catch { } }
        }

        /// <summary>Delete = move to the bin (Restore brings it back with its notes, schedule and link).</summary>
        bool DeleteSessionFile(SessionInfo info)
        {
            try
            {
                Directory.CreateDirectory(Settings.BinDir);
                string dest = Path.Combine(Settings.BinDir, info.Name + ".ini");
                for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(Settings.BinDir, info.Name + " (" + i + ").ini");
                File.Move(info.Path, dest);
                File.SetLastWriteTime(dest, DateTime.Now);   // when it was deleted: the 30 days count from here
            }
            catch (Exception ex) { Flash("Couldn't delete: " + ex.Message); return false; }
            Flash("Moved \"" + info.Name + "\" to the bin. Bin > Restore brings it back.");
            return true;
        }

        void OpenBin()
        {
            if (ClickEngine.IsRunning) return;
            PurgeBin();
            sesListCard.Visible = false;
            plCard.Visible = false;
            binCard.Visible = true;
            binCard.BringToFront();
            RefreshBin();
        }

        void CloseBin()
        {
            if (!binCard.Visible) return;
            ShowSessionList();
            RefreshSessions();
        }

        void RefreshBin()
        {
            var rows = new List<Control>();
            foreach (var f in BinFiles())
            {
                var s = Settings.LoadFrom(f.FullName);
                var row = new BinRow { Name2 = Path.GetFileNameWithoutExtension(f.FullName), Sub = SessionText.KindName(s.Mode) + "  ·  deleted " + DaysAgo(f.LastWriteTime), Path = f.FullName, Mode = s.Mode };
                row.Locked = ClickEngine.IsRunning;
                row.Restore += r => RestoreSession(r.Path);
                rows.Add(row);
            }
            binList.SetRows(rows);
            btnBinEmpty.Locked = rows.Count == 0 || ClickEngine.IsRunning;
            UpdateBinButton();
        }

        static string DaysAgo(DateTime t)
        {
            int d = (int)(DateTime.Today - t.Date).TotalDays;
            return d <= 0 ? "today" : d == 1 ? "yesterday" : d + " days ago";
        }

        void RestoreSession(string path)
        {
            if (ClickEngine.IsRunning || !File.Exists(path)) return;
            string name = Path.GetFileNameWithoutExtension(path);
            // "Farm (2)" was the second deleted "Farm": restore it as "Farm" when that name is free
            var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*) \(\d+\)$");
            if (m.Success && !File.Exists(Settings.SessionPath(m.Groups[1].Value))) name = m.Groups[1].Value;
            if (File.Exists(Settings.SessionPath(name))) name = FreeSessionName(name + " restored");
            try
            {
                string dest = Settings.SessionPath(name);
                File.Move(path, dest);
                File.SetLastWriteTime(dest, DateTime.Now);
            }
            catch (Exception ex) { Flash("Couldn't restore: " + ex.Message); return; }
            RefreshBin();
            Flash("Restored \"" + name + "\"");
        }

        void EmptyBin()
        {
            var files = BinFiles();
            if (files.Count == 0) return;
            if (ChoiceForm.Ask(this, "Empty the bin?", (files.Count == 1 ? "1 session" : files.Count + " sessions") + " will be gone for good.", -1, "Empty the bin", "Cancel") != 0) return;
            foreach (var f in files) { try { f.Delete(); } catch { } }
            RefreshBin();
            Flash("The bin is empty");
        }

        // ---------------- the playlist ----------------

        void OpenPlaylist()
        {
            sesListCard.Visible = false;
            binCard.Visible = false;
            plCard.Visible = true;
            plCard.BringToFront();
            applying = true;
            stepPlGap.Value = cfg.PlayGapSec;
            stepPlRounds.Value = cfg.PlayRounds;
            applying = false;
            RefreshPlaylist();
        }

        void ClosePlaylist()
        {
            if (!plCard.Visible) return;
            ShowSessionList();
            RefreshSessions();
        }

        static string MinutesText(double m) { return m <= 0 ? "until it stops" : m >= 60 && m % 60 == 0 ? (m / 60) + " h" : m.ToString("0.#", CultureInfo.CurrentCulture) + " min"; }

        void RefreshPlaylist()
        {
            if (plList == null) return;
            var all = Settings.ListSessions();
            var rows = new List<Control>();
            for (int i = 0; i < cfg.Playlist.Count; i++)
            {
                var it = cfg.Playlist[i];
                var si = all.FirstOrDefault(x => SameName(x.Name, it.Name));
                string warn = si == null ? "missing: it was renamed or deleted" : "";
                if (si != null && it.Minutes <= 0)
                {
                    var s = Settings.LoadFrom(si.Path);
                    if (!s.LimitOn && !s.RunForOn && !s.StopAtOn && !s.StopImgOn) warn = "may never stop by itself: give it minutes";
                }
                var row = new PlayRow
                {
                    Index = i,
                    Name2 = it.Name,
                    Mode = si != null ? si.Mode : -1,
                    Sub = warn.Length > 0 ? warn : si.Facts,
                    Warn = warn.Length > 0,
                    Time = MinutesText(it.Minutes),
                    Active = playOn && i == playIdx,
                };
                row.Locked = playOn;
                int k = i;
                row.Act += (r, what) =>
                {
                    if (playOn) return;
                    if (what == "time") ShowPlayTimeMenu(r, k);
                    else if (what == "remove") { cfg.Playlist.RemoveAt(k); cfg.Save(); RefreshPlaylist(); }
                };
                rows.Add(row);
            }
            plList.SetRows(rows);
            UpdatePlaylistUi();
        }

        void UpdatePlaylistUi()
        {
            if (btnPlStart == null) return;
            bool run = ClickEngine.IsRunning;
            btnPlStart.Text = playOn ? "Stop" : "Start";
            btnPlStart.Danger = playOn;
            btnPlStart.Primary = !playOn;
            btnPlStart.Locked = !playOn && (run || cfg.Playlist.Count == 0);
            btnPlStart.Invalidate();
            btnPlAdd.Locked = playOn || cfg.Playlist.Count >= 30;
            stepPlGap.Locked = playOn;
            stepPlRounds.Locked = playOn;
            btnPlaylist.Text = playOn ? "Playing" : "Playlist";
            btnPlaylist.Primary = playOn;
            btnPlaylist.Invalidate();
            string rounds = cfg.PlayRounds <= 0 ? "until you stop it" : cfg.PlayRounds == 1 ? "once through" : cfg.PlayRounds + " rounds";
            if (!playOn)
                lblPlStatus.Text = cfg.Playlist.Count == 0 ? "Each session runs for its time, or until it stops by itself."
                                 : cfg.Playlist.Count + (cfg.Playlist.Count == 1 ? " session, " : " sessions, ") + rounds + ". " + Settings.KeyName(cfg.HkStart) + " stops it.";
            else
            {
                var it = cfg.Playlist[Math.Min(playIdx, cfg.Playlist.Count - 1)];
                string left = "";
                if (playWaiting) left = "next in " + Math.Max(0, (playWaitUntil - Environment.TickCount + 999) / 1000) + " s";
                else if (it.Minutes > 0) left = Dur((long)Math.Max(0, it.Minutes * 60000 - (Environment.TickCount - playStepAt))) + " left";
                lblPlStatus.Text = "Playing " + (playIdx + 1) + " of " + cfg.Playlist.Count + ": " + it.Name + (left.Length > 0 ? "  ·  " + left : "")
                                 + (cfg.PlayRounds != 1 ? "  ·  round " + playRound + (cfg.PlayRounds > 0 ? " of " + cfg.PlayRounds : "") : "");
            }
            lblPlStatus.Color = playOn ? Theme.Accent2 : Theme.Muted;
            lblPlStatus.Invalidate();
        }

        void ShowPlaylistAdd()
        {
            if (playOn) return;
            var all = Settings.ListSessions().OrderByDescending(x => x.Fav).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (all.Count == 0) { Flash("Save a session first, then add it here"); return; }
            var m = DarkMenu();
            foreach (var si in all)
            {
                var n = si.Name;
                AddItem(m, (si.Fav ? "★ " : "") + n + "    " + SessionText.KindName(si.Mode), () =>
                {
                    cfg.Playlist.Add(new PlayItem { Name = n, Minutes = 0 });
                    cfg.Save();
                    RefreshPlaylist();
                });
            }
            m.Show(btnPlAdd, new Point(0, btnPlAdd.Height));
        }

        void ShowPlayTimeMenu(Control row, int k)
        {
            var m = DarkMenu();
            foreach (var v in PlayMinutes)
            {
                double vv = v;
                AddItem(m, v <= 0 ? "Until it stops by itself" : "For " + MinutesText(v), () => { cfg.Playlist[k].Minutes = vv; cfg.Save(); RefreshPlaylist(); }, true, cfg.Playlist[k].Minutes == v);
            }
            AddItem(m, "Other...", () =>
            {
                string t = PromptForm.Ask(this, "Run it for how many minutes?", "Minutes (0 = until it stops by itself)", cfg.Playlist[k].Minutes.ToString("0.#", CultureInfo.CurrentCulture));
                double d;
                if (t == null || !double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out d)) return;
                cfg.Playlist[k].Minutes = Math.Max(0, Math.Min(1440, d));
                cfg.Save();
                RefreshPlaylist();
            });
            m.Show(row, MenuPoint(row));
        }

        void StartPlaylist()
        {
            if (playOn || ClickEngine.IsRunning || cfg.Playlist.Count == 0) return;
            var all = Settings.ListSessions();
            if (!cfg.Playlist.Any(it => all.Any(x => SameName(x.Name, it.Name)))) { Flash("None of the playlist's sessions exist anymore"); return; }
            playOn = true;
            playIdx = 0;
            playRound = 1;
            Log.Info("Playlist started (" + cfg.Playlist.Count + " sessions)");
            PlayCurrent();
        }

        void PlayCurrent()
        {
            var it = cfg.Playlist[playIdx];
            var si = Settings.ListSessions().FirstOrDefault(x => SameName(x.Name, it.Name));
            if (si == null) { Flash("Skipped \"" + it.Name + "\": it's missing"); PlayNext(); return; }
            LoadSession(si, false);
            playSawRun = false;
            playStopping = false;
            playWaiting = false;
            playStepAt = Environment.TickCount;
            startAlone = true;
            StartClicking(1500);
            Flash("Playlist " + (playIdx + 1) + "/" + cfg.Playlist.Count + ": \"" + it.Name + "\"" + (it.Minutes > 0 ? " for " + MinutesText(it.Minutes) : ""));
            ShowBadge("Playlist " + (playIdx + 1) + "/" + cfg.Playlist.Count + " · " + it.Name);
            RefreshPlaylist();
        }

        void PlayNext()
        {
            playIdx++;
            if (playIdx >= cfg.Playlist.Count)
            {
                playIdx = 0;
                playRound++;
                if (cfg.PlayRounds > 0 && playRound > cfg.PlayRounds) { StopPlaylist("Playlist finished"); return; }
            }
            if (playRound > 1000) { StopPlaylist("Playlist finished"); return; }
            PlayCurrent();
        }

        void StopPlaylist(string why)
        {
            if (!playOn) return;
            playOn = false;
            playWaiting = false;
            if (ClickEngine.IsRunning) { playStopping = true; ClickEngine.Stop(); }
            Log.Info(why);
            Flash(why);
            if (!Visible) TrayNote(why, "");
            RefreshPlaylist();
        }

        /// <summary>Every tick while the playlist plays: time limits, the end of each run, the wait before the next.</summary>
        void PlaylistTick(bool running)
        {
            if (!playOn) return;
            int now = Environment.TickCount;
            if (playWaiting)
            {
                if (now - playWaitUntil >= 0) { playWaiting = false; PlayNext(); }
                else if (plCard.Visible) UpdatePlaylistUi();
                return;
            }
            var it = cfg.Playlist[Math.Min(playIdx, cfg.Playlist.Count - 1)];
            if (running)
            {
                playSawRun = true;
                if (it.Minutes > 0 && ClickEngine.MsUntilStart <= 0 && now - playStepAt > it.Minutes * 60000 + 1500 && !playStopping) { playStopping = true; ClickEngine.Stop(); }
                if (plCard.Visible && (now / 500) % 2 == 0) UpdatePlaylistUi();
                return;
            }
            if (!playSawRun)
            {
                if (now - playStepAt > 6000) StopPlaylist("Playlist stopped: \"" + it.Name + "\" didn't start");
                return;
            }
            // the run ended: by you (stop the playlist), or by itself or its time (go on)
            if (lastEnd == EndReason.User && !playStopping) { StopPlaylist("Playlist stopped"); return; }
            if (lastEnd == EndReason.Error || lastEnd == EndReason.Failsafe || lastEnd == EndReason.Frozen) { StopPlaylist("Playlist stopped: the run " + (lastEnd == EndReason.Error ? "hit an error" : lastEnd == EndReason.Frozen ? "was stopped by the crash guard" : "was stopped by the failsafe")); return; }
            playWaiting = true;
            playWaitUntil = now + (int)(cfg.PlayGapSec * 1000);
            RefreshPlaylist();
        }

        void PlaylistRenamed(string from, string to)
        {
            bool any = false;
            foreach (var it in cfg.Playlist) if (SameName(it.Name, from)) { it.Name = to; any = true; }
            if (any) cfg.Save();
        }
    }

    /// <summary>A playlist entry: its number (drag it), the session, how long it runs (press to change) and a remove button.</summary>
    class PlayRow : SkControl, IListRow
    {
        public int Index, Mode;
        public string Name2 = "", Sub = "", Time = "";
        public bool Warn, Active;
        int zone = -1;   // 1 time, 2 remove
        public event Action<PlayRow, string> Act;

        bool sel;
        public bool Selected { get { return sel; } set { sel = value; } }
        public bool OnHandle(Point p) { return p.X < Theme.SF(34); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var list = Parent as ScrollList;
            if (list != null && e.Button == MouseButtons.Left && !Locked && OnHandle(e.Location)) list.BeginRowDrag(this, e.Location);
        }

        RectangleF TimeR { get { float s = Height - Theme.SF(8); return new RectangleF(Width - Theme.SF(4) - s - Theme.SF(4) - Theme.SF(112), Theme.SF(4), Theme.SF(112), s); } }
        RectangleF RemoveR { get { float s = Height - Theme.SF(8); return new RectangleF(Width - Theme.SF(4) - s, Theme.SF(4), s, s); } }

        int ZoneAt(Point p) { return TimeR.Contains(p) ? 1 : RemoveR.Contains(p) ? 2 : -1; }
        protected override bool Hit(Point p) { return ZoneAt(p) > 0 || OnHandle(p); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone) { zone = z; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { zone = -1; base.OnMouseLeave(e); }

        protected override void OnPress(Point p)
        {
            int z = ZoneAt(p);
            var h = Act;
            if (h == null) return;
            if (z == 1) h(this, "time");
            else if (z == 2) h(this, "remove");
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            {
                p.AddRectangle(r);
                Theme.FillGlassHover(g, p, false, Alpha);
                using (var pen = new Pen(Active ? Theme.Accent2 : Theme.Fade(Theme.Text, 0.08f), Active ? Theme.SF(1.5f) : 1f)) g.DrawPath(pen, p);
            }
            Theme.DrawText(g, (Index + 1).ToString(), Theme.F(12f, true), Theme.Fade(Active ? Theme.Accent2 : Theme.Accent1, Alpha), new RectangleF(0, 0, Theme.SF(30), Height));
            float x0 = Theme.SF(34), right = TimeR.X - Theme.SF(8);
            if (Mode >= 0)
            {
                Color kc = SessionText.KindColor(Mode);
                Glyphs.Draw(g, SessionText.KindGlyph(Mode), x0 + Theme.SF(8), Height / 2f, Theme.SF(14), Theme.Fade(kc, Alpha));
                x0 += Theme.SF(22);
            }
            Theme.DrawText(g, Name2, Theme.F(12.5f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(x0, Theme.SF(2), right - x0, Height / 2f), StringAlignment.Near, StringAlignment.Far);
            Theme.DrawText(g, Sub, Theme.F(10.5f), Theme.Fade(Warn ? Theme.Danger1 : Theme.Muted, Alpha), new RectangleF(x0, Height / 2f, right - x0, Height / 2f - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);
            var tr = TimeR;
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            {
                p.AddRectangle(tr);
                Theme.FillGlassHover(g, p, zone == 1 && !Locked, Alpha);
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.14f * Alpha), 1f)) g.DrawPath(pen, p);
            }
            Theme.DrawText(g, Time, Theme.F(11.5f, true), Theme.Fade(zone == 1 && !Locked ? Theme.Text : Theme.Muted, Alpha), tr);
            var rr = RemoveR;
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            {
                p.AddRectangle(rr);
                Theme.FillGlassHover(g, p, zone == 2 && !Locked, Alpha);
            }
            Glyphs.Draw(g, "x", rr.X + rr.Width / 2f, rr.Y + rr.Height / 2f, Theme.SF(12), Theme.Fade(zone == 2 && !Locked ? Theme.Danger1 : Theme.Muted, Alpha));
        }
    }

    /// <summary>A deleted session: its name, kind and when it was deleted, and a big Restore button.</summary>
    class BinRow : SkControl
    {
        public string Name2 = "", Sub = "", Path = "";
        public int Mode;
        bool hot;
        public event Action<BinRow> Restore;

        RectangleF BtnR { get { return new RectangleF(Width - Theme.SF(4) - Theme.SF(96), Theme.SF(5), Theme.SF(96), Height - Theme.SF(10)); } }
        protected override bool Hit(Point p) { return BtnR.Contains(p); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = BtnR.Contains(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); }
        protected override void OnPress(Point p) { var h = Restore; if (h != null) h(this); }
        protected override void OnKeyActivate() { OnPress(Point.Empty); }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            {
                p.AddRectangle(r);
                Theme.FillGlassHover(g, p, false, Alpha);
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.08f), 1f)) g.DrawPath(pen, p);
            }
            Color kc = SessionText.KindColor(Mode);
            Glyphs.Draw(g, SessionText.KindGlyph(Mode), Theme.SF(18), Height / 2f, Theme.SF(15), Theme.Fade(kc, Alpha * 0.8f));
            float x0 = Theme.SF(36), right = BtnR.X - Theme.SF(8);
            Theme.DrawText(g, Name2, Theme.F(12.5f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(x0, Theme.SF(2), right - x0, Height / 2f), StringAlignment.Near, StringAlignment.Far);
            Theme.DrawText(g, Sub, Theme.F(10.5f), Theme.Fade(Theme.Muted, Alpha), new RectangleF(x0, Height / 2f, right - x0, Height / 2f - Theme.SF(2)), StringAlignment.Near, StringAlignment.Near);
            var br = BtnR;
            using (var p = new System.Drawing.Drawing2D.GraphicsPath())
            {
                p.AddRectangle(br);
                Theme.FillGlassHover(g, p, hot && !Locked, Alpha);
                using (var pen = new Pen(Theme.Fade(Theme.Text, (hot ? 0.3f : 0.16f) * Alpha), 1f)) g.DrawPath(pen, p);
            }
            Theme.DrawText(g, "Restore", Theme.F(12f, true), Theme.Fade(Theme.Text, Alpha), br);
        }
    }
}
