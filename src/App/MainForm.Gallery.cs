using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The community gallery (Sessions > Gallery): import shared macros as sessions, keep them up to date when
    /// their author fixes them, share your own, and a hint when you open a game the gallery has macros for.
    /// </summary>
    partial class MainForm
    {
        PillButton btnGallery;

        void ShowGallery() { ShowGallery(null); }

        void ShowGallery(string game)
        {
            if (ClickEngine.IsRunning) { Flash("Stop the run first, then open the Gallery"); return; }
            Gallery.Links();
            using (var f = new GalleryForm(game ?? cfg.WinApp) { TopMost = TopMost })
            {
                f.Imported = () => Gallery.Links().Where(k => File.Exists(Settings.SessionPath(k.Session))).ToDictionary(k => k.Id, k => k.Version);
                f.DoImport = (e, file) => ImportFromGallery(e, file, true);
                f.ShareYours = () => ShareToGallery(f);
                f.MyScore = e =>
                {
                    var link = Gallery.Links().FirstOrDefault(k => k.Id == e.Id);
                    if (link == null || !File.Exists(Settings.SessionPath(link.Session))) return null;
                    var ses = Settings.LoadFrom(Settings.SessionPath(link.Session));
                    var parts = new List<string>();
                    for (int i = 0; i < Settings.SlotCount; i++)
                    {
                        if (ses.Slots[i].Count == 0) continue;
                        int runs, clean = CleanRuns(link.Session, ses.SlotNames[i], out runs);
                        if (runs > 0) parts.Add("  " + ses.SlotNames[i] + ": " + Gallery.Score(clean, runs));
                    }
                    return parts.Count == 0 ? null : "ON YOUR PC\n" + string.Join("\n", parts);
                };
                f.MineFile = e =>
                {
                    var link = Gallery.Links().FirstOrDefault(k => k.Id == e.Id);
                    string path = link == null ? null : Settings.SessionPath(link.Session);
                    return path != null && File.Exists(path) ? path : null;
                };
                f.ShowDialog(this);
            }
        }

        /// <summary>
        /// Imports a gallery macro as a session, or updates the session it became before. Its macros as they were go
        /// into Version history first. Asks before replacing macros you changed (when <paramref name="ask"/>).
        /// Gives what happened, or null when nothing did.
        /// </summary>
        string ImportFromGallery(Gallery.Entry e, string file, bool ask)
        {
            if (ClickEngine.IsRunning) return "Stop the run first";
            try
            {
                var links = Gallery.Links();
                var link = links.FirstOrDefault(k => k.Id == e.Id);
                bool update = link != null && File.Exists(Settings.SessionPath(link.Session));
                string picDir = Template.DirOf(Gallery.PictureGroup(e));
                int imgs;
                string name;
                if (update)
                {
                    string path = Settings.SessionPath(link.Session);
                    bool changed = link.Hash.Length > 0 && Gallery.MacroHash(path) != link.Hash;
                    if (changed)
                    {
                        if (!ask) return null;
                        var r = MessageBox.Show(this, "You changed the macros of \"" + link.Session + "\" since you imported it.\n\n"
                                                    + "Yes: take the new version from the gallery (yours stays in each macro's Version history).\n"
                                                    + "No: keep yours.", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (r != DialogResult.Yes) return "Kept your version of \"" + link.Session + "\"";
                    }
                    // keep its macros as they are now, so the update can be undone from Version history
                    var old = Settings.LoadFrom(path);
                    for (int i = 0; i < Settings.SlotCount; i++)
                        if (old.Slots[i].Count > 0) MacroHistory.Save(link.Session, i, old.SlotNames[i], old.Slots[i]);
                    try { if (Directory.Exists(picDir)) Directory.Delete(picDir, true); } catch { }   // its new pictures replace the old ones
                    name = Settings.Import(file, picDir, out imgs, link.Session);
                }
                else
                {
                    name = Settings.Import(file, picDir, out imgs);
                    if (link == null) links.Add(link = new Gallery.Link { Id = e.Id });
                }
                link.Session = name;
                link.Version = e.Version;
                link.Hash = Gallery.MacroHash(Settings.SessionPath(name));
                Gallery.SaveLinks();
                RefreshSessions();
                RefreshTargets();
                Log.Info((update ? "Gallery update: " : "Gallery import: ") + e.Id + " v" + e.Version + " as \"" + name + "\"");
                if (update && currentSession == name)
                {
                    var info = Settings.ListSessions().FirstOrDefault(x => x.Name == name);
                    if (info != null) LoadSession(info);   // the session you have open: show the new version
                }
                return update ? "Updated \"" + name + "\" to version " + e.Version
                              : "Imported as the session \"" + name + "\"" + (imgs > 0 ? " with " + imgs + (imgs == 1 ? " picture" : " pictures") : "") + ". Load it from Sessions.";
            }
            catch (Exception ex) { return "Couldn't import it: " + ex.Message; }
        }

        /// <summary>Saves your session as a file for the gallery and opens the form to send it in.</summary>
        void ShareToGallery(IWin32Window owner)
        {
            if (string.IsNullOrEmpty(currentSession) || !File.Exists(Settings.SessionPath(currentSession)))
            {
                MessageBox.Show(owner, "Save your setup as a session first (Sessions tab > Save as new), then share it.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                RefreshTargets();
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                // .txt: GitHub takes text files as attachments
                string dest = Path.Combine(dir, Settings.CleanName(currentSession) + " (for the gallery)" + Settings.ExportExt + ".txt");
                // the pictures it needs: its macros' pictures (and Find image's, for a Find image session)
                var ses = Settings.LoadFrom(Settings.SessionPath(currentSession));
                var imgs = ses.Mode == 3 ? targets : targets.Where(t => ses.Slots.Any(sl => sl.Any(st => st.Pictures().Contains(t.Name)))).ToList();
                // a session that would do nothing for others: say why instead of sharing it
                string empty = ses.Mode == 4 && ses.Slots.All(sl => sl.Count == 0)
                    ? "\"" + currentSession + "\" is set to Macro mode, but its macros have no steps, so it would do nothing for others."
                    : ses.Mode == 3 && !imgs.Any(t => ses.IsImgOn(t.Name))
                    ? "\"" + currentSession + "\" finds pictures, but none of its pictures are turned on, so it would do nothing for others."
                    : null;
                if (empty != null)
                {
                    MessageBox.Show(owner, empty + "\n\nLoad it, pick the mode it really uses (for example Find image), press Save on the Sessions tab, then share it again.",
                                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Settings.Export(Settings.SessionPath(currentSession), dest, imgs);
                // how often each macro worked for you (Macro health), so people can see it's reliable
                var scores = new List<string>();
                for (int i = 0; i < Settings.SlotCount; i++)
                {
                    if (ses.Slots[i].Count == 0) continue;
                    int runs, clean = CleanRuns(currentSession, ses.SlotNames[i], out runs);
                    if (runs == 0) continue;
                    scores.Add(Gallery.HealthLine(i, clean, runs));
                }
                if (scores.Count > 0) File.AppendAllLines(dest, scores, System.Text.Encoding.UTF8);
                // the size the game is drawn at, for pictures that don't have one yet, so they fit other screens
                string now = PictureRef(FindGameWindow());
                if (now.Length > 1)
                {
                    var refs = new Dictionary<string, string>(ses.PicRefs, StringComparer.OrdinalIgnoreCase);
                    foreach (var t in imgs) if (!t.IsColor && !refs.ContainsKey(t.Name)) refs[t.Name] = now;
                    string line = "picRefs=" + string.Join("|", refs.Select(kv => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(kv.Key)) + ":" + kv.Value.Split(';')[0]));
                    var lines = File.ReadAllLines(dest, System.Text.Encoding.UTF8).Where(l => !l.StartsWith("picRefs=")).ToList();
                    lines.Insert(Math.Min(1, lines.Count), line);
                    File.WriteAllLines(dest, lines, System.Text.Encoding.UTF8);
                }
                try { Process.Start("explorer.exe", "/select,\"" + dest + "\""); } catch { }
                try { Process.Start(Gallery.SubmitUrl + "&title=" + Uri.EscapeDataString("Gallery: " + currentSession)); } catch { }
                MessageBox.Show(owner, "Saved \"" + Path.GetFileName(dest) + "\" on your desktop.\n\n"
                                      + "Your browser opens the gallery form: say what it does and which game it's for, and drag that file into the form. "
                                      + "Once it's checked, it shows up in the Gallery for everyone."
                                      + (scores.Count > 0 ? "\n\nIt also says how often your macros worked for you (from Macro health), so people can see they're reliable."
                                                          : "\n\nTip: run your macros a few times first. The file then says how often they worked, so people can see they're reliable."), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(owner, "Couldn't save it: " + ex.Message, AppInfo.Name); }
        }

        // ---------------- in the background: updates and game suggestions ----------------

        int galleryCheckTick = Environment.TickCount - 6 * 3600000 + 120000;   // the first check 2 minutes after start
        int gamePeekTick;
        bool galleryChecking;
        readonly HashSet<string> galleryToldUpdate = new HashSet<string>();

        /// <summary>From the window's 1 s tick: the gallery list every 6 hours, a look at open games every 30 s.</summary>
        void GalleryTick(bool running)
        {
            if (running || recording) return;
            if (!galleryChecking && Environment.TickCount - galleryCheckTick > 6 * 3600000 && (Gallery.Links().Count > 0 || !Gallery.NoSuggest.Contains("*")))
            {
                galleryCheckTick = Environment.TickCount;
                galleryChecking = true;
                new Thread(() =>
                {
                    List<Gallery.Entry> list = null;
                    try { list = Gallery.Load(true); } catch (Exception ex) { Log.Info("Gallery check: " + ex.Message); }
                    try { BeginInvoke(new Action(() => { galleryChecking = false; if (list != null) GalleryUpdates(list); })); } catch { }
                }) { IsBackground = true, Name = "Gallery check" }.Start();
            }
            if (Environment.TickCount - gamePeekTick > 30000)
            {
                gamePeekTick = Environment.TickCount;
                try { SuggestForGame(); } catch (Exception ex) { Log.Error(ex, "gallery suggestion"); }
            }
        }

        /// <summary>Imported gallery macros with a new version: update them by themselves, or say so once.</summary>
        void GalleryUpdates(List<Gallery.Entry> list)
        {
            foreach (var link in Gallery.Links().ToList())
            {
                var e = list.FirstOrDefault(x => x.Id == link.Id);
                if (e == null || e.Version <= link.Version || !File.Exists(Settings.SessionPath(link.Session))) continue;
                bool mine = link.Hash.Length > 0 && Gallery.MacroHash(Settings.SessionPath(link.Session)) != link.Hash;
                if (Gallery.AutoUpdate && !mine && link.Session != currentSession && !ClickEngine.IsRunning)
                {
                    var ee = e;
                    new Thread(() =>
                    {
                        string file = null;
                        try { file = Gallery.Download(ee); } catch (Exception ex) { Log.Info("Gallery update download: " + ex.Message); }
                        if (file == null) return;
                        // an update that presses new keys or types new text waits for your OK in the Gallery
                        bool risky = true;
                        string changes = "";
                        try { changes = Gallery.Changes(Settings.SessionPath(link.Session), file, out risky); }
                        catch (Exception ex) { Log.Info("Gallery update check: " + ex.Message); }
                        if (risky)
                        {
                            Log.Info("Gallery update held for your OK: " + ee.Id + " v" + ee.Version + "\n" + changes);
                            try
                            {
                                BeginInvoke(new Action(() =>
                                {
                                    if (galleryToldUpdate.Add(ee.Id + "@" + ee.Version))
                                        Flash("\"" + link.Session + "\" has an update that presses new keys. Check it in Sessions > Gallery before updating.", 6000);
                                }));
                            }
                            catch { }
                            return;
                        }
                        try
                        {
                            BeginInvoke(new Action(() =>
                            {
                                string msg = ImportFromGallery(ee, file, false);
                                if (msg != null) Flash(msg + " (from the Gallery)", 5000);
                            }));
                        }
                        catch { }
                    }) { IsBackground = true, Name = "Gallery update" }.Start();
                }
                else if (galleryToldUpdate.Add(e.Id + "@" + e.Version))
                    Flash("A new version of \"" + link.Session + "\" is in the Gallery (Sessions > Gallery)", 5000);
            }
        }

        /// <summary>
        /// A game the gallery has macros for is open, and you have no session for it: say so, once a day per game.
        /// </summary>
        void SuggestForGame()
        {
            var list = Gallery.Cached;
            if (list == null || Gallery.NoSuggest.Contains("*")) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            HashSet<string> mineGames = null;   // read only when a game is open
            foreach (var g in list.Where(x => x.Window.Length > 0).GroupBy(x => x.Window, StringComparer.OrdinalIgnoreCase))
            {
                string win = g.Key, game = g.First().Game.Length > 0 ? g.First().Game : g.Key;
                if (game.StartsWith("Any ", StringComparison.OrdinalIgnoreCase)) game = game.Substring(4);         // "Any Roblox game" -> "Roblox"
                if (game.EndsWith(" game", StringComparison.OrdinalIgnoreCase)) game = game.Substring(0, game.Length - 5);
                string last;
                if (Gallery.NoSuggest.Contains(win) || (Gallery.Suggested.TryGetValue(win, out last) && last == today)) continue;
                if (g.All(x => Gallery.Links().Any(k => k.Id == x.Id))) continue;
                if (WinFind.Find(win) == IntPtr.Zero) continue;
                if (mineGames == null) mineGames = new HashSet<string>(Settings.ListSessions().Select(s => s.Game).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
                if (mineGames.Contains(game) || mineGames.Contains(win)) continue;
                Gallery.Suggested[win] = today;
                Gallery.SaveLinks();
                int n = g.Count();
                string text = "Playing " + game + "? The Gallery has " + n + (n == 1 ? " macro" : " macros") + " for it: Sessions > Gallery";
                if (Visible && WindowState != FormWindowState.Minimized) Flash(text, 7000);
                else TrayNote("Macros for " + game, text.Replace(": Sessions > Gallery", ". Open Autoclicker > Sessions > Gallery."));
                Log.Info("Gallery suggestion for " + win);
                return;
            }
        }
    }
}
