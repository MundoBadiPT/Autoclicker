using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Sessions tab: "Now using" (with unsaved changes, auto-save and undo), then the saved sessions:
    // search, sort, game chips, starred ones on top, a colored icon per kind of run and how much you use each.
    partial class MainForm
    {
        Card sesNowCard, sesListCard;
        NowUsingLabel sesNow;
        PillButton btnSesSave, btnSesSaveNew, btnSesUndo, btnImport, btnStarters;
        ToggleSwitch tglSesAuto;
        TextLabel lblSesAuto, lblSesHint;
        InputBox sesSearch;
        Segmented segSesSort;
        FolderChips sesChips;
        ScrollList sessionList;

        string currentSession;              // the session loaded or saved last (null = none)
        List<string> sesBase;               // its setup as last saved or loaded, to see what changed since
        string sesLastNow;
        bool sesDirty;
        List<string[]> sesDiff = new List<string[]>();
        int sesCheckAt;
        string sesSuggest = "";             // a starter's name, offered when you save
        string sesGame = "";                // the game chip picked ("" = all)
        const string NoGame = "\u0001none";

        // undo the last load (for a minute)
        List<string> sesUndoLines, sesUndoBase;
        string sesUndoName, sesUndoLoaded;
        int sesUndoUntil;

        class SesStat { public int Runs; public long Ms, Clicks; public DateTime Last; public int[] Days = new int[14]; }
        Dictionary<string, SesStat> sesStats = new Dictionary<string, SesStat>(StringComparer.OrdinalIgnoreCase);

        void BuildSessionsPage(Page pg)
        {
            sesNowCard = At(pg, new Card(), 0, 0, 472, 86, Theme.Bg);
            sesNow = sesNowCard.Add(new NowUsingLabel(), 12, 8, 250, 42);
            btnSesSave = sesNowCard.Add(new PillButton { Text = "Save changes", Primary = true, FontPx = 12f }, 266, 12, 102, 34);
            btnSesSaveNew = sesNowCard.Add(new PillButton { Text = "Save as new", FontPx = 12f }, 374, 12, 82, 34);
            btnSesSave.Pressed += (s, e) => SaveSessionChanges();
            btnSesSaveNew.Pressed += (s, e) => SaveSessionAsNew();
            tips.SetToolTip(btnSesSave, "Save what you changed into this session (Ctrl+S)");
            tips.SetToolTip(btnSesSaveNew, "Save what you have now as a new session, with its own name");
            tglSesAuto = sesNowCard.Add(new ToggleSwitch(), 16, 56, 44, 22);
            tglSesAuto.Checked = cfg.SesAutoSave;
            tglSesAuto.Changed += (s, e) =>
            {
                if (applying) return;
                cfg.SesAutoSave = tglSesAuto.Checked;
                cfg.Save();
                if (cfg.SesAutoSave) { sesLastNow = null; CheckSessionDirty(); }
                Flash(cfg.SesAutoSave ? "Changes now save into the session by themselves" : "Auto-save is off. Save changes saves them.");
            };
            tips.SetToolTip(tglSesAuto, "Keep the session you're using saved as you change things (checked every second)");
            lblSesAuto = sesNowCard.Add(new TextLabel { TextFont = Theme.F(12f) }, 68, 52, 290, 30);
            lblSesHint = sesNowCard.Add(new TextLabel { Text = "Ctrl+S saves too", TextFont = Theme.F(11f), Color = Theme.Faint, Align = StringAlignment.Far }, 330, 52, 126, 30);
            btnSesUndo = sesNowCard.Add(new PillButton { Text = "Undo", Icon = "undo", FontPx = 12f }, 372, 52, 84, 30);
            btnSesUndo.Visible = false;
            btnSesUndo.Pressed += (s, e) => UndoLoad();
            tips.SetToolTip(btnSesUndo, "Go back to what you had before loading (for a minute after loading)");

            sesListCard = At(pg, new Card { Title = "SAVED SESSIONS" }, 0, 96, 472, 312, Theme.Bg);
            btnImport = sesListCard.Add(new PillButton { Text = "Import", Icon = "import" }, 306, 6, 72, 24);
            btnImport.FontPx = 11f;
            btnImport.Pressed += (s, e) => ImportSession();
            tips.SetToolTip(btnImport, "Add a session someone shared with you (.acsession file)");
            btnGallery = sesListCard.Add(new PillButton { Text = "Gallery", Icon = "star" }, 230, 6, 72, 24);
            btnGallery.FontPx = 11f;
            btnGallery.Pressed += (s, e) => ShowGallery();
            tips.SetToolTip(btnGallery, "Macros shared by other players: see what each one does, import it, share yours");
            btnStarters = sesListCard.Add(new PillButton { Text = "Starters", Icon = "plus" }, 382, 6, 74, 24);
            btnStarters.FontPx = 11f;
            btnStarters.Pressed += (s, e) => ShowStarters(btnStarters);
            tips.SetToolTip(btnStarters, "Ready-made setups to start from. Pick one, adjust it, then save it as your own.");
            sesSearch = sesListCard.Add(new InputBox { Placeholder = "Search sessions" }, 16, 36, 230, 30);
            sesSearch.Box.Font = Theme.F(12.5f);
            sesSearch.Box.TextChanged += (s, e) => RefreshSessions();
            sesSearch.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && sesSearch.Box.Text.Length > 0) { sesSearch.Box.Text = ""; e.SuppressKeyPress = true; } };
            segSesSort = sesListCard.Add(new Segmented("Recent", "A to Z", "Most used"), 252, 36, 204, 30);
            segSesSort.FontPx = 11.5f;
            segSesSort.Tooltips = new[] { "Saved most recently first", "By name", "Run the most first (from your run history)" };
            segSesSort.SelectedIndex = cfg.SesSort;
            segSesSort.Changed += (s, e) => { if (applying) return; cfg.SesSort = segSesSort.SelectedIndex; cfg.Save(); RefreshSessions(); };
            sesChips = sesListCard.Add(new FolderChips { NewLabel = null }, 16, 74, 440, 26);
            sesChips.Picked += k => { sesGame = k; RefreshSessions(); };
            sesChips.MoreMenu += p => ShowGameMenu(p);
            sesChips.ChipMenu += (k, p) => ShowGameChipMenu(k, p);
            tips.SetToolTip(sesChips, "Show one game's sessions. Set a session's game in its menu (right-click it).");
            sessionList = sesListCard.Add(new ScrollList
            {
                RowH = Theme.S(40),
                Gap = Theme.S(4),
                EmptyText = "No saved sessions yet.\nSet things up, then press Save as new above."
            }, 16, 106, 440, 194);
            BuildSessionExtras(pg);
            BuildSessionDetails(pg);
        }

        void LockSessions(bool run)
        {
            foreach (var r in sessionList.Rows) ((SkControl)r).Locked = run;
            foreach (var b in new SkControl[] { btnSesSaveNew, btnSesUndo, btnImport, btnGallery, btnStarters, tglSesAuto }) b.Locked = run;
            btnSesSave.Locked = run || !sesDirty;
            if (sdScroll != null && sdScroll.Visible && run != btnSdLoad.Locked) RefreshSessionDetails();
            if (btnBin != null)
            {
                btnBin.Locked = run;
                foreach (var r in binList.Rows) ((SkControl)r).Locked = run;
                if (binCard.Visible) btnBinEmpty.Locked = run || binList.Rows.Count == 0;
                UpdatePlaylistUi();
            }
        }

        // ---------------- the list ----------------

        static bool SameName(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        void LoadSesStats()
        {
            if (histAll == null) histAll = History.Load();
            var today = DateTime.Today;
            sesStats = new Dictionary<string, SesStat>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in histAll)
            {
                if (string.IsNullOrEmpty(r.Session)) continue;
                SesStat st;
                if (!sesStats.TryGetValue(r.Session, out st)) sesStats[r.Session] = st = new SesStat();
                st.Runs++;
                st.Ms += r.Ms;
                st.Clicks += r.Actions;
                if (r.When > st.Last) st.Last = r.When;
                int ago = (int)(today - r.When.Date).TotalDays;
                if (ago >= 0 && ago < 14) st.Days[13 - ago]++;
            }
        }

        SesStat StatOf(string name)
        {
            SesStat st;
            return sesStats.TryGetValue(name, out st) ? st : new SesStat();
        }

        /// <summary>"40m", "6h 40m", "under 1m".</summary>
        static string ShortDur(long ms)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            if (t.TotalHours >= 1) return (int)t.TotalHours + "h" + (t.Minutes > 0 && t.TotalHours < 100 ? " " + t.Minutes + "m" : "");
            return t.TotalMinutes >= 1 ? (int)t.TotalMinutes + "m" : "under 1m";
        }

        string StatText(string name)
        {
            var st = StatOf(name);
            if (st.Runs == 0) return "not run yet";
            return st.Runs.ToString("#,##0", CultureInfo.CurrentCulture) + (st.Runs == 1 ? " run" : " runs") + "  ·  " + ShortDur(st.Ms);
        }

        void RefreshSessions()
        {
            if (sessionList == null) return;
            var all = Settings.ListSessions();
            LoadSesStats();

            // game chips: only when some session has a game (its tag, or the app it auto-loads with)
            var games = all.Where(x => x.Game.Length > 0).GroupBy(x => x.Game, StringComparer.OrdinalIgnoreCase)
                           .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            bool chips = games.Count > 0;
            if (!chips || (sesGame != NoGame && sesGame.Length > 0 && !games.Any(g => SameName(g.Key, sesGame)))) sesGame = "";
            var cl = new List<FolderChips.Chip> { new FolderChips.Chip { Key = "", Label = "All", Count = all.Count } };
            foreach (var g in games) cl.Add(new FolderChips.Chip { Key = g.Key, Label = g.Key, Count = g.Count() });
            int none = all.Count(x => x.Game.Length == 0);
            if (chips && none > 0) cl.Add(new FolderChips.Chip { Key = NoGame, Label = "No game", Count = none });
            sesChips.Chips = cl;
            sesChips.Selected = sesGame;
            sesChips.Visible = chips;
            sesChips.Invalidate();
            sessionList.Bounds = new Rectangle(Theme.S(16), Theme.S(chips ? 106 : 74), Theme.S(440), Theme.S(chips ? 194 : 226));

            string q = sesSearch.Box.Text.Trim();
            Func<string, bool> has = t => !string.IsNullOrEmpty(t) && t.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
            var shown = all.Where(x => sesGame.Length == 0 || (sesGame == NoGame ? x.Game.Length == 0 : SameName(x.Game, sesGame)))
                           .Where(x => q.Length == 0 || has(x.Name) || has(x.Facts) || has(x.Notes) || has(x.Game));
            // starred first, then the order you picked
            IOrderedEnumerable<SessionInfo> ord = shown.OrderByDescending(x => x.Fav);
            if (cfg.SesSort == 1) ord = ord.ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            else if (cfg.SesSort == 2) ord = ord.ThenByDescending(x => StatOf(x.Name).Runs).ThenByDescending(x => StatOf(x.Name).Ms).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            else ord = ord.ThenByDescending(x => x.Modified);

            var rows = new List<Control>();
            foreach (var si in ord)
            {
                var row = new SessionRow(si) { Stat = StatText(si.Name), Current = currentSession != null && SameName(si.Name, currentSession) };
                row.Locked = ClickEngine.IsRunning;
                row.Act += (r, what) =>
                {
                    if (what == "load") LoadSession(r.Info, true);
                    else if (what == "details") OpenSessionDetails(r.Info);
                    else if (what == "fav") ToggleFav(r.Info);
                    else if (what == "menu") ShowSessionMenu(r);
                };
                rows.Add(row);
            }
            sesListCard.Title = all.Count > 0 ? "SESSIONS  ·  " + all.Count : "SESSIONS";
            UpdateBinButton();
            sesListCard.Invalidate();
            sessionList.EmptyText = all.Count == 0 ? "No saved sessions yet.\nSet things up, then press Save as new above." : "No session matches. Esc clears the search.";
            sessionList.SetRows(rows);
            sessionCache = null;
            UpdateNowUsing();
        }

        void ShowSessionMenu(SessionRow row)
        {
            if (ClickEngine.IsRunning) return;
            var info = row.Info;
            var m = DarkMenu();
            AddItem(m, "Load", () => LoadSession(info, true), true, true);
            AddItem(m, "Details...", () => OpenSessionDetails(info));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, info.Fav ? "Remove the star" : "Star it (keeps it on top)", () => ToggleFav(info));
            AddItem(m, "Rename...", () => RenameSession(info));
            AddItem(m, "Duplicate", () => DuplicateSession(info));
            AddItem(m, info.Tag.Length > 0 ? "Game: " + info.Tag + "..." : "Set its game...", () => SetSessionGame(info));
            AddItem(m, "Notes...", () => EditNotes(info));
            AddItem(m, string.IsNullOrEmpty(info.AutoApp) ? "Auto-load with an app..." : "Stop auto-loading with " + info.AutoApp, () => LinkSession(info));
            AddItem(m, string.IsNullOrEmpty(info.ScheduleAt) ? "Schedule..." : "Schedule (" + ScheduleForm.Describe(info.ScheduleOn, info.ScheduleAt, info.ScheduleDays) + ")...", () => EditSchedule(info));
            AddItem(m, "Export (to share)...", () => ExportSession(info));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Delete...", () => DeleteSession(info));
            m.Show(row, MenuPoint(row));
        }

        void ToggleFav(SessionInfo info)
        {
            try { Settings.SetMeta(info.Path, "fav", info.Fav ? null : "1"); }
            catch (Exception ex) { Flash("Couldn't change the star: " + ex.Message); return; }
            RefreshSessions();
            RefreshSessionDetails();
            Flash(info.Fav ? "\"" + info.Name + "\" is no longer starred" : "Starred \"" + info.Name + "\". Starred sessions stay on top.");
        }

        void SetSessionGame(SessionInfo info)
        {
            string t = PromptForm.Ask(this, "Which game is \"" + info.Name + "\" for?", "Game name, like Pet Simulator (empty = none)", info.Tag, true);
            if (t == null) return;
            t = t.Trim();
            if (t.Length > 40) t = t.Substring(0, 40);
            try { Settings.SetMeta(info.Path, "tag", t); }
            catch (Exception ex) { Flash("Couldn't save: " + ex.Message); return; }
            RefreshSessions();
            RefreshSessionDetails();
            Flash(t.Length == 0 ? "Game removed" : "\"" + info.Name + "\" is under " + t);
        }

        void ShowGameMenu(Point p)
        {
            var m = DarkMenu();
            foreach (var c in sesChips.Chips)
            {
                var k = c.Key;
                AddItem(m, c.Label + "  " + c.Count, () => { sesGame = k; RefreshSessions(); }, true, k == sesGame);
            }
            m.Show(sesChips, p);
        }

        void ShowGameChipMenu(string key, Point p)
        {
            if (key.Length == 0 || key == NoGame || ClickEngine.IsRunning) return;
            var tagged = Settings.ListSessions().Where(x => SameName(x.Tag, key)).ToList();
            if (tagged.Count == 0) { Flash("This group comes from the app the sessions auto-load with. Set a game to rename it."); return; }
            var m = DarkMenu();
            AddItem(m, "Rename this game...", () =>
            {
                string t = PromptForm.Ask(this, "Rename \"" + key + "\"", "Game name", key);
                if (t == null) return;
                t = t.Trim();
                if (t.Length > 40) t = t.Substring(0, 40);
                try { foreach (var x in tagged) Settings.SetMeta(x.Path, "tag", t); }
                catch (Exception ex) { Flash("Couldn't rename: " + ex.Message); }
                sesGame = t;
                RefreshSessions();
            });
            m.Show(sesChips, p);
        }

        // ---------------- now using, unsaved changes, auto-save, undo ----------------

        /// <summary>At startup: the session you used last is still "now using", compared with its saved file.</summary>
        void InitCurrentSession()
        {
            PurgeBin();
            string n = cfg.CurSession ?? "";
            if (n.Length == 0 || !File.Exists(Settings.SessionPath(n))) return;
            currentSession = n;
            sesBase = Settings.LoadFrom(Settings.SessionPath(n)).SessionLines();
            sesLastNow = null;
        }

        /// <summary>What you have now is what's saved: changes count from here.</summary>
        void SetSessionBase()
        {
            CollectSettings();
            sesBase = cfg.SessionLines();
            sesLastNow = string.Join("\n", sesBase);
            sesDirty = false;
            sesDiff = new List<string[]>();
            UpdateNowUsing();
        }

        /// <summary>Compares what you have with the saved session (about once a second, never while you type or run).</summary>
        void CheckSessionDirty(bool force = false)
        {
            if (currentSession == null || sesBase == null)
            {
                if (sesDirty) { sesDirty = false; sesDiff = new List<string[]>(); UpdateNowUsing(); }
                return;
            }
            if (!force && (ClickEngine.IsRunning || recording || applying || capturing != null || TypingInTextBox())) return;
            CollectSettings();
            string now = string.Join("\n", cfg.SessionLines());
            if (now == sesLastNow && !force) return;
            sesLastNow = now;
            bool d = now != string.Join("\n", sesBase);
            sesDiff = d ? SessionText.Diff(Settings.FromLines(sesBase), cfg) : new List<string[]>();
            if (d && sesDiff.Count == 0) sesDiff.Add(new[] { "Other settings", "", "changed" });
            sesDirty = d;
            if (d && cfg.SesAutoSave && !force && File.Exists(Settings.SessionPath(currentSession))) { WriteSession(currentSession, true, true); return; }
            UpdateNowUsing();
        }

        void UpdateSessionLive(bool running)
        {
            PlaylistTick(running);
            int now = Environment.TickCount;
            if (sesUndoLines != null && now - sesUndoUntil > 0) { sesUndoLines = null; UpdateNowUsing(); }
            if (now - sesCheckAt < 1000) return;
            sesCheckAt = now;
            if (!playOn) CheckSessionDirty();
        }

        void UpdateNowUsing()
        {
            if (sesNow == null) return;
            bool has = currentSession != null;
            bool run = ClickEngine.IsRunning;
            sesNow.SessionName = currentSession;
            sesNow.Mode = segMode.SelectedIndex;
            sesNow.Changes = sesDirty ? sesDiff.Count : 0;
            sesNow.AutoSave = cfg.SesAutoSave;
            sesNow.Invalidate();
            tips.SetToolTip(sesNow, sesDirty ? "Not saved yet: " + SessionText.DiffLine(sesDiff, 5) : has ? "Everything is saved in \"" + currentSession + "\"" : "Save what you have as a session to come back to it");
            btnSesSave.Visible = has;
            btnSesSave.Locked = run || !sesDirty;
            btnSesSaveNew.Primary = !has;
            btnSesSaveNew.Text = has ? "Save as new" : "Save as a session";
            btnSesSaveNew.Bounds = new Rectangle(Theme.S(has ? 374 : 300), Theme.S(12), Theme.S(has ? 82 : 156), Theme.S(34));
            btnSesSaveNew.Invalidate();
            bool undo = sesUndoLines != null;
            btnSesUndo.Visible = undo;
            lblSesHint.Visible = !undo;
            tglSesAuto.Visible = !undo;
            if (tglSesAuto.Checked != cfg.SesAutoSave) { applying = true; tglSesAuto.Checked = cfg.SesAutoSave; applying = false; }
            tglSesAuto.Locked = run || !has;
            lblSesAuto.Bounds = new Rectangle(Theme.S(undo ? 16 : 68), Theme.S(52), Theme.S(undo ? 350 : 262), Theme.S(30));
            lblSesAuto.Text = undo ? "Loaded \"" + sesUndoLoaded + "\". Undo brings back what you had."
                            : has ? "Auto-save changes into \"" + currentSession + "\"" : "Auto-save (save a session first)";
            lblSesAuto.Color = has || undo ? Theme.Text : Theme.Faint;
            lblSesAuto.Invalidate();
        }

        void SaveSessionChanges()
        {
            if (ClickEngine.IsRunning) return;
            if (currentSession == null || !File.Exists(Settings.SessionPath(currentSession))) { SaveSessionAsNew(); return; }
            WriteSession(currentSession, true);
        }

        void SaveSessionAsNew()
        {
            if (ClickEngine.IsRunning) return;
            string sug = sesSuggest.Length > 0 ? sesSuggest : currentSession != null ? currentSession + " 2" : "";
            string raw = PromptForm.Ask(this, "Save as a new session", "Name, like Leaf farm route", sug);
            if (raw == null) return;
            string name = Settings.CleanName(raw);
            if (name.Length == 0)
            {
                int n = 1;
                while (File.Exists(Settings.SessionPath("Session " + n))) n++;
                name = "Session " + n;
            }
            bool existed = File.Exists(Settings.SessionPath(name));
            if (existed && ChoiceForm.Ask(this, "\"" + name + "\" already exists", "Replace it with what you have now? Its notes, schedule, star and link are kept.", 0, "Replace it", "Cancel") != 0) return;
            sesSuggest = "";
            WriteSession(name, existed);
        }

        void WriteSession(string name, bool existed, bool quiet = false)
        {
            CollectSettings();
            try { cfg.SaveSession(name); }
            catch (Exception ex) { Flash("Couldn't save: " + ex.Message); return; }
            currentSession = name;
            cfg.CurSession = name;
            if (!quiet) KeepVersions();
            sesBase = cfg.SessionLines();
            sesLastNow = string.Join("\n", sesBase);
            sesDirty = false;
            sesDiff = new List<string[]>();
            if (quiet) UpdateNowUsing();
            else
            {
                RefreshSessions();
                Flash((existed ? "Saved changes into \"" : "Saved \"") + name + "\"");
            }
        }

        /// <summary>Ctrl+S: saves into the session you're using, or asks for a name.</summary>
        void QuickSave()
        {
            if (currentSession != null && File.Exists(Settings.SessionPath(currentSession))) { WriteSession(currentSession, true); return; }
            SelectTab(TabSessions);
            SaveSessionAsNew();
        }

        /// <summary>Unsaved changes when loading another session. False = don't load.</summary>
        bool OkToLeaveSession(string next, bool ask)
        {
            if (currentSession == null || SameName(next, currentSession)) return true;
            CheckSessionDirty(true);
            if (!sesDirty || !File.Exists(Settings.SessionPath(currentSession))) return true;
            if (cfg.SesAutoSave) { WriteSession(currentSession, true, true); return true; }
            if (!ask) return true;   // schedules, hotkeys and auto-load don't stop to ask (Undo still brings it back)
            int c = ChoiceForm.Ask(this, "\"" + currentSession + "\" has " + (sesDiff.Count == 1 ? "a change" : sesDiff.Count + " changes") + " you haven't saved",
                SessionText.DiffLine(sesDiff) + " Loading \"" + next + "\" replaces them.", 0, "Save, then load", "Load anyway", "Cancel");
            if (c == 0) { WriteSession(currentSession, true, true); return true; }
            return c == 1;
        }

        /// <summary>Closing the app with unsaved changes. False = stay open.</summary>
        bool AskSaveBeforeClose()
        {
            if (currentSession == null || ClickEngine.IsRunning || !File.Exists(Settings.SessionPath(currentSession))) return true;
            CheckSessionDirty(true);
            if (!sesDirty) return true;
            if (cfg.SesAutoSave) { WriteSession(currentSession, true, true); return true; }
            int c = ChoiceForm.Ask(Visible ? this : null, "Save changes to \"" + currentSession + "\"?",
                SessionText.DiffLine(sesDiff) + " " + AppInfo.Name + " keeps them either way; only the saved session won't have them.", 0, "Save", "Don't save", "Cancel");
            if (c == 0) WriteSession(currentSession, true, true);
            return c == 0 || c == 1;
        }

        void LoadSession(SessionInfo info, bool ask = false)
        {
            if (ClickEngine.IsRunning) return;
            if (!OkToLeaveSession(info.Name, ask)) return;
            CollectSettings();
            var undoLines = cfg.SessionLines();
            var undoBase = sesBase;
            string undoName = currentSession;
            var s = Settings.LoadFrom(info.Path);
            KeepVersions();                 // the macros you had, before they're replaced
            cfg.CopySessionFrom(s);
            ApplySession();
            RescaleForScreens();            // saved on another screen size: its spots fit this one
            cfg.Save();
            lastAutoLoaded = info.Path;
            currentSession = info.Name;
            KeepVersions();
            SetSessionBase();
            sesUndoLines = undoLines;
            sesUndoBase = undoBase;
            sesUndoName = undoName;
            sesUndoLoaded = info.Name;
            sesUndoUntil = Environment.TickCount + 60000;
            if (pages[TabSessions].Visible) RefreshSessions(); else UpdateNowUsing();
            Flash("Loaded \"" + info.Name + "\"");
        }

        void UndoLoad()
        {
            if (sesUndoLines == null || ClickEngine.IsRunning) return;
            var s = Settings.FromLines(sesUndoLines);
            KeepVersions();
            cfg.CopySessionFrom(s);
            ApplySession();
            cfg.Save();
            currentSession = sesUndoName;
            sesBase = sesUndoBase;
            sesLastNow = null;
            sesUndoLines = null;
            lastAutoLoaded = "";
            CheckSessionDirty(true);
            RefreshSessions();
            Flash(currentSession != null ? "Back to \"" + currentSession + "\" as you had it" : "Back to what you had before loading");
        }

        // ---------------- rename, duplicate, delete ----------------

        void RenameSession(SessionInfo info)
        {
            if (ClickEngine.IsRunning) return;
            string raw = PromptForm.Ask(this, "Rename \"" + info.Name + "\"", "New name", info.Name);
            if (raw == null) return;
            string name = Settings.CleanName(raw);
            if (name.Length == 0) { Flash("That name can't be used"); return; }
            if (name == info.Name) return;
            if (!SameName(name, info.Name) && File.Exists(Settings.SessionPath(name))) { Flash("A session named \"" + name + "\" already exists"); return; }
            try { File.Move(info.Path, Settings.SessionPath(name)); }
            catch (Exception ex) { Flash("Couldn't rename: " + ex.Message); return; }
            History.RenameSession(info.Name, name);
            if (histAll != null) foreach (var r in histAll) if (SameName(r.Session, info.Name)) r.Session = name;
            if (currentSession != null && SameName(currentSession, info.Name)) { currentSession = name; cfg.CurSession = name; cfg.Save(); }
            SessionRenamed(info.Name, name);
            RefreshSessions();
            Flash("Renamed to \"" + name + "\"");
        }

        static string FreeSessionName(string baseName)
        {
            baseName = Settings.CleanName(baseName);
            if (baseName.Length == 0) baseName = "Session";
            string name = baseName;
            for (int i = 2; File.Exists(Settings.SessionPath(name)); i++) name = baseName + " " + i;
            return name;
        }

        void DuplicateSession(SessionInfo info)
        {
            string name = FreeSessionName(info.Name + " copy");
            try
            {
                // the copy keeps the setup, notes and game, but not the link, schedule or star (one app, one session; no double runs)
                var lines = File.ReadAllLines(info.Path, System.Text.Encoding.UTF8)
                    .Where(l => !l.StartsWith("autoApp=") && !l.StartsWith("schedule") && !l.StartsWith("fav="));
                Settings.SafeWrite(Settings.SessionPath(name), lines);
            }
            catch (Exception ex) { Flash("Couldn't duplicate: " + ex.Message); return; }
            RefreshSessions();
            Flash("Made \"" + name + "\"");
        }

        void DeleteSession(SessionInfo info)
        {
            if (ClickEngine.IsRunning) return;
            if (!DeleteSessionFile(info)) return;
            if (currentSession != null && SameName(currentSession, info.Name)) { currentSession = null; sesBase = null; sesDirty = false; cfg.CurSession = ""; cfg.Save(); }
            CloseSessionDetails();
            RefreshSessions();
        }

        // ---------------- link, export, import ----------------

        void LinkSession(SessionInfo info)
        {
            if (ClickEngine.IsRunning) return;
            try
            {
                if (!string.IsNullOrEmpty(info.AutoApp))
                {
                    Settings.SetAutoApp(info.Path, null);
                    RefreshSessions();
                    Flash("\"" + info.Name + "\" no longer auto-loads");
                    return;
                }
                string app = WithWindowHidden(() =>
                {
                    var p = PickOverlay.Pick("Click the app or game window to link with \"" + info.Name + "\".     Esc to cancel");
                    if (!p.HasValue) return null;
                    IntPtr w = WindowFromPoint(p.Value);
                    IntPtr root = w == IntPtr.Zero ? IntPtr.Zero : GetAncestor(w, 2);
                    return ProcessNameOf(root != IntPtr.Zero ? root : w);
                });
                if (app == null) return;
                if (app.Length == 0 || app.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                {
                    Flash("Click on an app's window (not the desktop or " + AppInfo.Name + ")");
                    return;
                }
                Settings.SetAutoApp(info.Path, app);
                lastFgName = "";
                lastAutoLoaded = info.Path;   // it's what you have now; load again only after another session
                RefreshSessions();
                Flash("\"" + info.Name + "\" now loads when " + app + " is in front");
            }
            catch (Exception ex) { Flash("Couldn't link: " + ex.Message); }
        }

        void ExportSession(SessionInfo info)
        {
            using (var d = new SaveFileDialog
            {
                FileName = info.Name + Settings.ExportExt,
                Filter = AppInfo.Name + " session (*" + Settings.ExportExt + ")|*" + Settings.ExportExt,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Title = "Export session"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    RefreshTargets();
                    var imgs = targets;
                    var s = Settings.LoadFrom(info.Path);
                    int n = s.Mode == 3 ? imgs.Count(t => s.IsImgOn(t.Name) && t.Group != Template.HiddenGroup) : 0;
                    Settings.Export(info.Path, d.FileName, s.Mode == 3 ? imgs : new List<Template>());
                    Flash("Exported \"" + info.Name + "\"" + (n > 0 ? " with " + n + (n == 1 ? " image" : " images") : ""));
                }
                catch (Exception ex) { Flash("Couldn't export: " + ex.Message); }
            }
        }

        void ImportSession()
        {
            if (ClickEngine.IsRunning) return;
            using (var d = new OpenFileDialog
            {
                Filter = AppInfo.Name + " session (*" + Settings.ExportExt + ";*.ini)|*" + Settings.ExportExt + ";*.ini",
                Title = "Import session"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int imgs;
                    string name = Settings.Import(d.FileName, Template.Folder, out imgs);
                    RefreshSessions();
                    RefreshTargets();
                    Flash("Imported \"" + name + "\"" + (imgs > 0 ? " and " + imgs + (imgs == 1 ? " image" : " images") : ""));
                }
                catch (Exception ex) { Flash("Couldn't import: " + ex.Message); }
            }
        }

        // ----- starter sessions: ready-made setups for first-timers

        class Starter { public string Name, About, After; public string[] Lines; }

        static readonly Starter[] Starters =
        {
            new Starter { Name = "Simulator clicker", About = "Clicks where your mouse is, 10 per second, with human timing and short breaks",
                Lines = new[] { "mode=0", "unit=0", "speed=10", "button=0", "humanOn=1", "humanPct=15", "humanPx=3", "breakOn=1", "breakEvery=60", "breakFor=3" },
                After = "Put your mouse where it should click and press Start." },
            new Starter { Name = "Hatch eggs", About = "Clicks one spot 3 times a second",
                Lines = new[] { "mode=1", "unit=0", "speed=3", "button=0", "humanOn=1", "humanPct=10", "humanPx=2" },
                After = "Now click the egg (or button) it should press." },
            new Starter { Name = "Menu clicker (slow)", About = "Clicks one spot twice a second, for menus and buttons",
                Lines = new[] { "mode=1", "unit=0", "speed=2", "button=0" },
                After = "Now click the button it should press." },
            new Starter { Name = "Press E again and again", About = "A macro: press E, wait about half a second, repeat",
                Lines = new[] { "mode=4", "slotName1=Press E", "macroSlot=0", "macro=0,69,0,0,0,,0,0,0,0,0,0,0,0,0;5,0,0,400,0,,0,0,0,0,0,0,0,0,700" },
                After = "Change the key in the Macro tab if your game uses another one." },
            new Starter { Name = "Walk back and forth", About = "A macro: hold W, then S, for 1.5 seconds each (keeps you moving)",
                Lines = new[] { "mode=4", "slotName1=Walk", "macroSlot=0", "macro=1,87,0,1500,0,,0,0,0,0,0,0,0,0,0;1,83,0,1500,0,,0,0,0,0,0,0,0,0,0;5,0,0,300,0,,0,0,0,0,0,0,0,0,600" },
                After = "Click your game, then press Start." },
            new Starter { Name = "Click a button when it shows up", About = "Finds a picture on screen and clicks it once each time it appears",
                Lines = new[] { "mode=3", "imgOnce=1", "imgLevel=1", "imgReturn=1" },
                After = "Now capture the button: drag a box around it." },
            new Starter { Name = "Idle game (fast)", About = "50 clicks per second where your mouse is. Single-player games only",
                Lines = new[] { "mode=0", "unit=0", "speed=50", "button=0" },
                After = "Single-player only: online games can flag this speed." },
        };

        void ShowStarters(Control anchor)
        {
            if (ClickEngine.IsRunning || recording) return;
            var m = DarkMenu();
            foreach (var st in Starters)
            {
                var it = new ToolStripMenuItem(st.Name + "\n" + st.About) { Padding = new Padding(Theme.S(4), Theme.S(4), Theme.S(4), Theme.S(4)) };
                var s0 = st;
                it.Click += (s, e) => BeginInvoke(new Action(() => UseStarter(s0)));
                m.Items.Add(it);
            }
            m.Show(anchor, new Point(0, anchor.Height));
        }

        void UseStarter(Starter st)
        {
            var s = Settings.FromLines(st.Lines);
            s.X = cfg.X; s.Y = cfg.Y;                      // keep your current spot and points
            s.Points = cfg.Points.Select(p => p.Clone()).ToList();
            cfg.CopySessionFrom(s);
            ApplySession();
            cfg.Save();
            currentSession = null;
            sesBase = null;
            sesSuggest = st.Name;                          // ready to save as your own
            Log.Info("Starter: " + st.Name);
            Flash("\"" + st.Name + "\" is set up. " + st.After);
            if (s.Mode == 1) BeginInvoke(new Action(PickFixed));
            else if (s.Mode == 3) { SelectTab(TabImage); BeginInvoke(new Action(() => CaptureTarget(false))); }
            else if (s.Mode == 4) SelectTab(TabKeys);
            else SelectTab(TabClick);
        }

        void EditSchedule(SessionInfo info)
        {
            using (var f = new ScheduleForm(info.Name, info.ScheduleOn, info.ScheduleAt, info.ScheduleDays))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (f.Removed) Settings.SetSchedule(info.Path, false, "", 0);
                    else Settings.SetSchedule(info.Path, f.On, f.At, f.Days);
                }
                catch (Exception ex) { Flash("Couldn't save the schedule: " + ex.Message); return; }
                RefreshSessions();
                sessionCache = null;
                Flash(f.Removed ? "Schedule removed" : !f.On ? "Schedule saved, but turned off"
                      : "\"" + info.Name + "\" starts by itself at " + f.At + (f.Days == 1 ? " on weekdays" : f.Days == 2 ? " on weekends" : " every day"));
                if (!f.Removed && f.On && !Startup.IsEnabled) Flash("Tip: turn on Start with Windows (Settings) so the schedule works after a restart");
            }
        }

        string lastScheduleMinute = "";
        int scheduleTick;

        /// <summary>Checked every few seconds: starts a scheduled session when its minute comes.</summary>
        void CheckSchedules()
        {
            var now = DateTime.Now;
            string minute = now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            if (minute == lastScheduleMinute) return;
            lastScheduleMinute = minute;
            string hm = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (sessionCache == null) sessionCache = Settings.ListSessions();
            var due = sessionCache.FirstOrDefault(x => x.ScheduleOn && x.ScheduleAt == hm && ScheduleForm.DayMatches(x.ScheduleDays, now.DayOfWeek));
            if (due == null) return;
            if (ClickEngine.IsRunning || recording)
            {
                Log.Info("Schedule for \"" + due.Name + "\" skipped: something was already running");
                TrayNote("Schedule skipped", "\"" + due.Name + "\" was due, but a run was already going.");
                return;
            }
            Log.Info("Schedule: starting \"" + due.Name + "\"");
            LoadSession(due, false);
            TrayNote("Starting \"" + due.Name + "\"", "Scheduled for " + hm + ". " + Settings.KeyName(cfg.HkStart) + " stops it.");
            startAlone = true;
            StartClicking(5000);   // a few seconds to see it coming
        }

        void EditNotes(SessionInfo info)
        {
            string t = PromptForm.Ask(this, "Notes for \"" + info.Name + "\"", "What it's for, which game or world, anything to remember", info.Notes ?? "", true);
            if (t == null) return;
            try { Settings.SetNotes(info.Path, t); }
            catch (Exception ex) { Flash("Couldn't save the notes: " + ex.Message); return; }
            RefreshSessions();
            Flash(t.Trim().Length == 0 ? "Notes removed" : "Notes saved");
        }

        /// <summary>The session hotkey: loads the next saved session (A to Z, then from the top) and says which on top of the game.</summary>
        void NextSession()
        {
            var all = Settings.ListSessions().OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (all.Count == 0) { Flash("No saved sessions yet. Save one in the Sessions tab."); ShowBadge("No saved sessions yet"); return; }
            int at = currentSession == null ? -1 : all.FindIndex(x => string.Equals(x.Name, currentSession, StringComparison.OrdinalIgnoreCase));
            var next = all[(at + 1) % all.Count];
            LoadSession(next, false);
            ShowBadge("Session " + ((at + 1) % all.Count + 1) + "/" + all.Count + " · " + next.Name);
        }

        string badgeText;
        int badgeUntil;

        /// <summary>Shows a short note in the status badge on top of the game for 2.5 seconds (when the badge is on).</summary>
        void ShowBadge(string text)
        {
            badgeText = text;
            badgeUntil = Environment.TickCount + 2500;
        }
    }

    /// <summary>"Now using": the session's kind icon, its name, and whether it has changes you haven't saved.</summary>
    class NowUsingLabel : SkControl
    {
        public string SessionName;
        public int Mode, Changes;
        public bool AutoSave;
        public override bool Clickable { get { return false; } }

        protected override void Draw(Graphics g)
        {
            bool has = SessionName != null;
            float ts = Theme.SF(32);
            var tr = new RectangleF(Theme.SF(4), (Height - ts) / 2f, ts, ts);
            Color kc = has ? SessionText.KindColor(Mode) : Theme.Faint;
            using (var b = new SolidBrush(Color.FromArgb(55, kc))) g.FillRectangle(b, tr);
            Glyphs.Draw(g, has ? SessionText.KindGlyph(Mode) : "bookmark", tr.X + ts / 2f, tr.Y + ts / 2f, ts * 0.5f, kc);
            float x0 = tr.Right + Theme.SF(12), w = Width - x0;
            Theme.DrawText(g, "NOW USING", Theme.F(9.5f, true), Theme.Faint, new RectangleF(x0, 0, w, Height * 0.42f), StringAlignment.Near, StringAlignment.Far);
            var nr = new RectangleF(x0, Height * 0.44f, w, Height * 0.56f);
            if (!has)
            {
                Theme.DrawText(g, "Not saved as a session yet", Theme.F(12.5f, true), Theme.Muted, nr, StringAlignment.Near, StringAlignment.Near);
                return;
            }
            var nf = Theme.F(14f, true);
            string state = Changes > 0 ? (Changes == 1 ? "1 change not saved" : Changes + " changes not saved") : AutoSave ? "auto-saved" : "saved";
            var sf = Theme.F(11f);
            float stateW = g.MeasureString(state, sf).Width + Theme.SF(18);
            float nameW = Math.Min(w - stateW, g.MeasureString(SessionName, nf).Width + Theme.SF(2));
            Theme.DrawText(g, SessionName, nf, Theme.Text, new RectangleF(x0, nr.Y, Math.Max(1f, nameW), nr.Height), StringAlignment.Near, StringAlignment.Near);
            float dx = x0 + nameW + Theme.SF(8), dy = nr.Y + Theme.SF(9);
            Color dc = Changes > 0 ? Color.FromArgb(245, 176, 65) : Theme.Accent2;
            using (var b = new SolidBrush(dc)) g.FillEllipse(b, dx, dy - Theme.SF(3.5f), Theme.SF(7), Theme.SF(7));
            Theme.DrawText(g, state, sf, Changes > 0 ? Theme.Text : Theme.Muted, new RectangleF(dx + Theme.SF(11), nr.Y + Theme.SF(1), stateW, Theme.SF(17)), StringAlignment.Near, StringAlignment.Center);
        }
    }
}
