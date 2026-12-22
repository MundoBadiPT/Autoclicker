using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // Places (see Places.cs): the map window, adding a screen, teaching by playing, and the menus of the place steps.
    partial class MainForm
    {
        PlacesForm placesForm;
        PillButton btnPlaces;
        string goOverride;             // set before StartClicking: play "Go to" this place, then stop
        bool placeLooking;             // a look at the screen is going on in the background
        int placeSeen = -1;            // the ClickEngine.PlaceVersion the map shows
        /// <summary>Full pictures of the places added since Autoclicker was opened, to tell new ones from them. Newest last.</summary>
        readonly List<KeyValuePair<string, Places.Shot>> placeShots = new List<KeyValuePair<string, Places.Shot>>();
        const int MaxShots = 12, MaxThumbs = 200, MaxMet = 6;
        const string TestTheMap = "\u0001test";   // goOverride: try every way
        /// <summary>Screens the runs met and didn't know, only in memory. Newest last.</summary>
        readonly List<MetScreen> met = new List<MetScreen>();
        string placesSaid = ""; int placesSaidAt;

        static string WaysFile { get { return Path.Combine(AppInfo.DataDir, "ways.txt"); } }
        string MacroKey(int slot) { return (currentSession ?? "") + "|" + slot; }
        List<MetScreen> MetHere() { lock (met) return met.Where(x => x.Macro == MacroKey(cfg.CurSlot)).ToList(); }

        // ---------------- the map window ----------------

        void ShowPlaces()
        {
            if (placesForm == null || placesForm.IsDisposed)
            {
                placesForm = new PlacesForm
                {
                    Owner = this,
                    Teach = () => { if (ClickEngine.IsRunning) ClickEngine.Stop(); else StartTeach(); },
                    AddScreen = AddPlaceScreen,
                    Lost = ShowLost,
                    Play = () => { if (ClickEngine.IsRunning) ClickEngine.Stop(); else PlayFromStep(0); },
                    Look = PlacesTick,
                    TestWays = TestWays,
                    More = ShowMapMenu
                };
                var c = placesForm.Canvas;
                c.PlaceClicked += (i, at) => ShowPlaceMenu(placesForm.Canvas.Map.Places[i].Row, c, at);
                c.WayClicked += (i, at) => ShowWayMenu(placesForm.Canvas.Map.Ways[i], c, at);
                c.PlaceMoved += (i, p) =>
                {
                    var s = cfg.Steps[c.Map.Places[i].Row];
                    s.Ms2 = 1 + (int)Math.Round(p.X * 1000); s.Target = 1 + (int)Math.Round(p.Y * 1000);
                    LogicChanged(-1, true);
                };
                c.ChipClicked += (i, at) =>
                {
                    if (i == c.HotChip) { ShowMet(); return; }
                    int p = i - (c.HotChip >= 0 ? 1 : 0);
                    if (p >= 0 && p < c.Map.Pops.Count) ShowPopMenu(c.Map.Pops[p].Row, c, at);
                };
                c.WayDrawn += (a, b) => MakeWay(c.Map.Places[a].Name, c.Map.Places[b].Name);
                var wa = Screen.FromControl(this).WorkingArea;
                int x = Right + Theme.S(8);
                if (x + placesForm.Width > wa.Right) x = Left - placesForm.Width - Theme.S(8);
                if (x < wa.Left) x = Math.Max(wa.Left, wa.Right - placesForm.Width);
                placesForm.Location = new Point(x, Math.Max(wa.Top, Math.Min(Top, wa.Bottom - placesForm.Height)));
            }
            RefreshPlaces();
            placesForm.TopMost = TopMost;
            placesForm.Show();
            placesForm.Activate();
        }

        /// <summary>The map again, after the macro changed.</summary>
        void RefreshPlaces()
        {
            if (placesForm == null || placesForm.IsDisposed) return;
            var c = placesForm.Canvas;
            var sh = Logic.Build(cfg.Steps);
            c.Map = Places.Read(cfg.Steps, sh);
            c.At = Places.Layout(cfg.Steps, c.Map);
            placeJobs = c.Map.Places.Select(p => Logic.Inside(cfg.Steps, sh, p.Row)).ToArray();
            PlaceNotes(c);
            var old = c.Pictures;
            c.Pictures = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in c.Map.Places) c.Pictures[p.Name] = LoadThumb(p.Check);
            foreach (var b in old.Values) if (b != null) b.Dispose();
            placeSeen = -1;
            c.Invalidate();
            PlacesTick();
        }

        int[] placeJobs = new int[0];

        /// <summary>The words on the places and the row under the map.</summary>
        void PlaceNotes(PlacesCanvas c)
        {
            bool mine = ClickEngine.IsRunning && runMacro && runSlot == cfg.CurSlot;
            var notes = c.Map.Places.Select((p, i) =>
            {
                int n = i < placeJobs.Length ? placeJobs[i] : 0;
                var v = mine ? ClickEngine.VisitsOf(p.Name) : null;
                if (v != null)
                {
                    int left = p.Every - (Environment.TickCount - v.LastTick);
                    return v.Count + "\u00D7" + (p.Every > 0 && p.Auto ? left > 0 ? ", next in " + Logic.TimeText((left + 999) / 1000 * 1000) : ", its turn" : "");
                }
                if (n == 0) return "";
                return n + (n == 1 ? " step" : " steps") + (p.Every > 0 && p.Auto ? ", every " + Logic.TimeText(p.Every) : !p.Auto ? ", by hand" : "");
            }).ToArray();
            var chips = new List<string>();
            int unknown = MetHere().Count;
            if (unknown > 0) chips.Add(unknown == 1 ? "1 screen it didn't know" : unknown + " screens it didn't know");
            chips.AddRange(c.Map.Pops.Select(p => "Pop-up: " + (p.Name.Length > 0 ? p.Name : "no name")));
            if (notes.SequenceEqual(c.Notes) && chips.SequenceEqual(c.Chips)) return;
            c.Notes = notes; c.Chips = chips; c.HotChip = unknown > 0 ? 0 : -1;
            c.Invalidate();
        }

        /// <summary>Twice a second while the map is open: where are we? While nothing runs, a background thread looks at the screen.</summary>
        void PlacesTick()
        {
            if (placesForm == null || placesForm.IsDisposed || !placesForm.Visible || teach != null) return;
            var c = placesForm.Canvas;
            bool run = ClickEngine.IsRunning, mine = run && runMacro && runSlot == cfg.CurSlot;
            string macro = cfg.SlotNames[cfg.CurSlot];
            placesForm.BtnTeach.Text = run ? "Stop" : "Teach by playing";
            placesForm.BtnTeach.Icon = run ? "stop" : "record";
            placesForm.BtnTeach.Danger = run;
            placesForm.BtnPlay.Locked = run || cfg.Steps.Count == 0;
            placesForm.BtnAdd.Locked = placesForm.BtnLost.Locked = placesForm.BtnMore.Locked = run || recording;
            placesForm.BtnTest.Locked = run || recording || !c.Map.Ways.Any(w => !w.ByItself);
            c.Running = run;
            PlaceNotes(c);
            if (mine)
            {
                int v = ClickEngine.PlaceVersion;
                if (v == placeSeen) return;
                placeSeen = v;
                c.Now = ClickEngine.PlaceNow;
                c.Invalidate();
                placesForm.Say("Places: " + macro, c.Now.Goal.Length > 0 ? (c.Now.Here.Length > 0 ? "At " + c.Now.Here + ", on the way to " : "Looking where it is, on the way to ") + c.Now.Goal
                                                 : c.Now.Here.Length > 0 ? "At " + c.Now.Here : "Playing", Theme.Accent2);
                return;
            }
            placeSeen = -1;
            if (placesSaid.Length > 0 && Environment.TickCount - placesSaidAt < 15000)
            {
                if (c.Now.Goal.Length > 0 || c.Now.Way.Length > 0) { c.Now = new ClickEngine.PlaceState { Here = c.Now.Here }; c.Invalidate(); }
                placesForm.Say("Places: " + macro, placesSaid, placesSaid.StartsWith("All", StringComparison.Ordinal) ? Theme.Good : Theme.Text);
                return;
            }
            if (c.Map.Places.Count == 0) { c.Now = new ClickEngine.PlaceState(); placesForm.Say("Places: " + macro, "A map of your game, so a macro always knows where it is", Theme.Muted); return; }
            if (placeLooking || run) return;
            LookWhere(ResolvedCopy(cfg.Steps), name =>
            {
                if (placesForm == null || placesForm.IsDisposed || ClickEngine.IsRunning) return;
                if (name != c.Now.Here || c.Now.Goal.Length > 0) { c.Now = new ClickEngine.PlaceState { Here = name }; c.Invalidate(); }
                placesForm.Say("Places: " + cfg.SlotNames[cfg.CurSlot], name.Length > 0 ? "You're at " + name + " right now" : "None of these places is on the screen right now", name.Length > 0 ? Theme.Good : Theme.Muted);
            });
        }

        /// <summary>Finds out in the background which place is on the screen, and says it on this thread ("" when none).</summary>
        void LookWhere(MacroStep[] steps, Action<string> then)
        {
            if (placeLooking) return;
            placeLooking = true;
            var imgs = new Dictionary<string, Template>();
            if (steps.Any(Places.IsPlace) && steps.Any(s => Places.IsPlace(s) && s.UsesPictures))
            {
                RefreshTargets();
                foreach (var t in targets) if (!imgs.ContainsKey(t.Name)) imgs[t.Name] = t;
            }
            int level = cfg.ImgLevel;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string name = "";
                try { name = ClickEngine.WhereNow(steps, imgs, level); } catch (Exception ex) { Log.Error(ex, "looking for a place"); }
                try { BeginInvoke(new Action(() => { placeLooking = false; then(name); })); } catch { placeLooking = false; }
            });
        }

        // ---------------- testing the ways, and screens it didn't know ----------------

        /// <summary>Takes every way once in the game, then says which ones work.</summary>
        void TestWays()
        {
            if (ClickEngine.IsRunning || recording) return;
            placesSaid = "";
            ClickEngine.TestSaid = "";
            GoToPlace(TestTheMap);
        }

        /// <summary>A run ended: what it learned is kept, and what it found is said.</summary>
        void PlacesRunEnded()
        {
            ClickEngine.SaveWays(WaysFile);
            string said = ClickEngine.TestSaid;
            if (said.Length > 0)
            {
                ClickEngine.TestSaid = "";
                placesSaid = said; placesSaidAt = Environment.TickCount;
                Log.Info("Tested the ways: " + said);
                Flash(said, 9000);
            }
            else if (metNew && runMacro && runSlot == cfg.CurSlot)
            {
                int n = MetHere().Count;
                Flash(n == 1 ? "It met a screen it doesn't know. Open the map to add it." : "It met " + n + " screens it doesn't know. Open the map to add them.", 7000);
            }
            metNew = false;
        }

        volatile bool metNew;

        /// <summary>The run is on a screen it doesn't know (on the run's thread): keeps its picture.</summary>
        void KeepMet()
        {
            if (!runMacro || runSlot < 0) return;
            string key = MacroKey(runSlot);
            var shots = TakeShots(GameArea());
            if (shots.Count == 0) return;
            var sample = MetScreen.SampleOf(shots[0]);
            if (MetScreen.Blank(sample)) return;
            lock (met)
            {
                var was = met.FirstOrDefault(x => x.Macro == key && MetScreen.Alike(x.Sample, sample));
                if (was != null) { was.Times++; return; }
            }
            var add = MetScreen.Of(shots, Cursor.Position);
            add.Macro = key;
            lock (met) { met.Add(add); if (met.Count > MaxMet) met.RemoveAt(0); }
            metNew = true;
        }

        void ShowMet()
        {
            if (ClickEngine.IsRunning || recording) return;
            var here = MetHere();
            if (here.Count == 0) return;
            AskMet(here, false);
            var left = new HashSet<MetScreen>(here);   // what's still in the list wasn't handled
            lock (met) met.RemoveAll(x => x.Macro == MacroKey(cfg.CurSlot) && !left.Contains(x));
            RefreshPlaces();
        }

        /// <summary>Asks what these screens are. The ones that were handled are taken out of the list.</summary>
        void AskMet(List<MetScreen> screens, bool popOnly)
        {
            using (var f = new MetForm(screens, popOnly))
            {
                f.Place = x =>
                {
                    string name = AskPlaceName("A new place", "", "What's this screen? Like Menu, Shop or Fight");
                    if (name == null) return false;
                    string said, got = name;
                    bool ok = PutPlace(cfg.Steps, ref got, x.Shots(), x.Mouse, Rectangle.Empty, out said);
                    if (!ok) { MessageBox.Show(f, said, "Places", MessageBoxButtons.OK, MessageBoxIcon.Information); return false; }
                    if (got == name) LogicChanged();
                    Flash(got == name ? said + ". Teach again to show it the ways there." : said + ", so nothing was added", 6000);
                    return true;
                };
                f.Pop = (x, box, click) => AddPop(x.Shots(), x.Mouse, box, click);
                f.TopMost = TopMost;
                f.ShowDialog(placesForm != null && !placesForm.IsDisposed && placesForm.Visible ? (IWin32Window)placesForm : this);
            }
        }

        /// <summary>Adds a pop-up that's recognized by what's in the box. Gives what's wrong, or null.</summary>
        string AddPop(List<Places.Shot> shots, Point mouse, Rectangle box, Point? click)
        {
            if (cfg.Steps.Count + 4 > 500) return "That's the limit (500 steps)";
            var parts = shots.Select(s => s.Crop(box)).Where(s => s != null).ToList();
            if (parts.Count == 0) return "That part of the picture can't be used";
            // the same part of the places it may show up over
            var names = new List<string>(); var others = new List<Places.Shot>();
            foreach (var p in Places.Read(cfg.Steps).Places)
            {
                bool full;
                var s = ShotOf(p.Check, out full);
                var c = s == null || !full ? null : s.Crop(box);
                if (c != null) { names.Add(p.Name); others.Add(c); }
            }
            int same; string why;
            string look = Places.FindLook(parts, new[] { mouse }, others, out same, out why);
            if (look == null) return why + ". Try a box around another part of it.";
            if (same >= 0) return "That part looks the same on \"" + names[same] + "\". Drag the box around the pop-up itself.";
            var close = click == null ? new MacroStep { Kind = StepKind.Press, Vk = 0x1B } : new MacroStep { Kind = StepKind.Click, At = true, X = click.Value.X, Y = click.Value.Y };
            int n = 1;
            while (cfg.Steps.Any(s => Places.IsPop(s) && Places.Same(s.Text, "Pop-up " + n))) n++;
            cfg.Steps.AddRange(Places.NewPop("Pop-up " + n, look, new[] { close, new MacroStep { Kind = StepKind.Wait, Ms = 400 } }));
            LogicChanged();
            Flash("From now on it closes this pop-up whenever it shows up, " + (click == null ? "with Esc" : "with a click"), 6000);
            return null;
        }

        /// <summary>A pop-up that's on the screen right now.</summary>
        void AddPopNow()
        {
            if (ClickEngine.IsRunning || recording) return;
            Point mouse = Point.Empty;
            var shots = WithMapHidden(() => { Thread.Sleep(150); mouse = Cursor.Position; return TakeShots(GameArea()); });
            if (shots.Count == 0) { Flash("That screen can't be read"); return; }
            AskMet(new List<MetScreen> { MetScreen.Of(shots, mouse) }, true);
            RefreshPlaces();
        }

        void ShowPopMenu(int row, Control over, Point at)
        {
            if (ClickEngine.IsRunning || recording || row < 0 || row >= cfg.Steps.Count) return;
            var s = cfg.Steps[row];
            var m = LMenu();
            m.Items.Add(LItem("Show its steps in the macro", () => ShowStepRow(cfg.Steps.IndexOf(s)), true, true));
            m.Items.Add(LItem("Rename...", () =>
            {
                string t = PromptForm.Ask(this, "Name of the pop-up", "Like Daily gift or Level up", s.Text ?? "");
                if (t == null || Places.Clean(t).Length == 0) return;
                s.Text = Places.Clean(t);
                LogicChanged();
            }));
            m.Items.Add(LItem("How it's recognized...", () =>
            {
                string c = AskCondition("How to recognize this pop-up", "It's there when", s.Goto);
                if (c != null) { s.Goto = c; LogicChanged(); }
            }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Delete this pop-up", () =>
            {
                int i = cfg.Steps.IndexOf(s);
                if (i < 0) return;
                var gone = new HashSet<int>(BlockRows(i));
                ApplyStepOrder(cfg.Steps.Where((x, k) => !gone.Contains(k)).ToList());
            }));
            m.Show(over, at);
        }

        /// <summary>The ... button of the map.</summary>
        void ShowMapMenu(Control over)
        {
            if (ClickEngine.IsRunning || recording) return;
            var map = Places.Read(cfg.Steps);
            var m = LMenu();
            m.Items.Add(LItem("Add a pop-up that's on the screen now...", AddPopNow, true, true));
            int n = MetHere().Count;
            m.Items.Add(LItem(n == 0 ? "No unknown screens met yet" : "Screens it didn't know (" + n + ")...", ShowMet, n > 0));
            if (map.Pops.Count > 0)
            {
                var pops = LItem("Pop-ups", null);
                foreach (var p in map.Pops.Take(30)) { int row = p.Row; pops.DropDownItems.Add(LItem(p.Name.Length > 0 ? p.Name : "no name", () => ShowPopMenu(row, over, new Point(0, over.Height)))); }
                m.Items.Add(pops);
            }
            m.Items.Add(new ToolStripSeparator());
            var copy = LItem("Copy this map to", null);
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                if (k == cfg.CurSlot || (cfg.Slots[k].Count == 0 && copy.DropDownItems.Count >= 12)) continue;
                int kk = k;
                copy.DropDownItems.Add(LItem(cfg.SlotNames[k] + (cfg.Slots[k].Count == 0 ? "  (empty)" : ""), () => CopyMapTo(kk)));
            }
            copy.Enabled = map.Places.Count > 0;
            m.Items.Add(copy);
            m.Items.Add(LItem("Forget how the ways did", () => { ClickEngine.ForgetWays(Places.Read(cfg.Steps)); ClickEngine.SaveWays(WaysFile); RefreshPlaces(); Flash("It learns again which ways are quick and which ones work"); }, map.Ways.Any(w => ClickEngine.WayStat(map, w) != null)));
            m.Show(over, new Point(0, over.Height));
        }

        void CopyMapTo(int k)
        {
            KeepVersions(k);   // so it can go back
            int n = Places.CopyMap(cfg.Steps, cfg.Slots[k], 500);
            if (n < 0) { Flash("It doesn't fit: \"" + cfg.SlotNames[k] + "\" would have more than 500 steps"); return; }
            if (n > 0) cfg.Save();
            Flash(n == 0 ? "\"" + cfg.SlotNames[k] + "\" already has all of this map" : "Copied the map to \"" + cfg.SlotNames[k] + "\". What you do on each place stayed here.", 6000);
        }

        // ---------------- how often ----------------

        /// <summary>How often Play the map goes to a place: 0 = in turn, below 0 = only when a step sends it.</summary>
        void SetOften(MacroStep s, int ms)
        {
            s.Ms = Math.Max(0, ms);
            s.Count = ms < 0 ? 1 : 0;
            string what = ms < 0 ? "only goes to \"" + s.Text + "\" when a step sends it" : ms == 0 ? "goes to \"" + s.Text + "\" every time it's its turn" : "goes to \"" + s.Text + "\" every " + Logic.TimeText(ms);
            string more = "";
            if (!cfg.Steps.Any(Places.IsMap))
            {
                int here = cfg.Steps.FindIndex(x => !(x.Kind == StepKind.Block || x.Kind == StepKind.End) || !Places.IsAny(x));
                if (here >= 0 && here < cfg.Steps.Count && Places.IsHere(cfg.Steps[here])) { cfg.Steps[here].X = Places.MapCall; cfg.Steps[here].Ms = Places.GoLimit; }
                else if (Logic.Build(cfg.Steps).OnlyActions && cfg.Steps.Count < 500) cfg.Steps.Insert(0, new MacroStep { Kind = StepKind.Call, X = Places.MapCall, Ms = Places.GoLimit });
                else more = ". Add the step \"Play the map\" for that";
            }
            LogicChanged();
            Flash("Play the map " + what + more, 6000);
        }

        void AskOften(MacroStep s)
        {
            var cc = System.Globalization.CultureInfo.CurrentCulture;
            string v = PromptForm.Ask(this, "How often", "Play the map goes to \"" + s.Text + "\" every so many minutes. Empty = every time it's its turn.", s.Ms > 0 ? (s.Ms / 60000.0).ToString("0.##", cc) : "", true);
            if (v == null) return;
            double min = 0;
            if (v.Trim().Length > 0 && (!double.TryParse(v, System.Globalization.NumberStyles.Float, cc, out min) || min < 0.05 || min > 1440)) { Flash("Type minutes, like 5"); return; }
            SetOften(s, (int)Math.Round(min * 60000));
        }

        // ---------------- pictures of the places ----------------

        static string ThumbDir { get { return Path.Combine(AppInfo.DataDir, "Screens"); } }

        /// <summary>The picture's file: named after the check, so another macro with the same place has it too. A look keeps its name when its spots move with the window.</summary>
        static string ThumbFile(string check)
        {
            Cond c; string err;
            string key = check ?? "";
            if (Logic.TryParseCond(key, out c, out err) && c.What == Cond.K.Look && c.Pts != null) key = "look " + string.Join(" ", Enumerable.Range(0, c.Pts.Length / 3).Select(k => c.Pts[k * 3 + 2]));
            ulong h = 14695981039346656037;
            foreach (byte b in Encoding.UTF8.GetBytes(key)) { h ^= b; h *= 1099511628211; }
            return Path.Combine(ThumbDir, h.ToString("x16") + ".png");
        }

        static Bitmap LoadThumb(string check)
        {
            try { string f = ThumbFile(check); if (File.Exists(f)) using (var b = new Bitmap(f)) return new Bitmap(b); } catch { }
            return null;
        }

        static void SaveThumb(string check, Places.Shot shot)
        {
            try
            {
                Directory.CreateDirectory(ThumbDir);
                float k = Math.Min(1f, 480f / Math.Max(shot.Area.Width, shot.Area.Height));
                using (var full = shot.ToBitmap())
                using (var b = new Bitmap(Math.Max(1, (int)(full.Width * k)), Math.Max(1, (int)(full.Height * k))))
                {
                    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(full, 0, 0, b.Width, b.Height); }
                    b.Save(ThumbFile(check), System.Drawing.Imaging.ImageFormat.Png);
                }
                foreach (var f in new DirectoryInfo(ThumbDir).GetFiles("*.png").OrderByDescending(f => f.LastWriteTimeUtc).Skip(MaxThumbs)) f.Delete();
            }
            catch (Exception ex) { Log.Error(ex, "place picture"); }
        }

        /// <summary>What a place looked like: the full picture if it was added just now, else the small one that was kept.</summary>
        Places.Shot ShotOf(string check, out bool full)
        {
            string key = ThumbFile(check);
            int i = placeShots.FindLastIndex(kv => kv.Key == key);
            full = i >= 0;
            if (full) return placeShots[i].Value;
            using (var b = LoadThumb(check)) return b == null ? null : Places.Shot.Of(b, new Rectangle(0, 0, b.Width, b.Height));
        }

        void KeepShot(string check, Places.Shot s)
        {
            placeShots.RemoveAll(kv => kv.Key == ThumbFile(check));
            placeShots.Add(new KeyValuePair<string, Places.Shot>(ThumbFile(check), s));
            if (placeShots.Count > MaxShots) placeShots.RemoveAt(0);
            SaveThumb(check, s);
        }

        // ---------------- adding a screen ----------------

        /// <summary>The inside of the game's window: the linked one, or the one in front. The whole screen when there's none.</summary>
        Rectangle GameArea()
        {
            var a = Rectangle.Empty;
            if (!string.IsNullOrEmpty(cfg.WinApp)) a = ClientArea(FindGameWindow());
            if (a.Width < 60 || a.Height < 60)
            {
                IntPtr w = GetForegroundWindow();
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid == ownPid || w == IntPtr.Zero) w = lastOtherFg;
                IntPtr root = GetAncestor(w, 2);
                a = ClientArea(root == IntPtr.Zero ? w : root);
            }
            a.Intersect(SystemInformation.VirtualScreen);
            return a.Width < 60 || a.Height < 60 ? Screen.PrimaryScreen.Bounds : a;
        }

        /// <summary>A few pictures of the screen in a row, so what moves can be told from what stays. Stops early if another screen comes.</summary>
        static List<Places.Shot> TakeShots(Rectangle area)
        {
            var l = new List<Places.Shot>();
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) Thread.Sleep(180);
                var s = Places.Shot.Take(area);
                if (s == null) break;
                if (i > 0)
                {
                    int far = 0;
                    for (int k = 0; k < 400; k++) { double fx = (k % 20 + 0.5) / 20, fy = (k / 20 + 0.5) / 20; if (!Logic.ColorNear(s.Part(fx, fy), l[0].Part(fx, fy), 24)) far++; }
                    if (far > 200) break;
                }
                l.Add(s);
            }
            return l;
        }

        /// <summary>
        /// Puts the screen in these pictures in the steps as a place. When it's one that's already there, nothing changes and
        /// <paramref name="name"/> becomes that one's. Gives what to say, and false when it can't be done.
        /// </summary>
        bool PutPlace(List<MacroStep> st, ref string name, List<Places.Shot> shots, Point mouse, Rectangle skip, out string said)
        {
            if (shots.Count == 0) { said = "That screen can't be read"; return false; }
            if (st.Count + 2 > 500) { said = "That's the limit (500 steps)"; return false; }
            var m = Places.Read(st);
            var known = new List<Places.Place>(); var looks = new List<Places.Shot>(); var full = new List<bool>();
            foreach (var p in m.Places) { bool f; var s = ShotOf(p.Check, out f); if (s != null) { known.Add(p); looks.Add(s); full.Add(f); } }
            int same; string why;
            string look = Places.FindLook(shots, new[] { mouse }, looks, out same, out why, skip);
            if (look == null) { said = why + ", so it can't be recognized by its look. Use a picture of something on it instead."; return false; }
            if (same >= 0) { name = known[same].Name; said = "This looks the same as \"" + name + "\""; return true; }
            // places that were added before and fit this screen too: look at them again, now that there's something to tell them from
            int at = -1;
            foreach (var p in m.Places)
            {
                if (Places.Matches(p.Check, shots[0]) != true) continue;
                int k = known.IndexOf(p), s2; string e2, better = null;
                if (k >= 0 && full[k]) better = Places.FindLook(new[] { looks[k] }, null, looks.Where((x, i) => i != k).Concat(new[] { shots[0] }).ToList(), out s2, out e2);
                if (better != null && Places.Matches(better, shots[0]) == false) { st[p.Row].Goto = better; KeepShot(better, looks[k]); }
                else if (at < 0) at = p.Row;   // the new one goes before it, so it's tried first
            }
            KeepShot(look, shots[0]);
            var add = Places.NewPlace(name, look);
            if (at < 0)
            {
                var sh = Logic.Build(st);
                at = m.Places.Count == 0 ? st.Count : m.Places.Max(p => Math.Min(st.Count, sh.End[p.Row] + 1));
            }
            st.InsertRange(at, add);
            said = "Added \"" + name + "\"";
            return true;
        }

        static string FreeName(IList<MacroStep> st)
        {
            for (int k = 1; ; k++) if (!st.Any(s => Places.IsPlace(s) && Places.Same(s.Text, "Screen " + k))) return "Screen " + k;
        }

        /// <summary>Hides Autoclicker's windows, gives the game a moment to show, and does something.</summary>
        T WithMapHidden<T>(Func<T> f)
        {
            bool map = placesForm != null && !placesForm.IsDisposed && placesForm.Visible;
            if (map) placesForm.Hide();
            try { return WithWindowHidden(f); }
            finally { if (map) placesForm.Show(); }
        }

        void AddPlaceScreen()
        {
            if (ClickEngine.IsRunning || recording) return;
            string name = AskPlaceName("Add this screen", "", "What's the screen your game shows now? Like Menu, Shop or Fight");
            if (name == null) return;
            Point mouse = Point.Empty;
            var shots = WithMapHidden(() => { Thread.Sleep(150); mouse = Cursor.Position; return TakeShots(GameArea()); });
            string said, got = name;
            bool ok = PutPlace(cfg.Steps, ref got, shots, mouse, Rectangle.Empty, out said);
            ShowPlaces();
            if (!ok) { MessageBox.Show(placesForm, said, "Places", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (got == name) LogicChanged();
            Flash(got == name ? said + ". It's recognized by " + Places.LookSpots + " spots on the screen." : said + ", so nothing was added", 5000);
        }

        string AskPlaceName(string title, string now, string hint)
        {
            IWin32Window over = placesForm != null && !placesForm.IsDisposed && placesForm.Visible ? (IWin32Window)placesForm : this;
            string t = PromptForm.Ask(over, title, hint, now);
            if (t == null) return null;
            t = Places.Clean(t);
            if (t.Length == 0) return null;
            if (!Places.Same(t, now) && cfg.Steps.Any(s => Places.IsPlace(s) && Places.Same(s.Text, t))) { Flash("There's already a place called \"" + t + "\""); return null; }
            return t;
        }

        // ---------------- teaching by playing ----------------

        class TeachRun
        {
            public List<MacroStep> Steps;                       // the macro, with the places added so far
            public List<Places.Seen> Seen = new List<Places.Seen>();
            public TeachBar Bar;
            public System.Windows.Forms.Timer Look;
            public bool Marking, Map;
            public string Here = "", Said = "";
            public int SaidAt, Added;
        }
        TeachRun teach;

        /// <summary>The key that marks a new screen while you teach.</summary>
        int TeachKey { get { return cfg.HkAdd != 0 && cfg.HkAdd != cfg.HkStart && cfg.HkAdd != cfg.HkRecord ? cfg.HkAdd : 0x77; } }

        void StartTeach()
        {
            if (ClickEngine.IsRunning || recording || teach != null) return;
            SelectTab(TabKeys);
            teach = new TeachRun { Steps = cfg.Steps.ToList(), Map = placesForm != null && !placesForm.IsDisposed && placesForm.Visible };
            ToggleRecord(false);
            if (!recording) { teach = null; return; }
            var t = teach;
            t.Bar = new TeachBar(Settings.KeyName(TeachKey)) { NewScreen = () => TeachMark(Environment.TickCount), Finish = StopRecording };
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            t.Bar.Location = new Point(wa.X + (wa.Width - t.Bar.Width) / 2, wa.Y + Theme.S(6));
            if (t.Map) placesForm.Hide();
            Hide();
            t.Bar.Show();
            // the game was in front before: give it the keys back
            if (lastOtherFg != IntPtr.Zero) Native.SetForegroundWindow(lastOtherFg);
            t.Look = new System.Windows.Forms.Timer { Interval = 150 };
            t.Look.Tick += (s, e) => TeachLook();
            t.Look.Start();
            TeachSay();
            Log.Info("Teaching places started");
        }

        void TeachLook()
        {
            var t = teach;
            if (t == null) return;
            if (!t.Marking && !placeLooking && t.Steps.Any(Places.IsPlace))
            {
                int at = Environment.TickCount;
                LookWhere(t.Steps.ToArray(), name =>
                {
                    if (teach != t || t.Marking) return;
                    t.Here = name;
                    t.Seen.Add(new Places.Seen { T = at, Name = name.Length == 0 ? null : name });
                });
            }
            TeachSay();
        }

        void TeachSay()
        {
            var t = teach;
            string key = Settings.KeyName(TeachKey);
            int places = t.Steps.Count(Places.IsPlace);
            string small = places + (places == 1 ? " screen, " : " screens, ") + (rec == null ? 0 : rec.Count(e => e.Down)) + " clicks and keys";
            if (t.Marking) t.Bar.Say("Looking at the screen...", small, Theme.Text);
            else if (t.Said.Length > 0 && Environment.TickCount - t.SaidAt < 2500) t.Bar.Say(t.Said, small, Theme.Accent2);
            else if (t.Here.Length > 0) t.Bar.Say("You're at " + t.Here, "Play on. " + small, Theme.Good);
            else t.Bar.Say(places == 0 ? "On your first screen? Press " + key : "A new screen? Press " + key, small, Theme.Text);
        }

        /// <summary>The key was pressed on a new screen: takes its picture and adds it.</summary>
        void TeachMark(int at)
        {
            var t = teach;
            if (t == null || t.Marking) return;
            t.Marking = true;
            TeachSay();
            var area = GameArea();
            var mouse = Cursor.Position;
            var skip = t.Bar.Bounds;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var shots = new List<Places.Shot>();
                try { shots = TakeShots(area); } catch (Exception ex) { Log.Error(ex, "taking a place's picture"); }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (teach != t) return;
                        t.Marking = false;
                        string name = FreeName(t.Steps), fresh = name, said;
                        if (PutPlace(t.Steps, ref name, shots, mouse, skip, out said))
                        {
                            if (name == fresh) t.Added++;
                            t.Seen.Add(new Places.Seen { T = at, Name = name });
                            t.Here = name;
                            if (cfg.SoundFound) PlaySound(sndFound);
                        }
                        t.Said = said; t.SaidAt = Environment.TickCount;
                        TeachSay();
                    }));
                }
                catch { }
            });
        }

        /// <summary>A key while teaching. True when it's the one for a new screen (it isn't part of what you do in the game).</summary>
        bool TeachKeyDown(int vk, bool down, int t)
        {
            if (teach == null || vk != TeachKey) return false;
            if (down) TeachMark(t);
            return true;
        }

        void FinishTeach()
        {
            var t = teach;
            teach = null;
            t.Look.Dispose();
            t.Bar.Close();
            btnRecord.Text = "Record";
            btnRecord.Icon = "record";
            btnRecord.Danger = false;
            var evs = rec ?? new List<MacroRecorder.Ev>();
            rec = null;
            var l = Places.Learn(evs, t.Seen.OrderBy(s => s.T).ToList());
            int buttons = SaveRecordedButtons(l.Ways.SelectMany(w => w.Steps).Concat(l.Jobs.Values.SelectMany(x => x)).ToList());
            string said = Places.Merge(t.Steps, l, 500);
            bool any = t.Added > 0 || said.Length > 0;
            if (any)
            {
                cfg.Steps.Clear();
                cfg.Steps.AddRange(t.Steps);
            }
            RebuildSteps();
            cfg.Save();
            if (any) StepsCommitted();
            ShowFromTray();
            UpdateMacroOverlays();   // after the window is back: panels in a hidden window don't know that they show
            ShowPlaces();
            string text = t.Added > 0 ? t.Added + (t.Added == 1 ? " new place" : " new places") + (said.Length > 0 ? ", " : "") : "";
            Log.Info("Teaching places ended: " + text + said + " (" + buttons + " buttons)");
            Flash(any ? "Learned " + text + said + ". Click a place to name it or go there." : "No screens were marked. Press " + Settings.KeyName(TeachKey) + " on each new screen while you play.", 9000);
        }

        // ---------------- menus ----------------

        /// <summary>Plays Go to from wherever the game is now, then stops.</summary>
        void GoToPlace(string name)
        {
            if (ClickEngine.IsRunning || recording) return;
            goOverride = name;
            slotOverride = cfg.CurSlot;
            startedFromButton = true;
            StartClicking(600);
            goOverride = null;
        }

        void ShowPlaceMenu(int row, Control over, Point at)
        {
            if (ClickEngine.IsRunning || recording || row < 0 || row >= cfg.Steps.Count) return;
            var s = cfg.Steps[row];
            string name = (s.Text ?? "").Trim();
            var others = cfg.Steps.Where(p => Places.IsPlace(p) && p != s && !string.IsNullOrWhiteSpace(p.Text)).Select(p => p.Text.Trim()).Take(30).ToList();
            var m = LMenu();
            m.Items.Add(LItem("Take me there", () => GoToPlace(name), name.Length > 0, true));
            m.Items.Add(LItem("Rename...", () => RenamePlace(s)));
            var often = LItem("Play the map comes here: " + Places.Often(s), null);
            often.DropDownItems.Add(LItem("In turn, every time", () => SetOften(s, 0), true, s.Count != 1 && s.Ms == 0));
            foreach (int min in new[] { 1, 2, 5, 10, 15, 30, 60 }) { int ms = min * 60000; often.DropDownItems.Add(LItem(min == 60 ? "Every hour" : min == 1 ? "Every minute" : "Every " + min + " minutes", () => SetOften(s, ms), true, s.Count != 1 && s.Ms == ms)); }
            often.DropDownItems.Add(LItem("Every ... minutes", () => AskOften(s)));
            often.DropDownItems.Add(LItem("Only when a step sends it", () => SetOften(s, -1), true, s.Count == 1));
            m.Items.Add(often);
            var how = LItem("How it's recognized", null);
            how.DropDownItems.Add(LItem("Now: " + (string.IsNullOrWhiteSpace(s.Goto) ? "nothing yet" : ShortText(Logic.DescribeText(s.Goto))), null, false));
            how.DropDownItems.Add(LItem("Take its look again (show that screen first)", () => RetakePlace(s)));
            how.DropDownItems.Add(LItem("By a picture on it...", () => ShowPictureMenu(over, at, "", n => SetPlaceCheck(s, "image " + "\"" + n.Replace("\"", "") + "\""))));
            how.DropDownItems.Add(LItem("Something else...", () =>
            {
                string c = AskCondition("How to recognize \"" + name + "\"", "It's there when", s.Goto);
                if (c != null) SetPlaceCheck(s, c);
            }));
            m.Items.Add(how);
            m.Items.Add(new ToolStripSeparator());
            var then = LItem("After its steps, go to", null);
            foreach (var o in others)
            {
                string oo = o;
                then.DropDownItems.Add(LItem(o, () => ThenGo(s, oo)));
            }
            then.Enabled = others.Count > 0;
            m.Items.Add(then);
            var way = LItem("Make a way to", null);
            foreach (var o in others)
            {
                string oo = o;
                way.DropDownItems.Add(LItem(o, () => MakeWay(name, oo)));
            }
            way.Enabled = others.Count > 0;
            m.Items.Add(way);
            m.Items.Add(LItem("Show its steps in the macro", () => ShowStepRow(cfg.Steps.IndexOf(s))));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Delete this place and its ways", () =>
            {
                var rows = Places.RowsOf(cfg.Steps, name);
                if (rows.Count == 0) return;
                var gone = new HashSet<int>(rows);
                ApplyStepOrder(cfg.Steps.Where((x, i) => !gone.Contains(i)).ToList());
                Flash("Deleted \"" + name + "\" and its ways. Ctrl+Z on the Macro tab brings them back.");
            }));
            m.Show(over, at);
        }

        static string ShortText(string t) { return t.Length > 60 ? t.Substring(0, 57) + "..." : t; }

        void ShowStepRow(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            if (!Visible) ShowFromTray();
            SelectTab(TabKeys);
            stepList.ScrollTo(i);
            stepList.SetSelection(new List<int> { i });
            Activate();
        }

        void RenamePlace(MacroStep s)
        {
            string old = (s.Text ?? "").Trim();
            string t = AskPlaceName("Name of the place", old, "Like Menu, Shop or Fight");
            if (t == null || t == old) return;
            if (old.Length == 0) s.Text = t;
            else Places.Rename(cfg.Steps, old, t);
            LogicChanged();
            Flash("It's \"" + t + "\" now, in its ways and Go to steps too");
        }

        void SetPlaceCheck(MacroStep s, string check)
        {
            // it keeps its picture on the map
            try { string a = ThumbFile(s.Goto), b = ThumbFile(check); if (File.Exists(a) && !File.Exists(b)) File.Copy(a, b); } catch { }
            s.Goto = check;
            LogicChanged();
            Flash("\"" + s.Text + "\" is recognized when " + Logic.DescribeText(check), 5000);
        }

        void RetakePlace(MacroStep s)
        {
            Point mouse = Point.Empty;
            var shots = WithMapHidden(() => { Thread.Sleep(150); mouse = Cursor.Position; return TakeShots(GameArea()); });
            if (shots.Count == 0) { Flash("That screen can't be read"); return; }
            var names = new List<string>(); var looks = new List<Places.Shot>();
            foreach (var p in Places.Read(cfg.Steps).Places.Where(p => cfg.Steps[p.Row] != s)) { bool f; var x = ShotOf(p.Check, out f); if (x != null) { names.Add(p.Name); looks.Add(x); } }
            int same; string why;
            string look = Places.FindLook(shots, new[] { mouse }, looks, out same, out why, Rectangle.Empty);
            if (look == null) { Flash(why + ". Use a picture of something on it instead.", 5000); return; }
            if (same >= 0) { Flash("That screen is \"" + names[same] + "\". Open the right one in your game first.", 5000); return; }
            KeepShot(look, shots[0]);
            SetPlaceCheck(s, look);
        }

        void ThenGo(MacroStep place, string to)
        {
            int at = cfg.Steps.IndexOf(place);
            if (at < 0 || cfg.Steps.Count >= 500) return;
            var sh = Logic.Build(cfg.Steps);
            int e = Math.Min(cfg.Steps.Count, sh.End[at]);
            // it goes to one place: another Go to at the end is replaced
            if (e - 1 > at && Places.IsGo(cfg.Steps[e - 1])) cfg.Steps[e - 1].Text = to;
            else cfg.Steps.Insert(e, new MacroStep { Kind = StepKind.Call, X = Places.GoCall, Text = to, Ms = Places.GoLimit });
            LogicChanged();
            Flash("On \"" + place.Text + "\" it does its steps, then goes to \"" + to + "\"");
        }

        void MakeWay(string from, string to)
        {
            string a, b;
            int have = cfg.Steps.FindIndex(s => Places.IsWay(s) && Places.Ends(s, out a, out b) && Places.Same(a, from) && Places.Same(b, to));
            if (have >= 0) { ShowStepRow(have); Flash("There's already a way from \"" + from + "\" to \"" + to + "\". Its steps are here."); return; }
            if (cfg.Steps.Count + 2 > 500) { Flash("That's the limit (500 steps)"); return; }
            cfg.Steps.AddRange(Places.NewWay(from, to));
            LogicChanged();
            ShowStepRow(cfg.Steps.Count - 2);
            Flash("Put the steps that lead from \"" + from + "\" to \"" + to + "\" inside, or use Teach and just do it once", 8000);
        }

        void ShowWayMenu(Places.Way w, Control over, Point at)
        {
            if (ClickEngine.IsRunning || recording || w.Row >= cfg.Steps.Count) return;
            var s = cfg.Steps[w.Row];
            string a, b;
            if (!Places.Ends(s, out a, out b)) return;
            var m = LMenu();
            var st = ClickEngine.WayStat(placesForm.Canvas.Map, w);
            m.Items.Add(LItem(a + "  \u2192  " + b + (st == null ? "" : ":  arrived " + st.Ok + " of " + (st.Ok + st.Fail) + " times"), null, false));
            m.Items.Add(LItem("Show its steps in the macro", () => ShowStepRow(cfg.Steps.IndexOf(s)), true, true));
            m.Items.Add(LItem("How long it may take to arrive...", () => EditLimit(cfg.Steps.IndexOf(s))));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Delete this way", () =>
            {
                int i = cfg.Steps.IndexOf(s);
                if (i < 0) return;
                var gone = new HashSet<int>(BlockRows(i));
                ApplyStepOrder(cfg.Steps.Where((x, k) => !gone.Contains(k)).ToList());
            }));
            m.Show(over, at);
        }

        /// <summary>The steps for when no place is recognized: shows them, or adds them with Esc inside.</summary>
        void ShowLost()
        {
            if (ClickEngine.IsRunning || recording) return;
            int at = cfg.Steps.FindIndex(Places.IsLost);
            if (at < 0)
            {
                if (cfg.Steps.Count + 3 > 500) { Flash("That's the limit (500 steps)"); return; }
                var add = Places.NewLost();
                add.Insert(1, new MacroStep { Kind = StepKind.Press, Vk = 0x1B });
                at = cfg.Steps.Count;
                cfg.Steps.AddRange(add);
                LogicChanged();
            }
            ShowStepRow(at);
            Flash("When it hasn't known the screen for a while, it does these steps and looks again. Change them to what closes a pop-up in your game.", 8000);
        }

        /// <summary>The menu of a Go to step: which place.</summary>
        void AddGoItems(ContextMenuStrip m, MacroStep s, int i)
        {
            foreach (var p in cfg.Steps.Where(x => Places.IsPlace(x) && !string.IsNullOrWhiteSpace(x.Text)).Take(40))
            {
                string n = p.Text.Trim();
                m.Items.Add(LItem("Go to \"" + n + "\"", () => { s.Text = n; LogicChanged(i); }, true, Places.Same(s.Text, n)));
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Open the map", ShowPlaces));
        }

        /// <summary>Clicking the words of a place step. True when it was one.</summary>
        bool EditPlaceText(StepRow row)
        {
            var s = row.S;
            if (Places.IsPlace(s)) ShowPlaceMenu(row.Index, row, new Point(Theme.S(116), row.Height));
            else if (Places.IsGo(s)) { var m = LMenu(); AddGoItems(m, s, row.Index); ShowLMenu(m, row); }
            else if (Places.IsPop(s)) ShowPopMenu(row.Index, row, new Point(Theme.S(116), row.Height));
            else if (Places.IsWay(s) || Places.IsHere(s) || Places.IsMap(s)) ShowPlaces();
            else if (Places.IsLost(s)) EditLimit(row.Index);
            else return false;
            return true;
        }

        /// <summary>A tile of the step picker: a place (110), Go to (111), Play this place (112), Play the map (113) or a pop-up (114).</summary>
        void InsertPlaceStep(int at, int code)
        {
            if (code == StepPalette.PlaceCode) { ShowPlaces(); AddPlaceScreen(); return; }
            if (code == StepPalette.PopCode) { ShowPlaces(); AddPopNow(); return; }
            if (cfg.Steps.Count >= 500) { Flash("That's the limit (500 steps)"); return; }
            var first = cfg.Steps.FirstOrDefault(x => Places.IsPlace(x) && !string.IsNullOrWhiteSpace(x.Text));
            var s = code == StepPalette.MapCode ? new MacroStep { Kind = StepKind.Call, X = Places.MapCall, Ms = Places.GoLimit } : code == StepPalette.GoCode ? new MacroStep { Kind = StepKind.Call, X = Places.GoCall, Text = first == null ? "" : first.Text.Trim(), Ms = Places.GoLimit }
                                               : new MacroStep { Kind = StepKind.Call, X = Places.HereCall, Ms = Places.HereLimit };
            var order = cfg.Steps.ToList();
            order.Insert(at, s);
            ApplyStepOrder(order);
            stepList.ClearSelection();
            stepList.ScrollTo(at);
            if (first == null) { ShowPlaces(); Flash("Show it your game's screens first: press Teach on the map"); }
            else Flash(code == StepPalette.MapCode ? "Step " + (at + 1) + " goes to the place whose turn it is and does its steps. Click a place on the map to set how often." : code == StepPalette.GoCode ? "Step " + (at + 1) + " finds its own way to \"" + s.Text + "\" from any place. Click the name to pick another." : "Step " + (at + 1) + " looks which place is on the screen and does that place's steps", 5000);
        }

        void EditPlaceLimit(int i)
        {
            var s = cfg.Steps[i];
            if (Places.IsPlace(s)) { AskOften(s); return; }
            var cc = System.Globalization.CultureInfo.CurrentCulture;
            string hint = Places.IsWay(s) ? "How long it may take to arrive once its steps are done, in seconds. Empty = up to " + Places.ArriveMs / 1000 + ", less once it knows the way is quick."
                        : Places.IsLost(s) ? "How long the screen must be unknown before these steps run, in seconds. Empty = " + Places.LostMs / 1000 + "."
                        : Places.IsGo(s) || Places.IsMap(s) ? "The longest the whole trip may take, in seconds. Empty = no limit."
                        : "The longest it looks for a place it knows, in seconds. Empty = keep looking.";
            string v = PromptForm.Ask(this, Logic.Title(s) + " (step " + (i + 1) + ")", hint, s.Ms > 0 ? (s.Ms / 1000.0).ToString("0.##", cc) : "", true);
            if (v == null) return;
            double sec = 0;
            if (v.Trim().Length > 0 && (!double.TryParse(v, System.Globalization.NumberStyles.Float, cc, out sec) || sec < 0.05 || sec > 86400)) { Flash("Type seconds, like 30"); return; }
            s.Ms = (int)Math.Round(sec * 1000);
            LogicChanged(i);
        }
    }
}
