using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Leak checks (checks.exe leaks): opens the real window and does the same things over and over (tabs, menus, dialogs,
    /// themes, runs, pictures, ghost runs), then compares what Windows says the app holds: GDI objects, window objects,
    /// handles and memory. Whatever grows a little with every round is a leak. "leaks NAME" does only the ones with NAME in them.
    /// </summary>
    static partial class Checks
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int which);

        struct Held
        {
            public int Gdi, User, Handles; public double Mb, Net;
            public static Held Now(bool collect)
            {
                if (collect) for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); Application.DoEvents(); }
                using (var p = Process.GetCurrentProcess())
                    return new Held { Gdi = GetGuiResources(p.Handle, 0), User = GetGuiResources(p.Handle, 1), Handles = p.HandleCount, Mb = p.PrivateMemorySize64 / 1048576.0, Net = GC.GetTotalMemory(false) / 1048576.0 };
            }
        }

        internal static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(2); } while (sw.ElapsedMilliseconds < ms);
        }

        /// <summary>
        /// Runs a check inside a message loop, like the real app. Without one, the first menu makes Windows Forms install a message hook
        /// that's still there while the program ends, and Windows then sometimes calls into code that's already gone (0xC000041D).
        /// </summary>
        internal static int InLoop(Func<int> check)
        {
            int r = 1;
            using (var first = new System.Windows.Forms.Timer { Interval = 1 })
            {
                first.Tick += (s, e) => { first.Stop(); try { r = check(); } catch (Exception ex) { Console.WriteLine("FAILED: " + ex); } finally { Application.ExitThread(); } };
                first.Start();
                Application.Run();
            }
            return r;
        }

        static int Leaks(string only)
        {
            string data = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), AppInfo.PortableFolder);
            if (Directory.Exists(data)) Directory.Delete(data, true);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "settings.ini"), "mode=4\nopenTab=0\ntours=255\ntutorialSeen=1\nupdateEvery=3\nrecordMouse=1\n");
            AppInfo.DetectPortable(Application.ExecutablePath);
            Ok(AppInfo.PortableDir != null, "the leak checks use their own settings folder");
            if (AppInfo.PortableDir == null) return 1;
            Application.ThreadException += (s, e) => { bad++; Console.WriteLine("FAILED: the window threw " + e.Exception); };
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Dpi = Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            using (var f = new MainForm(false))
            {
                f.Show();
                f.LeakSetUp();
                Pump(600);
                Console.WriteLine("  {0,-34}{1,6}{2,8}{3,8}{4,8}{5,9}{6,9}{7,7}   (what stays, for each time; 'loose' = only let go when .NET cleans up)", "", "times", "GDI", "windows", "handles", "MB", "loose", "ms");
                foreach (var w in f.LeakWork())
                {
                    if (!string.IsNullOrEmpty(only) && !Wanted(w.Name, only)) continue;
                    try { LeakRound(w); }
                    catch (Exception ex) { bad++; Console.WriteLine("FAILED: " + w.Name + " threw " + ex); }
                }
                f.LeakClose();
            }
            if (bad == 0) try { Directory.Delete(data, true); } catch { }
            Console.WriteLine(bad == 0 ? "No leaks" : bad + " leaking or failing");
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Console.WriteLine("closing with " + bad + " / " + Environment.ExitCode);
            return bad;
        }

        static readonly string[] LeakParts = { "circuit", "tab", "menu", "window", "run" };

        /// <summary>One part of the checks (they can run at the same time on different computers); "other" is what's in none of them.</summary>
        static bool Wanted(string name, string only)
        {
            Func<string, bool> has = p => name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0;
            if (only == "other") return !LeakParts.Any(has);
            return has(only) && (!LeakParts.Contains(only) || LeakParts.First(has) == only);
        }

        internal class Work { public string Name; public int Times; public Action<int> Do; public double MaxMb = 0.12; }

        static void LeakRound(Work w)
        {
            // the first rounds fill caches (fonts, icons, compiled code): they don't count
            for (int i = 0; i < Math.Max(4, w.Times / 3); i++) w.Do(i);
            Pump(120);
            string say = "";
            for (int go = 0; ; go++)
            {
                var a = Held.Now(true);
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < w.Times; i++) w.Do(i);
                Pump(60);
                double ms = sw.Elapsed.TotalMilliseconds / w.Times;
                var loose = Held.Now(false);
                Pump(100);
                var b = Held.Now(true);
                double n = w.Times;
                double gdi = (b.Gdi - a.Gdi) / n, user = (b.User - a.User) / n, han = (b.Handles - a.Handles) / n, mb = (b.Mb - a.Mb) / n;
                Console.WriteLine("  {0,-34}{1,6}{2,8:0.0}{3,8:0.0}{4,8:0.0}{5,9:0.000}{6,9}{7,7:0}{8}", w.Name, w.Times, gdi, user, han, mb,
                    ((loose.Gdi + loose.User + loose.Handles - b.Gdi - b.User - b.Handles) / n).ToString("0.0") + "/" + Math.Max(0, (loose.Mb - b.Mb) / n).ToString("0.0"), ms, go > 0 ? "   again" : "");
                double left = Math.Max(0, (loose.Mb - b.Mb) / n);   // big things nobody freed, waiting for .NET to clean up
                say = left > w.MaxMb + 2 ? "memory that waits for .NET to clean up" : gdi >= 0.5 ? "drawing objects (GDI)" : user >= 0.5 ? "windows or menus" : han >= 0.5 ? "handles" : mb > w.MaxMb ? "memory" : null;
                done++;
                if (say == null) return;
                if (go == 1) break;   // once can be a cache that filled late: a leak goes on
            }
            bad++;
            Console.WriteLine("FAILED: " + w.Name + " leaks " + say);
        }
    }

    partial class MainForm
    {
        System.Windows.Forms.Timer leakShut;
        Form leakGame;

        /// <summary>Things to work with: steps, points, pictures, and a second window that plays the game.</summary>
        internal void LeakSetUp()
        {
            Location = new Point(10, 10);
            // closes what opens by itself: menus and dialogs, right after they show
            leakShut = new System.Windows.Forms.Timer { Interval = 25 };
            leakShut.Tick += (s, e) => LeakShutAll();
            leakShut.Start();
            List<MacroStep> st; int line; string err;
            MacroScript.TryParse("set hp = 5\nloop 3\npress F24\nif hp > 2\nset hp = hp - 1\nelse\nwait 5ms\nend\nend\nwhile hp < 9\nset hp++\npress F24\nend\nwait 5-9ms\nplace Shop\npress F24\nend", out st, out line, out err);
            if (st == null) MacroScript.TryParse("set hp = 5\nloop 3\npress F24\nwait 5ms\nend", out st, out line, out err);
            SelectTab(TabFlow);
            FlowInsertSteps(0, st);
            for (int i = 0; i < 12; i++) cfg.Points.Add(new ClickPoint { X = 700 + i * 9, Y = 500 + i * 5, ExtraMs = 5 });
            Directory.CreateDirectory(Template.DirOf(""));
            var r = new Random(3);
            for (int i = 0; i < 6; i++)
                using (var b = new Bitmap(40, 30)) { for (int y = 0; y < 30; y++) for (int x = 0; x < 40; x++) b.SetPixel(x, y, Color.FromArgb(r.Next(256), r.Next(256), r.Next(256))); b.Save(Path.Combine(Template.DirOf(""), "leak" + i + ".png")); }
            RefreshTargets();
            leakGame = new Form { Text = "A game", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(60, 60, 900, 640), BackColor = Color.DarkGreen, ShowInTaskbar = false };
            leakGame.Show();
            Checks.Pump(100);
            Activate();
        }

        internal void LeakClose() { leakShut.Dispose(); leakGame.Dispose(); exiting = true; updateExit = true; Close(); }

        static readonly PropertyInfo Strips = typeof(ToolStripManager).GetProperty("ToolStrips", BindingFlags.Static | BindingFlags.NonPublic);

        static readonly MethodInfo TrayMenu = typeof(Tray).GetMethod("RefreshMenu", BindingFlags.Instance | BindingFlags.NonPublic), TrayFirst = typeof(Tray).GetMethod("BuildMenu", BindingFlags.Instance | BindingFlags.NonPublic);

        static IEnumerable<ToolStripDropDown> LeakMenus() { return Strips == null ? new List<ToolStripDropDown>() : ((IEnumerable)Strips.GetValue(null, null)).OfType<ToolStripDropDown>().Where(d => !d.IsDisposed && d.Visible).ToList(); }   // (mono keeps no such list)
        IEnumerable<Form> LeakDialogs() { return Application.OpenForms.Cast<Form>().Where(f => f != this && f.Modal && f.Visible).ToList(); }

        void LeakShutAll()
        {
            var menus = LeakMenus().ToList();
            foreach (var m in menus) m.Close(ToolStripDropDownCloseReason.Keyboard);
            if (menus.Count == 0) foreach (var f in LeakDialogs()) f.DialogResult = DialogResult.Cancel;
        }

        /// <summary>Opens something, lets it draw, and waits until it's closed again.</summary>
        Action<int> LeakOpen(Action open)
        {
            return i =>
            {
                open();
                Application.DoEvents();
                var sw = Stopwatch.StartNew();
                do Checks.Pump(15); while (sw.ElapsedMilliseconds < 3000 && (LeakMenus().Any() || LeakDialogs().Any()));
            };
        }

        Checks.Work LeakJob(string name, int times, Action<int> what, double mb = 0.12) { return new Checks.Work { Name = name, Times = times, Do = what, MaxMb = mb }; }

        void LeakRun(ClickJob job, int ms)
        {
            ClickEngine.Start(job);
            var sw = Stopwatch.StartNew();
            while (ClickEngine.IsRunning && sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(1); }
            ClickEngine.Stop();
            Checks.Pump(30);
        }

        /// <summary>
        /// Clicking without moving your mouse, with the game behind another window: colors, pictures and the stop picture
        /// have to come from the game, not from what covers it.
        /// </summary>
        void LeakBackground()
        {
            var pic = targets.First(t => t.Name == "leak5");
            using (var show = new Bitmap(pic.Path))
            using (var box = new PictureBox { Image = show, Bounds = new Rectangle(300, 200, show.Width, show.Height) })
            using (var cover = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, BackColor = Color.Firebrick, ShowInTaskbar = false, TopMost = true, Bounds = leakGame.Bounds })
            {
                leakGame.Controls.Add(box);
                cover.Show();
                Checks.Pump(200);
                var at = leakGame.PointToScreen(new Point(100, 100));
                var key = new ClickExtras { KeyOn = true, KeyVk = 0x87, Watch = 1, WatchX = at.X, WatchY = at.Y, WatchColor = 0x006400, WatchTol = 30 };
                var job = new ClickJob { Mode = 1, X = at.X, Y = at.Y, IntervalMs = 20, BgHwnd = leakGame.Handle, Extras = key };
                LeakRun(job, 700);
                Checks.Ok(ClickEngine.Clicks > 5, "in the background, 'only while this color shows' looks at the game: " + ClickEngine.Clicks + " presses");
                key.WatchColor = 0xB22222;   // the color of the window in front of it
                LeakRun(job, 500);
                Checks.Ok(ClickEngine.Clicks == 0, "...and not at the window in front of it: " + ClickEngine.Clicks + " presses");
                var all = SystemInformation.VirtualScreen;
                var was = ClickEngine.Exclude;
                ClickEngine.Exclude = cover.Bounds;   // it's this app that covers the game
                var stop = new ClickJob { Mode = 4, Steps = LeakSteps("loop 1000\nwait 20ms\nend"), BgHwnd = leakGame.Handle, StopImage = pic, StepArea = all };
                var sw = Stopwatch.StartNew();
                LeakRun(stop, 4000);
                Checks.Ok(sw.ElapsedMilliseconds < 3500, "in the background, the stop picture is looked for in the game");
                sw.Restart();
                LeakRun(new ClickJob { Mode = 3, Targets = new List<Template> { pic }, Area = all, StepArea = all, ScanMs = 20, BgHwnd = leakGame.Handle, Once = true }, 1500);
                Checks.Ok(ClickEngine.Clicks > 0, "in the background, a picture behind this window is found");
                ClickEngine.Exclude = was;
                leakGame.Controls.Remove(box);
            }
        }

        static MacroStep[] LeakSteps(string text)
        {
            List<MacroStep> st; int line; string err;
            if (!MacroScript.TryParse(text, out st, out line, out err)) throw new Exception("line " + line + ": " + err);
            return st.ToArray();
        }

        internal IEnumerable<Checks.Work> LeakWork()
        {
            var key = new ClickExtras { KeyOn = true, KeyVk = 0x87 };   // F24: nothing uses it
            for (int k = 0; k < pages.Length; k++) { int t = k; yield return LeakJob("tab " + t, 12, i => { SelectTab(t); Checks.Pump(30); SelectTab((t + 1) % pages.Length); Checks.Pump(5); }); }

            yield return LeakJob("menu: macros", 12, LeakOpen(ShowSlotPicker));
            yield return LeakJob("menu: this macro", 12, LeakOpen(ShowSlotMenu));
            yield return LeakJob("menu: share", 12, LeakOpen(ShowShareMenu));
            yield return LeakJob("menu: stop picture", 12, LeakOpen(ShowStopImageMenu));
            yield return LeakJob("menu: speeds", 12, LeakOpen(ShowSpeedPresets));
            yield return LeakJob("menu: app icon", 12, LeakOpen(ShowIconMenu));
            yield return LeakJob("menu: themes", 12, LeakOpen(ShowThemeMenu));
            yield return LeakJob("menu: theme table", 12, LeakOpen(ShowThemeTable));
            SelectTab(TabFlow); Checks.Pump(200);
            var v = FlowViews().First();
            var mid = v.Canvas.PointToScreen(new Point(60, 60));
            yield return LeakJob("menu: a block", 12, LeakOpen(() => FlowNodeMenu(v, 1, mid)));
            yield return LeakJob("menu: the graph", 12, LeakOpen(() => FlowCanvasMenu(v, 1, mid)));
            yield return LeakJob("menu: graph view", 12, LeakOpen(() => FlowViewMenu(v, mid)));
            yield return LeakJob("menu: build", 12, LeakOpen(() => FlowBuildMenu(v, mid)));
            yield return LeakJob("menu: tray", 12, i => { TrayFirst.Invoke(tray, null); TrayMenu.Invoke(tray, null); });

            yield return LeakJob("window: variables", 10, LeakOpen(ShowVars));
            yield return LeakJob("window: problems", 10, LeakOpen(ShowProblems));
            yield return LeakJob("window: timing", 10, LeakOpen(ShowTiming));
            yield return LeakJob("window: health", 10, LeakOpen(ShowHealth));
            yield return LeakJob("window: as text", 10, LeakOpen(ShowTextView));
            yield return LeakJob("window: ready-made sequences", 10, LeakOpen(ShowRecipes));
            yield return LeakJob("window: rhythm", 10, LeakOpen(ShowRhythm));
            yield return LeakJob("window: click key", 10, LeakOpen(ShowClickKey));
            yield return LeakJob("window: condition", 10, LeakOpen(() => { using (var c = new CondEditor("Condition", "If", "hp > 3 and at \"Shop\"")) c.ShowDialog(this); }));
            yield return LeakJob("window: pick a spot", 10, LeakOpen(() => PickOverlay.Pick("Pick")));
            yield return LeakJob("window: quick search", 10, i => { ShowQuickSearch(); Checks.Pump(40); foreach (var f in OwnedForms.Where(x => x is QuickSearchForm)) f.Close(); Checks.Pump(30); });
            yield return LeakJob("window: the map", 8, i => { ShowPlaces(); Checks.Pump(60); if (placesForm != null) placesForm.Close(); Checks.Pump(40); });
            yield return LeakJob("window: big point map", 8, i => { OpenBigMap(RectangleF.Empty); Checks.Pump(60); if (bigMap != null) bigMap.Close(); Checks.Pump(40); });
            yield return LeakJob("window: beat grid", 6, i =>
            {
                cfg.Points[0].Beat = "x..x"; cfg.SeqMore = new SeqMore { Beat = true, StepMs = 100, Steps = 16, Song = "AB" };
                ApplySequenceSettings(); RebuildPoints(); SelectTab(TabSequence); Checks.Pump(40);
                OpenBigMap(RectangleF.Empty); Checks.Pump(60); bigMap.Beat.Grid.Pattern = 1; Checks.Pump(20); bigMap.Close(); Checks.Pump(40);
                cfg.Points[0].Beat = ""; cfg.SeqMore = new SeqMore(); ApplySequenceSettings(); RebuildPoints(); Checks.Pump(30);
            });
            yield return LeakJob("window: on the screen", 5, i => { OpenStage(); Checks.Pump(60); StageKey(Keys.Space); Checks.Pump(80); stage.Close(); Checks.Pump(60); }, 1.0);
            yield return LeakJob("window: editing on the screen", 1, i => { if (i == 0) StageEdits(); }, 40);
            yield return LeakJob("window: big graph", 8, i => { OpenFlowBig(); Checks.Pump(60); if (flowBig != null) flowBig.Close(); Checks.Pump(40); });
            yield return LeakJob("window: mini", 10, i => { EnterMini(); Checks.Pump(30); ExitMini(); Checks.Pump(30); });
            yield return LeakJob("tour", 6, i => { StartTour(TourMacro); Checks.Pump(150); if (Tour.Current != null) Tour.Current.End(false); Checks.Pump(80); });

            yield return LeakJob("theme", 8, i => { ApplyTheme(i % 4); Checks.Pump(30); });
            yield return LeakJob("app size", 6, i => { ZoomTo(i % 2 == 0 ? 90 : 100, null); Checks.Pump(160); });
            yield return LeakJob("message at the bottom", 20, i => { Flash("Message " + i); Checks.Pump(20); });
            yield return LeakJob("steps drawn again", 15, i => { SelectTab(TabKeys); RebuildSteps(); Checks.Pump(20); });
            yield return LeakJob("a picture that changed", 10, i =>
            {
                string f = Path.Combine(Template.DirOf(""), "leak0.png");
                using (var b = new Bitmap(60, 40)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.FromArgb(i * 9 % 255, 90, 40)); g.DrawLine(Pens.White, 0, i, 60, 40); } b.Save(f); }
                File.SetLastWriteTime(f, DateTime.Now.AddSeconds(i));
                SelectTab(TabImage); Checks.Pump(20);
            });

            SelectTab(TabFlow); Checks.Pump(100);
            yield return LeakJob("ghost run", 10, i => { FlowGhostRun(0); Checks.Pump(120); FlowClosePlayer(); Checks.Pump(10); });
            yield return LeakJob("cards", 6, i => { for (int c = 0; c < 4; c++) { flowCards.Clear(); FlowShowCard(c); Checks.Pump(20); } FlowCloseCard(); });
            yield return LeakJob("lenses", 8, i => { FlowSetLens((FlowLens)(i % 4)); Checks.Pump(20); });
            yield return LeakJob("map of all macros", 8, i => { FlowSetMap(i % 2 == 0); Checks.Pump(30); });
            FlowSetMap(false); FlowSetLens((FlowLens)0);
            yield return LeakJob("GIF", 3, i =>
            {
                FlowGhostRun(0); Checks.Pump(150);
                string gif = Path.Combine(AppInfo.DataDir, "leak.gif");
                flowPlay.Playing = false;
                FlowMakeGif(flowPlay, v, gif);
                var sw = Stopwatch.StartNew();
                while (flowGifOn && sw.ElapsedMilliseconds < 20000) Checks.Pump(20);
                FlowClosePlayer();
            }, 4);
            yield return LeakJob("undo and redo", 10, i => { FlowInsertSteps(1, LeakSteps("press F24").ToList()); UndoSteps(); Checks.Pump(15); });

            yield return LeakJob("run: clicking", 10, i => LeakRun(new ClickJob { Mode = 0, IntervalMs = 5, Extras = key }, 150));
            yield return LeakJob("run: sequence", 10, i => LeakRun(new ClickJob { Mode = 2, IntervalMs = 5, SeqSpeed = 1, SeqStart = -1, Seq = SeqModel.Blocks(new List<ClickPoint> { new ClickPoint { Kind = 1, Vk = 0x87 }, new ClickPoint { Kind = 1, Vk = 0x87, ExtraMs = 5 } }) }, 150));
            yield return LeakJob("run: macro", 10, i => LeakRun(new ClickJob { Mode = 4, Steps = ResolvedCopy(cfg.Steps), TimeSteps = true }, 150));
            var all = SystemInformation.VirtualScreen;
            Func<ClickJob> look = () => new ClickJob { Mode = 3, Targets = targets.ToList(), Area = all, ScanMs = 10, StopImage = targets.Last(), StepArea = all };
            yield return LeakJob("run: in the background it sees the game", 1, i => { if (i == 0) LeakBackground(); }, 5);
            yield return LeakJob("run: pictures", 6, i => LeakRun(look(), 600));
            yield return LeakJob("run: pictures in the background", 6, i => { var j = look(); j.BgHwnd = leakGame.Handle; LeakRun(j, 600); });
            yield return LeakJob("run: a color in the background", 6, i => LeakRun(new ClickJob { Mode = 1, X = 300, Y = 300, IntervalMs = 10, BgHwnd = leakGame.Handle, Extras = new ClickExtras { KeyOn = true, KeyVk = 0x87, Watch = 1, WatchX = 200, WatchY = 200, WatchColor = 0x006400, WatchTol = 30 } }, 400));
            yield return LeakJob("test click in the background", 2, i => { var t = new Thread(() => ClickEngine.BgTestClick(leakGame.Handle, new Point(300, 300))); t.Start(); while (t.IsAlive) Checks.Pump(20); });
            yield return LeakJob("a long macro run", 2, i => LeakRun(new ClickJob { Mode = 4, Steps = LeakSteps("loop 1000000\nset a++\npress F24\nend"), TimeSteps = true, RapidGuard = false }, 6000), 1.0);
            yield return LeakJob("recording", 8, i => { SelectTab(TabKeys); ToggleRecord(); Checks.Pump(60); if (recording) StopRecording(); Checks.Pump(40); });
            yield return LeakJob("start and stop from the window", 10, i => { StartClicking(0); Checks.Pump(120); ClickEngine.Stop(); Checks.Pump(60); });
            foreach (var w in LeakCircuit()) yield return w;
        }
    }
}
