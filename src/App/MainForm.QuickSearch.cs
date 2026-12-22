using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    partial class MainForm
    {
        QuickSearchForm quickOpen;

        /// <summary>Ctrl+K: one box that finds any tab, setting, macro, session, theme or action.</summary>
        void ShowQuickSearch()
        {
            if (quickOpen != null && !quickOpen.IsDisposed) { quickOpen.Activate(); return; }
            var items = QuickItems();
            var f = quickOpen = new QuickSearchForm(items) { TopMost = TopMost };
            var area = Screen.FromControl(this).WorkingArea;
            int x = Left + (Width - Theme.S(460)) / 2, y = Top + Theme.S(56);
            f.Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Theme.S(460), x)), Math.Max(area.Top, y));
            f.FormClosed += (s, e) =>
            {
                quickOpen = null;
                var pick = f.Chosen;
                if (pick != null && pick.Run != null) BeginInvoke(new Action(() => { try { pick.Run(); } catch (Exception ex) { Log.Error(ex, "Quick search"); } }));
            };
            f.Show(this);
        }

        List<QuickItem> QuickItems()
        {
            var list = new List<QuickItem>();
            Action<string, string, string, string, Action> add = (kind, title, words, icon, run) =>
            {
                if (string.IsNullOrWhiteSpace(title)) return;
                list.Add(new QuickItem { Kind = kind, Title = title.Trim(), Words = words ?? "", Icon = icon ?? "search", Run = run });
            };
            Action<string> keys = k => { if (list.Count > 0) list[list.Count - 1].Keys = k; };

            // Actions first: an empty box shows these.
            bool busy = ClickEngine.IsRunning;
            add("Action", busy ? "Stop" : "Start", "run go play begin stop halt", busy ? "stop" : "right", ToggleFromButton);
            keys(HotkeyText(cfg.HkStart));
            add("Action", recording ? "Stop recording" : "Record a macro", "record macro keys mouse", "record", () => { SelectTab(TabKeys); ToggleRecord(); });
            keys(HotkeyText(cfg.HkRecord));
            add("Action", "New macro", "add empty slot macro", "plus", () => { SelectTab(TabKeys); NewSlot(); });
            add("Action", "Save the session", "save session quick", "save", QuickSave);
            keys("Ctrl+S");
            add("Action", "Back up everything now", "backup export zip save copy", "save", BackupAll);
            add("Action", "Restore a backup", "restore import backup zip undo daily", "folder", ShowRestoreMenu);
            add("Action", "Check for updates", "update version new", "import", () => CheckForUpdate(true));
            add("Action", "Mini mode", "small compact overlay mini", "export", EnterMini);
            add("Action", TopMost ? "Stop staying on top" : "Stay on top of other windows", "pin on top topmost", "up", () => SetTopMost(!TopMost));
            add("Action", "Test run (no clicks)", "dry run test safe practice", "eye", ToggleDryRun);
            add("Action", "Edit the macro as text", "text script code view", "pencil", () => { SelectTab(TabKeys); ShowTextView(); });
            keys("Ctrl+T");
            add("Action", "Find in the macro", "find search steps macro", "search", () => { SelectTab(TabKeys); OpenFind(); });
            keys("Ctrl+F");
            add("Action", "Find a repeat and loop it", "loop finder repeat pattern shorten macro steps laps", "loop", () => { SelectTab(TabKeys); LoopTheRepeat(); });
            add("Action", "Places: the map of your game", "places map screens navigate route go to where am i teach menu shop lobby find way", "map", () => { SelectTab(TabKeys); ShowPlaces(); });
            add("Action", "Teach places by playing", "places map screens learn record watch", "record", () => { SelectTab(TabKeys); BeginInvoke((Action)StartTeach); });
            Action<Action> graph = go => { SelectTab(TabFlow); FlowTakeKeys(); BeginInvoke(go); };
            add("Action", "Ready-made sequences", "sequence recipes templates starter farm clicker cooldown skills popup bar random afk", "star", () => { SelectTab(TabSequence); BeginInvoke((Action)ShowRecipes); });
            add("Action", "Rehearse the sequence (no clicks)", "sequence dry run test try preview practice ghost", "eye", () => { SelectTab(TabSequence); BeginInvoke((Action)Rehearse); });
            add("Action", "The beat grid", "sequence rhythm music drum machine step sequencer combo pattern song bpm tap", "list", () => { SelectTab(TabSequence); BeginInvoke((Action)(() => { if (!ClickEngine.IsRunning && !recording) segOrder.SelectedIndex = 4; })); });
            add("Action", "Edit the sequence on the screen", "sequence overlay stage points drag move place waits show all", "crosshair", () => { SelectTab(TabSequence); BeginInvoke((Action)OpenStage); });
            add("Action", "Smart waits for the sequence", "sequence speed faster lag wait button shows up pictures", "clock", () => { SelectTab(TabSequence); BeginInvoke((Action)(() => { if (!OnBeat) ToggleSmart(); })); });
            add("Action", "A key for this sequence (combo)", "sequence hotkey combo play once on top", "keyboard", () => { SelectTab(TabSequence); BeginInvoke((Action)(() => AskComboKey(cfg.SeqName))); });
            add("Action", "How the last sequence run went", "sequence report missed slow found stats points", "chart", () => { SelectTab(TabSequence); BeginInvoke((Action)ShowSeqReport); });
            add("Action", "Ghost run (play the macro without clicking)", "circuit beta graph simulate simulation test try preview dry", "play", () => graph(() => FlowGhostRun(0)));
            add("Action", "Ready-made circuits", "circuit beta graph ideas recipes templates starter macro farm sell boss heal fishing buy eggs reconnect", "star", () => graph(ShowIdeas));
            add("Action", "Rewind the last run", "circuit beta graph replay timeline history time travel what happened screen video black box", "undo", () => graph(FlowRewind));
            add("Action", "Macro forecast", "circuit beta graph predict per hour rounds time estimate slow never", "chart", () => graph(() => FlowShowCard(CardForecast)));
            add("Action", "Stress test the macro", "circuit beta graph lab what if goes wrong picture missing stuck forever limit break fail safe", "check", () => graph(() => FlowShowCard(CardStress)));
            add("Action", "Tune up the macro", "circuit beta graph lab faster shorter clean ideas optimize waits repeat merge", "gear", () => graph(() => FlowShowCard(CardTune)));
            add("Action", "Compare with an older version", "circuit beta graph lab changes diff history before after different", "undo", () => graph(() => FlowShowCard(CardCompare)));
            add("Action", "Set a goal (how long until...)", "circuit beta graph lab forecast target gold reach time how long", "star", () => graph(FlowAskGoal));
            add("Action", "Save a run as a GIF", "circuit beta graph share animation video record export picture", "export", () => graph(FlowSaveGif));
            add("Action", "Map of all macros", "circuit beta graph overview run each other", "map", () => graph(() => FlowSetMap(true)));
            add("Action", "Bigger app", "zoom size larger scale", "plus", () => SetZoom(SnapZoom(cfg.UiZoom) + ZoomStep));
            keys("Ctrl+Plus");
            add("Action", "Smaller app", "zoom size smaller scale", "down", () => SetZoom(SnapZoom(cfg.UiZoom) - ZoomStep));
            keys("Ctrl+Minus");
            add("Action", "Normal app size", "zoom reset 100", "check", () => SetZoom(100));
            keys("Ctrl+0");
            add("Action", "Play the session playlist", "playlist sessions queue", "route", () => { SelectTab(TabSessions); StartPlaylist(); });
            add("Action", "Tutorial", "help tour guide learn", "cursor", ShowTutorial);
            keys("F1");
            add("Action", "What's new", "changelog release notes version", "more", ShowChangelog);
            add("Action", "Report a bug", "bug issue problem crash log", "share", ReportBug);
            add("Action", "Gallery: macros shared by players", "gallery community shared share download import macros store library", "star", () => { SelectTab(TabSessions); ShowGallery(); });
            add("Action", "Click without moving my mouse", "background window mouse free keep using pc minimized behind send post game window", "link",
                () => { SelectTab(TabClick); cardWin.Folded = false; LayoutClickPage(); clickScroll.ScrollToTop(cardWin, 0); });
            add("Action", "Macro health", "health reliable reliability score fails failing broken smart wait waits shorter faster", "chart", () => { SelectTab(TabKeys); ShowHealth(); });
            add("Action", "What it saw (miss snapshots)", "miss missed not found snapshot screenshot why recapture", "image", () => ShowMisses(null));
            add("Action", "Open the Screenshots folder", "screenshot screenshots shot folder pictures saved", "folder", OpenScreenshots);
            add("Action", "Where it clicked (heat map)", "heat map heatmap clicks spots where stats", "cursor", () => { SelectTab(TabStats); if (heatCard != null) statScroll.ScrollToTop(heatCard, 0); });

            // Tabs
            string[] tabNames = { "Click", "Sequence", "Image", "Macro", "Circuit", "Sessions", "Settings", "Stats" };
            string[] tabWords = { "auto click speed cps", "points spots order", "find picture image color", "keys steps logic record", "beta flow graph nodes blocks wires map", "save load profiles", "options hotkeys theme", "history numbers clicks" };
            for (int i = 0; i < tabNames.Length; i++)
            {
                int t = i;
                add("Tab", tabNames[i] + " tab", tabWords[i], "right", () => { SelectTab(t); FollowTab(t); FlowTakeKeys(); });
                keys("Ctrl+" + (i + 1));
            }

            // Settings and Click-tab options, from the cards on those pages.
            AddCardItems(list, setScroll, TabSettings, "Setting");
            AddCardItems(list, clickScroll, TabClick, "Click tab");

            // Macros
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                if (cfg.SlotUnused(k)) continue;
                int slot = k;
                string tag = cfg.SlotTags[k] ?? "", note = cfg.SlotNotes[k] ?? "";
                add("Macro", cfg.SlotNames[k], tag + " " + note + (cfg.SlotFavs[k] ? " star favorite" : ""), "keyboard", () => { SelectTab(TabKeys); FollowTab(TabKeys); SelectSlot(slot); });
                keys(HotkeyText(cfg.SlotKeys[k]));
            }

            // Sessions
            try
            {
                foreach (var si in Settings.ListSessions().OrderByDescending(s => s.Fav).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var info = si;
                    add("Session", si.Name, "load " + si.Tag + " " + si.Notes + " " + si.Facts, "folder", () => LoadSession(info, true));
                }
            }
            catch (Exception ex) { Log.Error(ex, "Quick search sessions"); }

            // Themes
            for (int k = 0; k < Theme.Themes.Length; k++)
            {
                int th = k;
                add("Theme", Theme.Themes[k].Name + " theme", "look color colour style", "bookmark", () => PickTheme(th));
            }
            return list;
        }

        /// <summary>One item per card, plus one per labelled row inside it. Picking it opens the page and outlines the card.</summary>
        void AddCardItems(List<QuickItem> list, ScrollPanel sp, int tab, string kind)
        {
            if (sp == null) return;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var card in sp.Content.Controls.OfType<Card>().Where(c => c.Visible || c.Parent != null).OrderBy(c => c.Top))
            {
                var c = card;
                string cardTitle = Nice(c.Title);
                if (cardTitle.Length == 0) continue;
                Action go = () =>
                {
                    SelectTab(tab);
                    sp.ScrollToTop(c, Theme.S(40));
                    c.Found = true;
                    var t = new Timer { Interval = 2500 };
                    t.Tick += (s, e) => { t.Stop(); t.Dispose(); c.Found = false; };
                    t.Start();
                };
                string extra = string.Join(" ", SearchWords.Where(kv => c.Title.StartsWith(kv.Key, StringComparison.Ordinal)).Select(kv => kv.Value));
                if (seen.Add(cardTitle)) list.Add(new QuickItem { Kind = kind, Title = cardTitle, Words = extra, Icon = "gear", Run = go });
                foreach (Control k in c.Controls)
                {
                    string label = null, sub = "";
                    var tl = k as TextLabel; if (tl != null) label = tl.Text;
                    var il = k as InfoLabel; if (il != null) { label = il.Title; sub = il.Sub; }
                    label = Nice(label);
                    if (label.Length < 3 || label.Length > 48 || !seen.Add(label)) continue;
                    list.Add(new QuickItem { Kind = kind, Title = label, Words = cardTitle + " " + sub, Icon = "gear", Run = go });
                }
            }
        }

        static string HotkeyText(int vk) { return vk > 0 ? Settings.KeyName(vk) : ""; }

        /// <summary>"WHILE RUNNING · 3" becomes "While running".</summary>
        static string Nice(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = s.Trim();
            int dot = s.IndexOf(" · ", StringComparison.Ordinal);
            if (dot > 0) s = s.Substring(0, dot);
            if (s.Length > 1 && s == s.ToUpperInvariant()) s = s.Substring(0, 1) + s.Substring(1).ToLowerInvariant();
            return s;
        }
    }
}
