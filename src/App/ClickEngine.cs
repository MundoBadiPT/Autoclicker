using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
    /// <summary>One click of a sequence. A point clicked 3 times is 3 of these in a row, with the same Index.</summary>
    struct PointData { public int X, Y, Button, ExtraMs, Index, Style, HoldMs; }

    class ClickJob
    {
        public int Mode;              // 0 follow mouse, 1 fixed spot, 2 sequence, 3 find image, 4 keyboard macro
        public int X, Y, Button;
        public PointData[] Points = new PointData[0];
        public bool Double;
        public double IntervalMs = 100;
        public double IntervalMaxMs;  // > IntervalMs: each click waits a random time between the two
        public long MaxClicks;        // modes 0/1 (0 = no limit)
        public long MaxRounds;        // mode 2 (0 = no limit)
        public int SeqGapMs;          // mode 2: pause after each round
        public bool SeqShuffle;       // mode 2: a new random order of the points every round
        public List<SeqBlock> Seq;    // mode 2: the sequence (groups and points), see ClickEngine.Seq.cs
        public int SeqOrder;          // mode 2: 0 in order, 1 shuffle, 2 ping-pong, 3 reverse
        public double SeqSpeed = 1;   // mode 2: 2 = every wait halved
        public int SeqStart = -1;     // mode 2: the first round starts at this point (its index in the list)
        public bool SeqTest;          // mode 2: testing points: every N rounds and chance don't apply
        public int StartDelayMs;
        // find image
        public List<Template> Targets = new List<Template>();
        public int MatchLevel = 1;
        public bool Once = true;
        public bool ReturnMouse = true;
        public Rectangle Area;
        public bool AreaWindow;       // find image: look inside the window in front (its area is read on every look)
        public bool ClickAll;         // find image: click every copy of the picture on screen, not just the first
        public bool MissShots;        // save what the screen looked like when a picture wasn't found (Misses folder)
        public int ScanMs = 60;       // find image: look again about this often when nothing is found
        public int AfterClickMs;      // find image, click once: rest this long after each click
        public Dictionary<Template, PicOpt> Opts = new Dictionary<Template, PicOpt>();   // find image: each picture's own options
        // quality of life
        public int HoldClickMs;       // > 0: hold each click this long (hold-click mode)
        public int JitterPct;         // humanize: +/- this % on every wait
        public int JitterPx;          // humanize: click up to this many pixels from the exact spot
        public long RunForMs;         // > 0: stop after running this long
        public bool HasStopAt;        // stop at a clock time
        public int StopAtTick;        // Environment.TickCount value of that time
        // keyboard macro
        public MacroStep[] Steps = new MacroStep[0];
        public MacroStep[][] SlotSteps;  // every macro of the session, for "Run macro" steps (null = none)
        public int MacroGapMs;        // pause after every step
        public IntPtr FocusHwnd;      // window to switch back to before playing (if Autoclicker is in front)
        public bool FocusAlways;      // started from Autoclicker's own button: always switch to FocusHwnd first
        public int StartStep;         // play the macro from this step (0 = first)
        public double MacroSpeed = 1; // 2 = twice as fast (waits and holds are halved)
        public Dictionary<string, Template> StepImages = new Dictionary<string, Template>();   // pictures used by macro steps
        public Rectangle StepArea;    // where macro steps look for pictures (whole desktop)
        public bool PauseAway;        // pause while another app is in front
        public bool Failsafe;         // stop when the mouse is pushed into the failsafe corner
        public Template StopImage;    // stop when this picture appears (null = off)
        public int BreakEveryMs, BreakForMs;   // human breaks: about every X, rest about Y (0 = off)
        public bool PauseOnTouch;     // pause while you move the mouse yourself
        public bool StopGameClosed;   // stop when the window it works in closes
        public Point FailsafeCorner;
        public bool TimeSteps;        // keep a per-step timing report (off for tests)
        public bool Debug;            // step by step: wait for Next before every step
        public Dictionary<string, double> StartVars;   // the macro's variables and their start values (Variables window)
        public int Glide;             // mouse moves: 0 jump, 1 quick, 2 natural, 3 slow (see GlideTo)
        public bool KeepAwake = true; // the PC doesn't sleep and the screen stays on while it runs
        public IntPtr FollowHwnd;     // spots follow this window while it runs (Zero = off)
        public IntPtr BgHwnd;         // Beta: clicks and keys go straight to this window, the real mouse stays free (Zero = off)
        public Rectangle FollowRect;  // its inside area when the spots were set
        public long MaxFinds;         // macro: stop after this many pictures were found (0 = no limit)
        public bool RapidGuard = true; // crash guard: at most 200 clicks/keys a second, no spinning steps, stop if Autoclicker freezes

        /// <summary>The macro (or one it plays) has a When idle block: the run needs to know when you use the mouse or keyboard.</summary>
        public bool UsesIdle
        {
            get
            {
                Func<MacroStep[], bool> has = l => l != null && l.Any(x => x != null && x.Kind == StepKind.Block && Logic.BT(x) == BlockType.Idle);
                return Mode == 4 && (has(Steps) || (SlotSteps != null && SlotSteps.Any(has)));
            }
        }
    }

    enum EndReason { User = 0, Limit = 1, Timer = 2, Error = 3, Failsafe = 4, Picture = 5, GameClosed = 6, Counter = 7, Frozen = 8, MacroStop = 9, ColorMiss = 10 }

#pragma warning disable 649, 169
    /// <summary>Sends mouse clicks on a background thread with precise timing.</summary>
    static partial class ClickEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public MOUSEINPUT mi; }

        [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)] static extern uint SendInputRaw(uint n, INPUT[] inputs, int size);

        // keyboard input (padded so the struct has the same size as INPUT on 32 and 64 bit)
        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; public uint pad1; public uint pad2; }
        [StructLayout(LayoutKind.Sequential)]
        struct INPUTK { public uint type; public KEYBDINPUT ki; }
        [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)] static extern uint SendInputKRaw(uint n, INPUTK[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll", EntryPoint = "SetCursorPos")] static extern bool SetCursorPosRaw(int x, int y);
        [DllImport("user32.dll", EntryPoint = "GetCursorPos")] static extern bool GetCursorPosRaw(out Point p);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct RECTC { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECTC r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool PeekMessage(IntPtr msg, IntPtr h, uint min, uint max, uint remove);
        static readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        [ThreadStatic] static IntPtr failedRoot;   // a window Windows refused to activate (don't keep retrying it)
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        const uint EsContinuous = 0x80000000, EsSystem = 0x00000001, EsDisplay = 0x00000002;
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint p);

        // Every run gets its own number. A run that outlives Stop() (stuck in a slow step) sees that it is no
        // longer the live run and ends by itself, without touching the state of the run that replaced it.
        static volatile bool runFlag;
        static int liveRun;                        // read with Volatile.Read
        [ThreadStatic] static int myRun;          // 0 on the UI thread
        static bool Mine { get { return myRun == 0 || myRun == Volatile.Read(ref liveRun); } }
        static bool running
        {
            get { return runFlag && Mine; }
            set { if (value) runFlag = true; else if (Mine) runFlag = false; }
        }
        static void End(EndReason r) { if (Mine) endReason = (int)r; }
        static long clicks, rounds, finds;
        static volatile int endReason;
        static readonly Stopwatch runSw = new Stopwatch();
        [ThreadStatic] static Random rng;
        [ThreadStatic] static ClickJob cur;
        [ThreadStatic] static bool hasDeadline;
        [ThreadStatic] static int deadline;
        static volatile int current = -1;
        static volatile bool paused;
        static volatile bool pauseAway, awayNow;
        static IntPtr awayTarget;              // the window the run works in (your game)
        static int awayCheckTick;
        [ThreadStatic] static ImageFinder stepFinder;
        [ThreadStatic] static Random wrng;
        [ThreadStatic] static bool hasRunFor, hasStopAt;   // "Run for" (pausing extends it) and "Stop at" (a clock time, never moves)
        [ThreadStatic] static int runForEnd, stopAtEnd;
        static int startAt;
        static Thread worker;

        public static bool IsRunning { get { return running; } }
        public static long Clicks { get { return Interlocked.Read(ref clicks); } }
        public static long Rounds { get { return Interlocked.Read(ref rounds); } }
        /// <summary>How many times an image was found (a new appearance) during this run.</summary>
        public static long Finds { get { return Interlocked.Read(ref finds); } }
        /// <summary>Why the last run ended.</summary>
        public static EndReason LastEnd { get { return (EndReason)endReason; } }
        /// <summary>Milliseconds spent actually clicking in this run (countdown not included).</summary>
        public static long RunMs { get { return runSw.ElapsedMilliseconds; } }
        /// <summary>Index of the sequence point clicked last (-1 if none).</summary>
        public static int CurrentPoint { get { return current; } }

        /// <summary>Paused runs keep their place (point, step, round, count) and continue on resume.</summary>
        public static bool Paused
        {
            get { return paused && running; }
            set { paused = value && running; }
        }

        /// <summary>Paused on its own because another app is in front of your game.</summary>
        public static bool AwayPaused { get { return awayNow && running && !paused; } }

        /// <summary>True while another app (not Autoclicker, not the game) is in front. Checked at most every 40 ms.</summary>
        static bool Away()
        {
            if (!pauseAway || bgHwnd != IntPtr.Zero) return awayNow = false;   // in the background another app may be in front
            int now = Environment.TickCount;
            if (now - awayCheckTick < 40) return awayNow;
            awayCheckTick = now;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return awayNow;              // Windows is switching windows
                IntPtr root = GetAncestor(fg, 2);
                if (root == IntPtr.Zero) root = fg;
                uint pid;
                GetWindowThreadProcessId(root, out pid);
                if (pid == myPid) return awayNow = false;           // Autoclicker itself doesn't count
                if (awayTarget == IntPtr.Zero) { awayTarget = root; return awayNow = false; }
                return awayNow = root != awayTarget;
            }
            catch { return awayNow = false; }
        }

        static bool Held() { return paused || Away() || OnBreak() || Touched(); }

        // ---- human breaks: rest for a while about every X minutes (times vary +/- 30%) ----
        static int breakEvery, breakFor, nextBreak, breakUntil;
        static volatile bool onBreak;
        static readonly Random brng = new Random();
        static int Vary30(int ms) { lock (brng) return (int)(ms * (0.7 + brng.NextDouble() * 0.6)); }

        static bool OnBreak()
        {
            if (breakEvery <= 0 || breakFor <= 0) return onBreak = false;
            int now = Environment.TickCount;
            if (onBreak)
            {
                if (now - breakUntil < 0) return true;
                nextBreak = now + Vary30(breakEvery);
                return onBreak = false;
            }
            if (now - nextBreak >= 0) { breakUntil = now + Vary30(breakFor); return onBreak = true; }
            return false;
        }

        /// <summary>Taking a human break right now: milliseconds left, or -1.</summary>
        public static int BreakMsLeft { get { return running && onBreak ? Math.Max(0, breakUntil - Environment.TickCount) : -1; } }

        // ---- pause while you use the mouse yourself ----
        static volatile bool touchPause;
        static int lastTouch, lastEngineMove;
        static volatile bool touchedOnce;

        /// <summary>Called (from the mouse hook) when you move or click the mouse yourself.</summary>
        public static void UserTouched()
        {
            if (Environment.TickCount - lastEngineMove < 80) return;   // that was us moving it
            UserInput();
            if (!touchPause || !running) return;
            lastTouch = Environment.TickCount;
            touchedOnce = true;
        }

        // ---- you, away from the mouse and keyboard (When idle blocks) ----
        static int lastUserTick = Environment.TickCount;
        static int userInputs;   // goes up every time you use the mouse or keyboard yourself (input a program sends doesn't count)

        /// <summary>You used the mouse or the keyboard yourself (called from the hooks).</summary>
        public static void UserInput()
        {
            lastUserTick = Environment.TickCount;
            Interlocked.Increment(ref userInputs);
        }

        /// <summary>How long you've left the mouse and keyboard alone, in ms.</summary>
        static int AwayMs { get { return Environment.TickCount - Volatile.Read(ref lastUserTick); } }

        [ThreadStatic] static bool idleOn;     // the run is inside a When idle block's steps
        [ThreadStatic] static int idleMark;    // userInputs when that block started its steps

        /// <summary>You came back while a When idle block's steps run: waits and holds end early so it can start over.</summary>
        static bool IdleCut() { return idleOn && Volatile.Read(ref userInputs) != idleMark; }

        static bool Touched() { return touchPause && touchedOnce && Environment.TickCount - lastTouch < 1500; }

        /// <summary>Paused because you're using the mouse (continues 1.5 s after you stop).</summary>
        public static bool TouchPaused { get { return running && !paused && Touched(); } }

        // ---- what's left, for the status badge ----
        static volatile int pubDeadline;
        static volatile bool pubHasDeadline;
        static volatile int counterNow, counterGoal;

        /// <summary>Time left before "Run for" / "Stop at" ends the run, or -1.</summary>
        public static int MsLeft { get { return running && pubHasDeadline ? Math.Max(0, pubDeadline - Environment.TickCount) : -1; } }

        /// <summary>The last Counter step's progress (count / goal), goal 0 if none.</summary>
        public static void CounterProgress(out int now, out int goal) { now = counterNow; goal = counterGoal; }

        // ---- find-image status, read by the UI ----
        static readonly object statLock = new object();
        static string lastFound;
        static Point lastPos;
        static int lastScanMs;
        static Rectangle exclude;
        public static void GetFindStatus(out string name, out Point pos, out int scanMs)
        {
            lock (statLock) { name = lastFound; pos = lastPos; scanMs = lastScanMs; }
        }
        static readonly Dictionary<string, int> findCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, int> findTick = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>This run (or the last one): how often each picture was found, and when last (Environment.TickCount).</summary>
        public static Dictionary<string, int[]> FindCounts()
        {
            lock (statLock) return findCount.ToDictionary(kv => kv.Key, kv => new[] { kv.Value, findTick[kv.Key] }, StringComparer.OrdinalIgnoreCase);
        }
        static void CountFind(Template t)
        {
            if (t == null) return;
            lock (statLock) { int c; findCount.TryGetValue(t.Name, out c); findCount[t.Name] = c + 1; findTick[t.Name] = Environment.TickCount; }
        }
        /// <summary>The app's own window: matches inside it are ignored.</summary>
        public static Rectangle Exclude
        {
            get { lock (statLock) return exclude; }
            set { lock (statLock) exclude = value; }
        }

        public static int MsUntilStart
        {
            get
            {
                if (!running) return 0;
                int r = startAt - Environment.TickCount;
                return r > 0 ? r : 0;
            }
        }

        // ---- crash guard: keeps very fast runs from flooding Windows with input or freezing Autoclicker ----
        public const int GuardMinGapMs = 5;          // at most 200 presses a second (the Click tab's own limit)
        const int GuardFreezeMs = 5000;              // the window hasn't answered this long while a run goes: stop
        const int GuardStepWindowMs = 50, GuardStepsPerWindow = 100;   // at most 2000 macro steps a second
        static volatile bool guardOn;
        static volatile int uiBeat, throttledAt;
        [ThreadStatic] static int guardCheck;
        [ThreadStatic] static double lastPress;
        static readonly Stopwatch paceSw = Stopwatch.StartNew();

        /// <summary>Called by the window on every update: it is alive and answering.</summary>
        public static void UiBeat() { uiBeat = Environment.TickCount; }

        /// <summary>The crash guard slowed this run down in the last second (it asks for more than the safe speed).</summary>
        public static bool GuardThrottling { get { return running && guardOn && Environment.TickCount - throttledAt < 1000; } }

        /// <summary>Crash guard: presses (clicks and keys) at least 5 ms apart, so Windows and the game can keep up.</summary>
        static void Pace()
        {
            if (!guardOn) return;
            double due = lastPress + GuardMinGapMs;
            double wait = due - paceSw.Elapsed.TotalMilliseconds;
            if (wait > 0)
            {
                throttledAt = Environment.TickCount;
                if (wait >= 2) Thread.Sleep((int)wait);
                while (paceSw.Elapsed.TotalMilliseconds < due) Thread.SpinWait(50);
            }
            lastPress = paceSw.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Crash guard: Autoclicker's own window stopped answering while this run kept going (flooded or stuck).
        /// Stops the run, so the app can recover and you get your mouse back.
        /// </summary>
        static bool FrozenHit()
        {
            if (!guardOn) return false;
            int now = Environment.TickCount;
            int gap = now - guardCheck;
            guardCheck = now;
            if (gap > 1000) { uiBeat = now; return false; }   // the run itself was busy (a long step, the PC asleep): count again from now
            if (now - uiBeat < GuardFreezeMs) return false;
            End(EndReason.Frozen);
            running = false;
            return true;
        }

        public static void Start(ClickJob job)
        {
            Stop();
            guardOn = job.RapidGuard;
            uiBeat = Environment.TickCount;
            throttledAt = Environment.TickCount - 10000;
            Interlocked.Exchange(ref clicks, 0);
            Interlocked.Exchange(ref rounds, 0);
            Interlocked.Exchange(ref finds, 0);
            lock (spotLock) spots.Clear();
            missShots = job.MissShots;
            debugOn = job.Debug && job.Mode == 4;
            debugWaiting = false;
            debugStep = null;
            debugLast = "";
            varsAll = "";
            Interlocked.Exchange(ref debugGo, 0);
            endReason = (int)EndReason.User;
            runSw.Reset();
            current = -1;
            lastHealth = null;
            lock (driftLock) drift.Clear();
            paused = false;
            pauseAway = job.PauseAway;
            awayNow = false;
            awayTarget = IntPtr.Zero;
            awayCheckTick = 0;
            gameCheckTick = 0;
            stopGameClosed = job.StopGameClosed;
            startAt = Environment.TickCount + job.StartDelayMs;
            int id = Interlocked.Increment(ref liveRun);
            running = true;
            worker = new Thread(delegate () { myRun = id; Loop(job); });
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.AboveNormal;
            worker.Start();
            if (job.StopImage != null)
            {
                var mine = worker;
                var watch = new Thread(delegate () { myRun = id; WatchPicture(job, mine); });
                watch.IsBackground = true;
                watch.Start();
            }
        }

        /// <summary>Checks for the "stop" picture a few times a second; stops the run when it shows up.</summary>
        static void WatchPicture(ClickJob job, Thread mine)
        {
            try
            {
                using (var f = new ImageFinder())
                {
                    while (running && worker == mine)
                    {
                        Thread.Sleep(400);
                        if (!running || worker != mine || paused || Environment.TickCount - startAt < 0) continue;
                        Point c; Template which;
                        bool hit = false;
                        try { hit = f.Find(new[] { job.StopImage }, job.StepArea, job.MatchLevel, Exclude, out c, out which); } catch { }
                        if (hit && running && worker == mine) { End(EndReason.Picture); running = false; }
                    }
                }
            }
            catch (Exception ex) { Log.Error(ex, "stop-picture watcher"); }
        }

        static volatile bool stopGameClosed;
        static int gameCheckTick;

        /// <summary>The window the run works in was closed (game quit or crashed): stop. Checked about 3 times a second.</summary>
        static bool GameClosedHit()
        {
            if (!stopGameClosed) return false;
            int now = Environment.TickCount;
            if (now - gameCheckTick < 300) return false;
            gameCheckTick = now;
            try
            {
                if (awayTarget == IntPtr.Zero)
                {
                    IntPtr fg = GetForegroundWindow();
                    if (fg == IntPtr.Zero) return false;
                    IntPtr root = GetAncestor(fg, 2);
                    if (root == IntPtr.Zero) root = fg;
                    uint pid;
                    GetWindowThreadProcessId(root, out pid);
                    if (pid != myPid && IsWindowVisible(root)) awayTarget = root;
                    return false;
                }
                if (IsWindow(awayTarget)) return false;
            }
            catch { return false; }
            End(EndReason.GameClosed);
            running = false;
            return true;
        }

        public static void Stop()
        {
            running = false;
            Thread t = worker;
            // a short wait lets the old run release its keys; if it's stuck, it ends by itself later (see liveRun)
            if (t != null && t != Thread.CurrentThread) t.Join(300);
            worker = null;
        }

        static void Loop(ClickJob job)
        {
            timeBeginPeriod(1);
            // keep the PC awake: no sleep, screen stays on (this thread's request ends with the run)
            if (job.KeepAwake) try { SetThreadExecutionState(EsContinuous | EsSystem | EsDisplay); } catch { }
            followHwnd = job.FollowHwnd; followFrom = job.FollowRect; followNow = job.FollowRect; followTick = 0;
            failedRoot = IntPtr.Zero;
            BgStart(job.Mode != 0 ? job.BgHwnd : IntPtr.Zero);   // follow-the-mouse clicks where your mouse is: never in the background
            // give this thread a message queue (needed to hand focus to the target window)
            IntPtr msg = Marshal.AllocHGlobal(64);
            try { PeekMessage(msg, IntPtr.Zero, 0, 0, 0); } catch { }
            finally { Marshal.FreeHGlobal(msg); }
            try
            {
                while (running && (startAt - Environment.TickCount) > 0) Thread.Sleep(15);
                rng = new Random();
                cur = job;
                hasRunFor = job.RunForMs > 0;
                if (hasRunFor) runForEnd = Environment.TickCount + (int)Math.Min(job.RunForMs, int.MaxValue / 2);
                hasStopAt = job.HasStopAt;
                stopAtEnd = job.StopAtTick;
                UpdateDeadline();
                breakEvery = job.BreakEveryMs; breakFor = job.BreakForMs; onBreak = false;
                nextBreak = Environment.TickCount + Vary30(Math.Max(1, breakEvery));
                touchPause = job.PauseOnTouch && job.Mode != 0;
                touchedOnce = false;
                lastUserTick = Environment.TickCount;   // you just started it
                idleOn = false;
                counterNow = 0; counterGoal = 0;
                if (!running) return;
                runSw.Start();
                if (job.Mode == 3) { FindLoop(job); return; }
                if (job.Mode == 4) { MacroLoop(job); return; }

                if (job.Mode == 2 && job.Seq != null) { SeqLoop(job); return; }
                double interval = Math.Max(1.0, job.IntervalMs);
                bool seq = job.Mode == 2 && job.Points.Length > 0;
                int n = job.Points.Length;
                // Game-friendly timing that fits inside each click's time slot:
                // after moving, wait a moment so the game sees the cursor arrive; hold the button briefly.
                int settle = (int)Math.Min(50, interval * 0.3);
                int hold = job.HoldClickMs > 0 ? job.HoldClickMs : (int)Math.Min(40, interval * 0.3);
                int idx = 0;
                int[] order = Enumerable.Range(0, n).ToArray();

                var sw = Stopwatch.StartNew();
                double next = 0;
                while (running && !TimeUp())
                {
                    if (PauseGate()) { next = sw.Elapsed.TotalMilliseconds; if (!running) break; }
                    double extra = 0;
                    bool heldThis = false;
                    if (seq)
                    {
                        if (idx == 0 && job.SeqShuffle && n > 1) order = ShuffledOrder(job.Points, rng);
                        var p = job.Points[order[idx]];
                        var at = Jitter(Follow(p.X, p.Y));
                        if (!CursorAt(at.X, at.Y))
                        {
                            EnsureActive(at);
                            GlideTo(at.X, at.Y);
                            if (settle > 0) Thread.Sleep(settle);
                        }
                        heldThis = p.Style == 2;
                        PressN(p.Button, p.Style == 1 || (p.Style == 0 && job.Double), Vary(heldThis ? Math.Max(10, p.HoldMs) : hold));
                        current = p.Index;
                        extra = p.ExtraMs;
                        idx++;
                        if (idx >= n) { idx = 0; Interlocked.Increment(ref rounds); extra += job.SeqGapMs; }
                    }
                    else
                    {
                        if (job.Mode == 1)
                        {
                            var at = Jitter(Follow(job.X, job.Y));
                            if (!CursorAt(at.X, at.Y))
                            {
                                EnsureActive(at);
                                GlideTo(at.X, at.Y);
                                if (settle > 0) Thread.Sleep(settle);
                            }
                        }
                        PressN(job.Button, job.Double, Vary(hold));
                    }

                    long c = Interlocked.Increment(ref clicks);
                    if (seq) { if (job.MaxRounds > 0 && idx == 0 && Rounds >= job.MaxRounds) { End(EndReason.Limit); break; } }
                    else if (job.MaxClicks > 0 && c >= job.MaxClicks) { End(EndReason.Limit); break; }
                    if (TimeUp()) break;

                    double now = sw.Elapsed.TotalMilliseconds;
                    if (job.HoldClickMs > 0 || heldThis) next = now + Vary(Gap(job, interval) + extra);   // hold mode: wait after each release
                    else next += Vary(Gap(job, interval) + extra);
                    if (now > next + 250) next = now; // fell behind: don't burst to catch up

                    while (running && !TimeUp() && !Held())
                    {
                        double remaining = next - sw.Elapsed.TotalMilliseconds;
                        if (remaining <= 0) break;
                        if (remaining > 2) Thread.Sleep(Math.Min((int)(remaining - 1), 50));
                        else Thread.SpinWait(50);
                    }
                }
            }
            catch (Exception ex)
            {
                End(EndReason.Error);
                Log.Error(ex, "click engine (mode " + job.Mode + ")");
            }
            finally
            {
                timeEndPeriod(1);
                BgStop();
                if (job.KeepAwake) try { SetThreadExecutionState(EsContinuous); } catch { }
                if (Mine)
                {
                    runSw.Stop();
                    running = false;
                    paused = false;
                }
            }
        }

        /// <summary>The sequence in a random order. A point clicked several times keeps its clicks together.</summary>
        static int[] ShuffledOrder(PointData[] pts, Random rng)
        {
            var groups = new List<int[]>();
            for (int i = 0; i < pts.Length; )
            {
                int j = i;
                while (j + 1 < pts.Length && pts[j + 1].Index == pts[i].Index) j++;
                groups.Add(Enumerable.Range(i, j - i + 1).ToArray());
                i = j + 1;
            }
            for (int k = groups.Count - 1; k > 0; k--)
            {
                int r = rng.Next(k + 1);
                var t = groups[k]; groups[k] = groups[r]; groups[r] = t;
            }
            return groups.SelectMany(g => g).ToArray();
        }

        // Timing for Find image clicks (they are rare, so make them as "human" as possible)
        const int SettleMs = 70;   // after moving onto the target, before pressing (several game frames)
        const int HoldMs = 50;     // how long the button stays pressed
        const int AfterMs = 80;    // after releasing, before moving the mouse back

        static void FindLoop(ClickJob job)
        {
            lock (statLock) { lastFound = null; lastScanMs = 0; findCount.Clear(); findTick.Clear(); }
            double interval = Math.Max(1.0, job.IntervalMs);
            Point lastClick = new Point(-99999, -99999);
            bool holding = false;
            Rectangle lastWin = Rectangle.Empty;
            int scanMs = Math.Max(5, job.ScanMs);
            Point? returnTo = null;   // keep-clicking: where the mouse was before we started on a target
            var opts = job.Opts ?? new Dictionary<Template, PicOpt>();
            var none = new PicOpt();
            Func<Template, PicOpt> optOf = t => { PicOpt o; return t != null && opts.TryGetValue(t, out o) ? o : none; };
            var cooled = new Dictionary<Template, int>();   // picture -> when its cooldown ends
            Template stableT = null; Point stableAt = Point.Empty; int stableSince = 0;
            Func<Template, int> levelOf = t => { var o = optOf(t); return o.Level >= 0 ? o.Level : job.MatchLevel; };
            Func<Template, bool> skip = t => { int until; return cooled.TryGetValue(t, out until) && Environment.TickCount - until < 0; };
            Func<Template, Rectangle> areaOf = t => optOf(t).Area;
            var copiesDone = new List<Point>();   // every copy: the copies already clicked while they stay on screen (Click once)
            try
            {
                using (var finder = new ImageFinder())
                {
                    bool seen = false;
                    int missSince = Environment.TickCount;   // nothing found since then (a miss snapshot after a minute)
                    bool missSaved = false;
                    while (running && !TimeUp())
                    {
                        PauseGate();
                        if (!running) break;
                        Point hit; Template which;
                        var sw = Stopwatch.StartNew();
                        bool found;
                        var area = job.Area;
                        if (job.AreaWindow)
                        {
                            area = FrontWindowArea(ref lastWin);
                            if (area.IsEmpty) { Thread.Sleep(200); continue; }   // nothing in front (desktop, a minimized game)
                        }
                        try { found = finder.Find(job.Targets, area, job.MatchLevel, Exclude, out hit, out which, levelOf, cooled.Count > 0 ? skip : null, areaOf); }
                        catch { Thread.Sleep(400); continue; } // screen locked, UAC prompt, etc.
                        int ms = (int)sw.ElapsedMilliseconds;
                        lock (statLock) { lastScanMs = ms; lastFound = found ? which.Name : null; if (found) lastPos = hit; }
                        if (found) NoteFind(finder, which, levelOf(which));

                        if (found)
                        {
                            var o = optOf(which);
                            if (o.SpotX >= 0 && !which.IsColor)
                                hit = new Point(hit.X + Math.Min(o.SpotX, which.W - 1) - which.W / 2, hit.Y + Math.Min(o.SpotY, which.H - 1) - which.H / 2);
                            // "must be on screen for": wait until the same picture stays put long enough
                            if (o.StableMs > 0)
                            {
                                bool same = which == stableT && Math.Abs(hit.X - stableAt.X) < 12 && Math.Abs(hit.Y - stableAt.Y) < 12;
                                if (!same) { stableT = which; stableAt = hit; stableSince = Environment.TickCount; }
                                if (Environment.TickCount - stableSince < o.StableMs) { Thread.Sleep(Math.Max(10, Math.Min(scanMs, 50))); continue; }
                            }
                            else stableT = null;
                        }
                        else stableT = null;

                        if (found) { missSince = Environment.TickCount; missSaved = false; }
                        else if (!missSaved && Environment.TickCount - missSince > MissAfterMs)
                        {
                            missSaved = true;
                            SaveMiss(finder, string.Join(", ", job.Targets.Select(x => x.Name).Distinct().Take(6)), area);
                        }
                        if (!found)
                        {
                            holding = false;
                            seen = false;
                            copiesDone.Clear();
                            if (returnTo.HasValue) { GlideTo(returnTo.Value.X, returnTo.Value.Y); returnTo = null; }
                            Thread.Sleep(Math.Max(5, scanMs - ms));
                            continue;
                        }

                        if (job.ClickAll && !which.IsColor && optOf(which).Action != 5)
                        {
                            // every copy of the picture, in reading order. Click once: a copy is clicked once while it stays put.
                            var o = optOf(which);
                            var copies = finder.FindAllInLast(which, area, levelOf(which), Exclude, areaOf(which));
                            if (o.SpotX >= 0)
                                copies = copies.Select(c => new Point(c.X + Math.Min(o.SpotX, which.W - 1) - which.W / 2, c.Y + Math.Min(o.SpotY, which.H - 1) - which.H / 2)).ToList();
                            var todo = job.Once ? copies.Where(c => !copiesDone.Any(d => Math.Abs(c.X - d.X) < 12 && Math.Abs(c.Y - d.Y) < 12)).ToList() : copies;
                            int done = 0;
                            foreach (var c in todo)
                            {
                                PauseGate();
                                if (!running || TimeUp()) break;
                                if (done > 0) SleepI(Math.Max(10, Vary(Gap(job, interval))));
                                Interlocked.Increment(ref finds);
                                CountFind(which);
                                ClickTarget(Jitter(c), job, o);
                                done++;
                                long cc = Interlocked.Increment(ref clicks);
                                if (job.MaxClicks > 0 && cc >= job.MaxClicks) { End(EndReason.Limit); return; }
                            }
                            copiesDone = copies;
                            if (done > 0 && o.CooldownMs > 0) cooled[which] = Environment.TickCount + o.CooldownMs;
                            if (done > 0 && job.Once && job.AfterClickMs > 0) SleepI(Vary(job.AfterClickMs));
                            Thread.Sleep(Math.Max(10, (int)Math.Min(job.Once ? interval : Gap(job, interval), 150)));
                            continue;
                        }

                        if (job.Once)
                        {
                            // once per appearance: wait until it disappears (or moves) before clicking again
                            bool same = holding && Math.Abs(hit.X - lastClick.X) < 12 && Math.Abs(hit.Y - lastClick.Y) < 12;
                            if (!same)
                            {
                                Interlocked.Increment(ref finds);
                                CountFind(which);
                                var o = optOf(which);
                                ClickTarget(Jitter(hit), job, o);
                                if (o.CooldownMs > 0) cooled[which] = Environment.TickCount + o.CooldownMs;
                                lastClick = hit; holding = true;
                                long c = Interlocked.Increment(ref clicks);
                                if (job.MaxClicks > 0 && c >= job.MaxClicks) { End(EndReason.Limit); return; }
                                if (job.AfterClickMs > 0) SleepI(Vary(job.AfterClickMs));
                            }
                            Thread.Sleep(Math.Max(10, (int)Math.Min(interval, 150)));
                        }
                        else
                        {
                            // keep clicking at the chosen speed, re-checking the screen every ~250 ms
                            if (!seen) { seen = true; Interlocked.Increment(ref finds); CountFind(which); }
                            if (job.ReturnMouse && !returnTo.HasValue) { Point o; if (GetCursorPos(out o)) returnTo = o; }
                            var at = Jitter(hit);
                            var ko = optOf(which);
                            if (ko.Action != 5 && !CursorAt(at.X, at.Y))
                            {
                                EnsureActive(at);
                                GlideTo(at.X, at.Y);
                                Thread.Sleep(SettleMs);
                            }
                            if (ko.Action == 4) { Thread.Sleep(Math.Max(10, scanMs)); continue; }   // just move there
                            int kb = ko.Action == 1 || ko.Action == 3 ? 0 : ko.Action == 2 ? 1 : job.Button;
                            bool kd = ko.Action == 3 || (ko.Action == 0 && job.Double);
                            int hold = job.HoldClickMs > 0 ? job.HoldClickMs
                                     : Math.Max(20, (int)Math.Min(HoldMs, interval * 0.45)); // >= 1 game frame
                            var burst = Stopwatch.StartNew();
                            double next = 0;
                            while (running && !Held() && burst.ElapsedMilliseconds < 250 && !TimeUp())
                            {
                                if (ko.Action == 5) KeyCombo(ko.Vk, 0, Vary(40));
                                else PressN(kb, kd, Vary(hold));
                                long c = Interlocked.Increment(ref clicks);
                                if (job.MaxClicks > 0 && c >= job.MaxClicks) { End(EndReason.Limit); return; }
                                if (job.HoldClickMs > 0) next = burst.Elapsed.TotalMilliseconds + Vary(Gap(job, interval));
                                else next += Vary(Math.Max(Gap(job, interval), hold + 20));
                                double wait = next - burst.Elapsed.TotalMilliseconds;
                                if (wait > 0) Thread.Sleep((int)Math.Min(wait, 250));
                            }
                        }
                    }
                }
            }
            finally
            {
                if (returnTo.HasValue) { Thread.Sleep(AfterMs); GlideTo(returnTo.Value.X, returnTo.Value.Y); }
            }
        }

        /// <summary>The client area of the window in front, on screen. Autoclicker's own window keeps the last one.</summary>
        static Rectangle FrontWindowArea(ref Rectangle last)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return last;
                uint pid; GetWindowThreadProcessId(fg, out pid);
                if (pid == myPid) return last;
                RECTC r;
                if (IsIconic(fg) || !GetClientRect(fg, out r)) return Rectangle.Empty;
                var p = new Point(0, 0);
                if (!ClientToScreen(fg, ref p)) return Rectangle.Empty;
                var a = Rectangle.Intersect(new Rectangle(p.X, p.Y, r.R - r.L, r.B - r.T), System.Windows.Forms.SystemInformation.VirtualScreen);
                if (a.Width < 8 || a.Height < 8) return Rectangle.Empty;
                last = a;
                return a;
            }
            catch { return last; }
        }

        /// <summary>One careful click on a found image: activate its window, glide there, press, release, (go back).</summary>
        static void ClickTarget(Point p, ClickJob job, PicOpt o)
        {
            if (o.Action == 5)
            {
                // press a key: the mouse stays where it is
                EnsureActive(p);
                KeyCombo(o.Vk, 0, job.HoldClickMs > 0 ? job.HoldClickMs : Vary(40));
                return;
            }
            Point old = Point.Empty;
            bool back = o.Action != 4 && job.ReturnMouse && GetCursorPos(out old);
            EnsureActive(p);
            GlideTo(p.X, p.Y);
            Thread.Sleep(SettleMs);
            if (o.Action == 4) return;   // just move there
            int button = o.Action == 1 || o.Action == 3 ? 0 : o.Action == 2 ? 1 : job.Button;
            bool dbl = o.Action == 3 || (o.Action == 0 && job.Double);
            PressN(button, dbl, job.HoldClickMs > 0 ? job.HoldClickMs : Vary(HoldMs));
            if (back)
            {
                Thread.Sleep(AfterMs);
                GlideTo(old.X, old.Y);
            }
        }

        // ---------------- keyboard macro ----------------

        [ThreadStatic] static Action macroRelease, macroPress;   // let go of / press again the keys held by "Key down" steps

        // ---- variables (Set, If "hp < 30", Read number, {name} in Type)
        [ThreadStatic] static Dictionary<string, double> vars;
        [ThreadStatic] static Dictionary<string, Func<Func<string, double>, double>> setCache;
        [ThreadStatic] static Dictionary<string, Func<Func<string, double>, bool>> ifCache;
        [ThreadStatic] static Dictionary<string, string> setName;
        static volatile string varsText = "", varsAll = "";

        /// <summary>The run's variables, like "hp 45  gold 1200" (empty when there are none).</summary>
        public static string VarsText { get { return varsText; } }

        static double GetVar(string name)
        {
            if (string.Equals(name, "round", StringComparison.OrdinalIgnoreCase)) return Rounds + 1;
            double v;
            if (vars != null && vars.TryGetValue(name, out v)) return v;
            bool known;
            v = BuiltIn(name ?? "", out known);
            return v;
        }

        static void SetVarValue(string name, double v)
        {
            if (vars == null || double.IsNaN(v) || double.IsInfinity(v)) return;
            vars[name] = v;
            ShareVars();
            if (Mine)
            {
                lock (liveLock) tape.Set(name, v);
                varsText = string.Join("  ", vars.Take(4).Select(kv => kv.Key + " " + Vars.Show(kv.Value)));
                varsAll = string.Join("  \u00b7  ", vars.Select(kv => kv.Key + " = " + Vars.Show(kv.Value)));
            }
        }

        static void RunSet(MacroStep st)
        {
            string text = st.Text ?? "";
            Func<Func<string, double>, double> f;
            if (!setCache.TryGetValue(text, out f))
            {
                string name, err;
                if (!Vars.TryParseSet(text, out name, out f, out err)) f = null;
                setCache[text] = f;
                setName[text] = name;
            }
            if (f != null)
            {
                SetVarValue(setName[text], f(GetVar));
                stepNote = setName[text] + " is now " + Vars.Show(GetVar(setName[text]));
            }
            else stepNote = "the math has a mistake, nothing changed";
        }

        static bool MathTrue(MacroStep st)
        {
            string text = st.Text ?? "";
            Func<Func<string, double>, bool> f;
            if (!ifCache.TryGetValue(text, out f))
            {
                string err;
                if (!Vars.TryParseCondition(text, out f, out err)) f = null;
                ifCache[text] = f;
            }
            return f != null && f(GetVar);
        }

        /// <summary>Read number: the first number on screen in the step's area into its variable (unchanged if none is seen).</summary>
        static void ReadNumber(MacroStep st)
        {
            if (!Vars.IsName(st.Text ?? "")) return;
            var r = FollowArea(Rectangle.FromLTRB(Math.Min(st.X, st.X2), Math.Min(st.Y, st.Y2), Math.Max(st.X, st.X2), Math.Max(st.Y, st.Y2)));
            string text = Ocr.ReadScreen(r);
            double v;
            if (Ocr.ParseNumber(text, st.Button == 1, out v)) { SetVarValue(st.Text, v); stepNote = "read " + Vars.Show(v) + " into " + st.Text; }
            else stepNote = "no number seen" + (text == null ? " (text reading isn't available)" : " in \"" + text.Trim() + "\"") + ", " + st.Text + " stays " + Vars.Show(GetVar(st.Text));
            if (stepNote.StartsWith("no number")) Log.Info("Read number: no number in \"" + (text ?? "(OCR not available)") + "\" for " + st.Text);
        }

        /// <summary>How long each step of the main macro took in the last run (pauses not counted).</summary>
        public class StepTiming
        {
            public int Index;          // step number - 1
            public MacroStep Step;
            public int Runs;
            public double TotalMs, MaxMs;
            public double AvgMs { get { return Runs > 0 ? TotalMs / Runs : 0; } }
        }

        static volatile StepTiming[] lastTiming;

        /// <summary>The last macro run's per-step times (null before the first macro run). A "Run macro" step includes the macro it plays.</summary>
        public static StepTiming[] LastTiming { get { return lastTiming; } }

        /// <summary>How healthy a macro run was: the step it ended on, which steps failed, and how soon pictures were ready during waits.</summary>
        public class RunHealth
        {
            public int EndStep = -1;     // the main macro's step it was on when it ended (-1: none)
            public int[] Fails;          // per main macro step: how often it failed (picture not found in time, went wrong)
            public List<WaitSample> Waits = new List<WaitSample>();
        }

        /// <summary>
        /// Smart waits: a Wait step followed by a step that looks for a picture. While the wait runs, Autoclicker peeks
        /// for that picture now and then, to learn how soon it is really ready. Times are in the step's own ms (speed undone).
        /// </summary>
        public class WaitSample
        {
            public int Index;            // the Wait step (step number - 1)
            public int WaitMs;           // its length when it ran
            public int Samples, Never;   // waits measured, and how many ended before the picture showed up
            public long ReadySum;        // added up: ms until the picture was there
            public int ReadyMax;
        }

        static volatile RunHealth lastHealth;
        /// <summary>The last macro run's health (null for other runs, tests and before the first run).</summary>
        public static RunHealth LastHealth { get { return lastHealth; } }

        /// <summary>A Wait step this long or longer learns how soon the next step's picture is ready.</summary>
        public const int LearnWaitMs = 600;

        /// <summary>
        /// A Wait step whose next step waits for (or checks) a picture: waits as usual, but peeks for that picture about
        /// every 200 ms to learn when it showed up. False if the step isn't one of those (it then runs as usual).
        /// </summary>
        static bool LearnWait(MacroStep[] steps, int idx, ClickJob job, Dictionary<int, WaitSample> waits, Action releaseHeld, Action pressHeld)
        {
            var st = steps[idx];
            if (stepFinder == null || job.StepImages == null || st.Ms < LearnWaitMs || st.Ms2 > st.Ms) return false;   // random waits are on purpose
            int j = idx + 1;
            while (j < steps.Length && steps[j].Off) j++;
            if (j >= steps.Length) return false;
            var next = steps[j];
            if (!next.NeedsImage || next.Button != 0 || string.IsNullOrEmpty(next.Text) || !job.StepImages.ContainsKey(next.Text)) return false;
            bool whole;
            int ready = SleepWatch(Scaled(job, Vary(st.Ms)), () => { Point c; return ImageOnScreen(next, job, out c); }, releaseHeld, pressHeld, out whole);
            if (!whole && ready < 0) return true;   // the run stopped during the wait: nothing learned
            double sp = job.MacroSpeed > 0.05 ? job.MacroSpeed : 1;
            WaitSample w;
            if (!waits.TryGetValue(idx, out w)) waits[idx] = w = new WaitSample { Index = idx, WaitMs = st.Ms };
            w.Samples++;
            if (ready < 0) { w.Never++; stepNote = "waited; the next step's picture wasn't there yet"; }
            else
            {
                int r = (int)Math.Round(ready * sp);
                w.ReadySum += r;
                w.ReadyMax = Math.Max(w.ReadyMax, r);
                stepNote = "waited; the next step's picture was ready after " + (r < 1000 ? r + " ms" : (r / 1000.0).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " s");
            }
            return true;
        }

        /// <summary>Like SleepI, and calls <paramref name="ready"/> about every 200 ms until it is true. Gives the ms waited
        /// until then (-1: never). <paramref name="whole"/> is true when the whole wait ran.</summary>
        static int SleepWatch(int ms, Func<bool> ready, Action beforePause, Action afterPause, out bool whole)
        {
            int left = ms, done = 0, at = -1, nextCheck = 0;
            var t = Stopwatch.StartNew();
            whole = false;
            while (left > 0 && running)
            {
                if (FailsafeHit() || GameClosedHit() || FrozenHit() || (hasDeadline && Environment.TickCount - deadline >= 0) || IdleCut()) return at;
                if (Held()) { PauseGate(beforePause, afterPause); t.Restart(); continue; }
                if (at < 0 && done >= nextCheck)
                {
                    bool vis = false;
                    try { vis = ready(); } catch { }
                    if (vis) at = done; else nextCheck = done + 200;
                }
                else Thread.Sleep(Math.Min(left, 25));
                int el = (int)t.ElapsedMilliseconds;
                left -= el; done += el;
                t.Restart();
            }
            whole = left <= 0;
            return at;
        }

        // ---- step by step (debug): the run waits before each step until Next is pressed

        static volatile bool debugOn, debugWaiting;
        static int debugGo;
        static volatile MacroStep debugStep;
        static volatile int debugIdx, debugDepth;
        static volatile string debugLast = "";
        [ThreadStatic] static string stepNote;   // what the step just did ("found it", "read 45 into hp"), for the debugger

        /// <summary>The run goes step by step.</summary>
        public static bool Debugging { get { return running && debugOn; } }
        /// <summary>Waiting for Next before <see cref="DebugStep"/>.</summary>
        public static bool DebugWaiting { get { return running && debugOn && debugWaiting; } }
        /// <summary>The step that runs next (or is running).</summary>
        public static MacroStep DebugStep { get { return debugStep; } }
        public static int DebugIndex { get { return debugIdx; } }
        /// <summary>0 in the macro you started, 1 and up inside macros played by "Run macro" steps.</summary>
        public static int DebugDepth { get { return debugDepth; } }
        /// <summary>What the last step did, like "Step 3: true, go to step 7".</summary>
        public static string DebugLast { get { return debugLast; } }
        /// <summary>Every variable of the run, like "hp = 45 · gold = 1200".</summary>
        public static string AllVars { get { return varsAll; } }

        /// <summary>Run the next step.</summary>
        public static void DebugNext() { Interlocked.Exchange(ref debugGo, 1); }
        /// <summary>Stop going step by step: the run carries on by itself.</summary>
        public static void DebugRunOn() { debugOn = false; Interlocked.Exchange(ref debugGo, 1); }

        /// <summary>Waits for Next (the run's clock and "Run for" don't count the wait). False if the run stopped.</summary>
        static bool DebugGate()
        {
            runSw.Stop();
            int t0 = Environment.TickCount;
            debugWaiting = true;
            try
            {
                while (running && debugOn && Interlocked.Exchange(ref debugGo, 0) == 0)
                {
                    if (FailsafeHit() || GameClosedHit()) break;
                    Thread.Sleep(15);
                }
            }
            finally { debugWaiting = false; }
            if (hasRunFor) { runForEnd += Environment.TickCount - t0; UpdateDeadline(); }
            if (running) runSw.Start();
            return running;
        }

        static string StepName(int idx, int depth) { return (depth > 0 ? "Inner step " : "Step ") + (idx + 1); }

        /// <summary>What a step did, for the debugger.</summary>
        static string Outcome(MacroStep st, int jump, double ms, int count)
        {
            if (st.Off) return "turned off, skipped";
            switch (st.Kind)
            {
                case StepKind.If: return jump >= 0 ? "true, go to step " + (jump + 1) : "false, carry on";
                case StepKind.Repeat: return jump >= 0 ? "go back to step " + (jump + 1) : "done repeating, carry on";
                case StepKind.Counter: return jump >= 0 ? "reached " + Math.Max(1, st.Count) + ", go to step " + (jump + 1) : "count is " + count + " of " + Math.Max(1, st.Count);
                case StepKind.FindAny: return (stepNote ?? "gave up") + (jump >= 0 ? ", go to step " + (jump + 1) : ", carry on");
            }
            string t = ms < 1000 ? Math.Round(ms) + " ms" : (ms / 1000).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " s";
            return (stepNote ?? "done") + " (" + t + ")";
        }

        /// <summary>Where to carry on after a "Run macro" step finishes the macro it plays.</summary>
        class Frame { public MacroStep[] Steps; public int Return; public int[] Repeats, Counters; public Shape Shape; public List<BFrame> Blocks; }
        const int MaxCallDepth = 8;   // a macro that runs itself (or a loop of them) stops going deeper here

        static void MacroLoop(ClickJob job)
        {
            var steps = job.Steps;
            int n = steps.Length;
            if (n == 0) return;
            var held = new HashSet<int>();   // keys left down by "Key down" steps (released at the end, always)
            var repeats = new int[n];        // how many times each Repeat step has jumped back so far
            var counters = new int[n];       // how many times each Counter step has been reached
            var frames = new Stack<Frame>(); // "Run macro" steps being played (innermost on top)
            int callAt = 0;                  // the step of the main macro that is playing another macro
            Action releaseHeld = () => { foreach (int vk in held) Key(vk, true); };
            Action pressHeld = () => { foreach (int vk in held) Key(vk, false); };
            macroRelease = releaseHeld;
            macroPress = pressHeld;
            wrng = new Random();
            vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            setCache = new Dictionary<string, Func<Func<string, double>, double>>();
            ifCache = new Dictionary<string, Func<Func<string, double>, bool>>();
            setName = new Dictionary<string, string>();
            varsText = "";
            varsAll = "";
            ResetLive();
            condCache = new Dictionary<string, Cond>();
            shapes = null;
            watchTick = null;
            idleDone = null;
            env = null;
            foundAt = Point.Empty;
            if (job.StartVars != null) foreach (var kv in job.StartVars) if (Vars.IsName(kv.Key)) SetVarValue(kv.Key, kv.Value);
            var shape = ShapeOf(steps);
            var blocks = new List<BFrame>();   // the blocks the run is inside (loops, Try, Actions)
            curBlocks = blocks;
            bool needFinder = steps.Any(x => x.UsesPictures) || (job.SlotSteps != null && job.SlotSteps.Any(sl => sl != null && sl.Any(x => x.UsesPictures)));
            stepFinder = needFinder ? new ImageFinder() : null;
            int instant = 0;   // jumps in a row without a real step (stops a loop of If/Repeat from spinning)
            var mainSteps = steps;
            var tRuns = new int[n];
            var tTotal = new long[n];
            var tMax = new long[n];
            var hFails = new int[n];                           // health: failed steps of the main macro
            var hWaits = new Dictionary<int, WaitSample>();    // health: what the waits learned
            try
            {
                if (job.FocusHwnd != IntPtr.Zero)
                {
                    if (job.FocusAlways) { ActivateRoot(job.FocusHwnd, GetForegroundWindow()); awayTarget = job.FocusHwnd; }
                    else FocusIfOurs(job.FocusHwnd);
                }
                int idx = Math.Max(0, Math.Min(n - 1, job.StartStep));
                bool idleAny = job.UsesIdle;
                idleOn = false;
                // When idle: the outermost one whose steps are running sets idleOn / idleMark. Gives how many
                // "Run macro" levels deep it sits (0 = the macro you started), or -1 when the run isn't inside one.
                Func<int> idleLevel = () =>
                {
                    var up = frames.ToArray();   // innermost first
                    for (int lv = 0; lv <= up.Length; lv++)
                    {
                        var bl = lv < up.Length ? up[up.Length - 1 - lv].Blocks : blocks;
                        foreach (var f in bl) if (f.Type == BlockType.Idle) { idleOn = true; idleMark = f.Mark; return lv; }
                    }
                    idleOn = false;
                    return -1;
                };
                // You came back while a When idle block's steps ran: leave them and go back to its top, where it waits
                // until you're away again and then starts its steps over.
                Func<bool> idleRestart = () =>
                {
                    int lv = idleLevel();
                    if (lv < 0) return false;
                    while (frames.Count > lv)
                    {
                        var fr = frames.Pop();
                        steps = fr.Steps; n = steps.Length; repeats = fr.Repeats; counters = fr.Counters;
                        shape = fr.Shape; blocks = fr.Blocks; curBlocks = blocks;
                    }
                    int k = blocks.FindIndex(f => f.Type == BlockType.Idle);
                    if (k < 0) { idleOn = false; return false; }
                    int op = blocks[k].Op;
                    CutFrom(blocks, k);
                    releaseHeld();   // let go of keys its steps held down: you're using the keyboard now
                    held.Clear();
                    idleOn = false;
                    liveTop = frames.Count == 0;
                    Decide(op, "When idle: you used the mouse or keyboard, it starts over once you're away again");
                    Chip(op, "you came back");
                    stepNote = "you came back, starting over when you're away again";
                    idx = op;
                    return true;
                };
                var roundSw = Stopwatch.StartNew();
                int burst = 0;                      // steps in this short window (crash guard: no step spins the CPU)
                var burstSw = Stopwatch.StartNew();
                int errCount = 0, errSince = Environment.TickCount;   // steps that went wrong lately
                while (running && !TimeUp())
                {
                    PauseGate(releaseHeld, pressHeld);
                    if (!running) break;
                    if (job.MaxFinds > 0 && Interlocked.Read(ref finds) >= job.MaxFinds) { End(EndReason.Limit); break; }   // this macro's own limit
                    if (++burst > (guardOn ? GuardStepsPerWindow : 1000))
                    {
                        long el = burstSw.ElapsedMilliseconds;
                        if (el < GuardStepWindowMs)
                        {
                            if (guardOn) throttledAt = Environment.TickCount;
                            Thread.Sleep((int)(GuardStepWindowMs - el));   // give Windows, the game and Autoclicker's window a breath
                        }
                        burst = 0; burstSw.Restart();
                    }
                    else if (burstSw.ElapsedMilliseconds >= GuardStepWindowMs) { burst = 0; burstSw.Restart(); }
                    if (idleAny)
                    {
                        if (debugOn) idleOn = false;   // step by step: you're using the mouse to press Next
                        else if (idleLevel() >= 0 && IdleCut()) idleRestart();
                    }
                    if (shape.Any)
                    {
                        liveTop = frames.Count == 0;
                        int w = WatcherDue(steps, shape, blocks, idx, job);   // Whenever: its check came true
                        if (w >= 0) idx = w;
                    }
                    var st = steps[idx];
                    current = frames.Count == 0 ? idx : callAt;
                    liveTop = frames.Count == 0;
                    if (frames.Count == 0) Hop(idx, steps, shape);
                    stepFailed = false;   // inside another macro: show the step that plays it
                    stepNote = null;
                    var pp = pausePoints;
                    if (pp != null && Mine && frames.Count == 0 && !st.Off && pp.Contains(idx)) debugOn = true;   // a pause point: step by step from here
                    if (debugOn && Mine && !st.Off)   // turned-off steps are skipped without stopping
                    {
                        debugStep = st; debugIdx = idx; debugDepth = frames.Count;
                        if (!DebugGate()) break;
                    }
                    int timeAt = current;
                    bool timeTop = frames.Count == 0;
                    long t0 = runSw.ElapsedTicks;                 // the run's clock stops while paused

                    int jump = -1;
                    int logicNext = -1;   // a logic step's next step (-1: none ran)
                    try
                    {
                        if (st.Off && st.Kind == StepKind.Block && shape.IsOpener(idx)) logicNext = Math.Min(n, shape.End[idx] + 1);   // a turned-off block is skipped whole
                        else if (st.Off) { }   // turned off: skip it
                        else if (st.Kind == StepKind.RunMacro)
                        {
                            Interlocked.Increment(ref clicks);
                            var sub = job.SlotSteps != null && st.Count >= 0 && st.Count < job.SlotSteps.Length ? job.SlotSteps[st.Count] : null;
                            if (sub != null && sub.Length > 0 && frames.Count < MaxCallDepth)
                            {
                                if (frames.Count == 0) callAt = idx;
                                frames.Push(new Frame { Steps = steps, Return = idx + 1, Repeats = repeats, Counters = counters, Shape = shape, Blocks = blocks });
                                if (timeTop && timeAt >= 0 && timeAt < tRuns.Length) tRuns[timeAt]++;   // its time is added up while the other macro plays
                                if (debugOn && Mine) debugLast = StepName(idx, frames.Count - 1) + ": playing the other macro, its steps come next";
                                steps = sub; n = sub.Length; repeats = new int[n]; counters = new int[n];
                                shape = ShapeOf(sub); blocks = new List<BFrame>(); curBlocks = blocks;
                                idx = 0;
                                if (++instant >= 50) { instant = 0; Thread.Sleep(5); }
                                continue;
                            }
                        }
                        else if (Logic.IsLogic(st.Kind))
                        {
                            Interlocked.Increment(ref clicks);
                            logicNext = RunLogic(steps, shape, idx, blocks, job, releaseHeld, pressHeld);
                            if (logicNext == LogicStop) { End(EndReason.MacroStop); break; }
                            if (logicNext != idx + 1) { if (++instant >= 50) { instant = 0; Thread.Sleep(5); } }
                            else instant = 0;
                        }
                        else if (st.Kind == StepKind.FindAny)
                        {
                            Interlocked.Increment(ref clicks);
                            int to = FindAnyPicture(st, job, releaseHeld, pressHeld);
                            instant = 0;
                            if (to > 0) jump = Math.Max(1, Math.Min(to, n)) - 1;
                        }
                        else if (st.Kind == StepKind.Repeat)
                        {
                            Interlocked.Increment(ref clicks);
                            if (idx > 0 && repeats[idx] < Math.Max(1, st.Count) - 1)
                            {
                                repeats[idx]++;
                                jump = Math.Max(1, Math.Min(st.Target, idx)) - 1;   // only backwards
                            }
                            else repeats[idx] = 0;
                        }
                        else if (st.Kind == StepKind.If)
                        {
                            Interlocked.Increment(ref clicks);
                            if (IfTrue(st, job)) jump = Math.Max(1, Math.Min(st.Target, n)) - 1;
                        }
                        else if (st.Kind == StepKind.Counter)
                        {
                            Interlocked.Increment(ref clicks);
                            counters[idx]++;
                            counterNow = counters[idx]; counterGoal = Math.Max(1, st.Count);
                            if (counters[idx] >= Math.Max(1, st.Count))
                            {
                                counters[idx] = 0;
                                if (st.Button == 0) { if (debugOn && Mine) debugLast = StepName(idx, frames.Count) + ": reached " + Math.Max(1, st.Count) + ", the run stops"; End(EndReason.Counter); break; }   // reached: stop the run
                                jump = Math.Max(1, Math.Min(st.Target, n)) - 1;                       // reached: go to a step
                            }
                        }
                        else if (st.Kind == StepKind.Wait && timeTop && !debugOn && LearnWait(steps, idx, job, hWaits, releaseHeld, pressHeld))
                        {
                            Interlocked.Increment(ref clicks);
                            instant = 0;
                        }
                        else
                        {
                            RunStep(st, job, held, releaseHeld, pressHeld);
                            Interlocked.Increment(ref clicks);   // counts steps done
                            instant = 0;
                        }
                    }
                    catch (Exception ex)
                    {
                        // one step went wrong: note it, skip it and carry on. Several in a row stop the run.
                        Log.Error(ex, "macro step " + (idx + 1) + " (" + st.Kind + ")");
                        int nowE = Environment.TickCount;
                        if (nowE - errSince > 5000) { errSince = nowE; errCount = 0; }
                        if (++errCount >= 5) { End(EndReason.Error); break; }
                        stepNote = "went wrong, skipped";
                        jump = -1;
                        stepFailed = true;
                        Thread.Sleep(50);
                    }
                    if (debugOn && Mine) debugLast = StepName(idx, frames.Count) + ": " + Outcome(st, jump, (runSw.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency, counters[idx]);
                    if (stepFailed && timeAt >= 0 && timeAt < hFails.Length) hFails[timeAt]++;
                    if (timeAt >= 0 && timeAt < tRuns.Length)
                    {
                        long dt = runSw.ElapsedTicks - t0;
                        if (timeTop) tRuns[timeAt]++;
                        tTotal[timeAt] += dt;
                        if (timeTop && dt > tMax[timeAt]) tMax[timeAt] = dt;
                    }
                    if (idleAny && IdleCut() && idleRestart()) continue;   // you came back during a When idle block's steps
                    if (stepFailed && shape.Any)
                    {
                        // a step inside a Try failed: go to its "If it fails" part
                        int f = TryFail(steps, shape, blocks, idx);
                        if (f >= 0) { jump = -1; logicNext = f; }
                    }
                    if (logicNext == LogicRestart) { blocks.Clear(); idx = n - 1; logicNext = -1; }
                    if (logicNext >= 0 && logicNext != idx + 1)
                    {
                        if (logicNext >= n) idx = n - 1;   // past the end: the round ends as usual (below)
                        else
                        {
                            idx = logicNext;
                            if (job.MacroGapMs > 0 && !Logic.IsLogic(st.Kind)) SleepI(Scaled(job, Vary(job.MacroGapMs)));
                            continue;
                        }
                    }
                    if (jump >= 0)
                    {
                        if (shape.Any) Prune(blocks, shape, jump);
                        idx = jump;
                        if (++instant >= 50) { instant = 0; Thread.Sleep(5); }
                        if (job.MacroGapMs > 0) SleepI(Scaled(job, Vary(job.MacroGapMs)));
                        continue;
                    }

                    idx++;
                    while (idx >= n && frames.Count > 0)
                    {
                        // the macro a "Run macro" step played is done: back to the step after it
                        var fr = frames.Pop();
                        steps = fr.Steps; n = steps.Length; repeats = fr.Repeats; counters = fr.Counters;
                        shape = fr.Shape; blocks = fr.Blocks; curBlocks = blocks;
                        idx = fr.Return;
                    }
                    if (idx >= n)
                    {
                        idx = 0;
                        blocks.Clear();   // a new round starts outside every block
                        if (roundSw.ElapsedMilliseconds < 10) Thread.Sleep(10);   // a macro of only empty waits must not spin
                        roundSw.Restart();
                        long r = Interlocked.Increment(ref rounds);
                        if (job.MaxRounds > 0 && r >= job.MaxRounds) { End(EndReason.Limit); break; }
                    }
                    if (job.MacroGapMs > 0 && !Logic.IsLogic(st.Kind)) SleepI(Scaled(job, Vary(job.MacroGapMs)));
                }
            }
            finally
            {
                ShareVars();
                if (Mine) lock (liveLock) { tape.Length = Math.Max(tape.Length, runSw.Elapsed.TotalMilliseconds); tape.StepCount = mainSteps.Length; }
                if (Mine && job.TimeSteps)
                {
                    double f = 1000.0 / Stopwatch.Frequency;
                    lastTiming = Enumerable.Range(0, mainSteps.Length).Where(i => tRuns[i] > 0)
                        .Select(i => new StepTiming { Index = i, Step = mainSteps[i], Runs = tRuns[i], TotalMs = tTotal[i] * f, MaxMs = tMax[i] * f }).ToArray();
                    lastHealth = new RunHealth { EndStep = current, Fails = hFails, Waits = hWaits.Values.OrderBy(w => w.Index).ToList() };
                }
                macroRelease = null;
                macroPress = null;
                foreach (int vk in held) Key(vk, true);
                if (stepFinder != null) { stepFinder.Dispose(); stepFinder = null; }
            }
        }

        static void RunStep(MacroStep st, ClickJob job, HashSet<int> held, Action releaseHeld, Action pressHeld)
        {
            if (st.NeedsKey && st.Vk <= 0) return;      // no key picked: skip
            if (st.NeedsSpot && !st.At) return;          // no spot picked: skip
            if (st.NeedsImage && string.IsNullOrEmpty(st.Text)) return;
            switch (st.Kind)
            {
                case StepKind.Press: KeyCombo(st.Vk, st.Mods, Vary(40)); break;
                case StepKind.Hold:
                {
                    int ms = st.Ms2 > st.Ms ? wrng.Next(st.Ms, st.Ms2 + 1) : st.Ms;   // random length, like Wait
                    KeyCombo(st.Vk, st.Mods, Math.Max(1, Scaled(job, Vary(ms))));
                    break;
                }
                case StepKind.Down:
                    ModKeys(st.Mods, false);
                    foreach (int m in ModVks(st.Mods)) held.Add(m);
                    Key(st.Vk, false);
                    held.Add(st.Vk);
                    break;
                case StepKind.Up:
                    Key(st.Vk, true);
                    held.Remove(st.Vk);
                    if (st.Mods != 0) { ModKeys(st.Mods, true); foreach (int m in ModVks(st.Mods)) held.Remove(m); }
                    break;
                case StepKind.Type:
                {
                    string typed = Vars.Fill(st.Text ?? "", GetVar);
                    TypeText(typed);
                    stepNote = "typed \"" + (typed.Length > 40 ? typed.Substring(0, 40) + "..." : typed) + "\"";
                    break;
                }
                case StepKind.SetVar: RunSet(st); break;
                case StepKind.ReadNumber: ReadNumber(st); break;
                case StepKind.WaitWindow: WaitWindow(st, releaseHeld, pressHeld); break;
                case StepKind.Screenshot: TakeScreenshot(st); break;
                case StepKind.Wait:
                {
                    int ms = st.Ms2 > st.Ms ? wrng.Next(st.Ms, st.Ms2 + 1) : st.Ms;
                    SleepI(Scaled(job, Vary(ms)), releaseHeld, pressHeld);
                    break;
                }
                case StepKind.WaitImage: WaitForImage(st, job, releaseHeld, pressHeld); break;
                case StepKind.Click:
                    if (st.At)
                    {
                        var spot = Follow(st.X, st.Y);
                        if (!string.IsNullOrEmpty(st.Text))
                        {
                            // a click recorded by meaning: click its button where it is now, else its spot
                            var at = FindClickPicture(st, job, spot);
                            if (at.HasValue) { spot = at.Value; foundAt = at.Value; stepNote = "found its button at " + spot.X + ", " + spot.Y; }
                            else stepNote = "didn't see its button, clicked its spot";
                        }
                        var p = Jitter(spot);
                        if (!CursorAt(p.X, p.Y))
                        {
                            EnsureActive(p);
                            GlideTo(p.X, p.Y);
                            Thread.Sleep(45);
                        }
                    }
                    PressN(st.Button, job.Double, st.Ms > 0 ? Scaled(job, Vary(st.Ms)) : job.HoldClickMs > 0 ? job.HoldClickMs : Vary(40));
                    break;
                case StepKind.Move:
                {
                    var p = Jitter(Follow(st.X, st.Y));
                    GlideTo(p.X, p.Y);
                    Thread.Sleep(15);
                    break;
                }
                case StepKind.Scroll:
                    for (int t = 0; t < Math.Max(1, st.Count) && running; t++)
                    {
                        PauseGate();   // a pause holds the remaining ticks instead of dropping them
                        if (!running) break;
                        SendWheel(st.Button == 1 ? 120 : -120);
                        SleepI(Math.Max(10, Vary(35)));
                    }
                    break;
                case StepKind.Drag: Drag(st, job); break;
                case StepKind.WaitColor: WaitForColor(st); break;
            }
        }

        /// <summary>Press at the start, glide to the end, release. The button is always released.</summary>
        static int Scaled(ClickJob job, int ms)
        {
            double sp = job.MacroSpeed > 0.05 ? job.MacroSpeed : 1;
            return (int)Math.Round(ms / sp);
        }

        /// <summary>Around a click's spot: this far left and right, and up and down, its button is looked for.</summary>
        public const int ClickLookW = 300, ClickLookH = 250;

        /// <summary>
        /// A Click step with a picture (recorded by meaning): where its button is now, looked for around its spot for
        /// up to 0.3 s. The copy closest to the spot wins. Null: not seen (the step then clicks its spot).
        /// </summary>
        static Point? FindClickPicture(MacroStep st, ClickJob job, Point spot)
        {
            Template t;
            if (stepFinder == null || job.StepImages == null || !job.StepImages.TryGetValue(st.Text ?? "", out t) || t.IsColor) return null;
            var area = Rectangle.Intersect(new Rectangle(spot.X - ClickLookW, spot.Y - ClickLookH, ClickLookW * 2, ClickLookH * 2), System.Windows.Forms.SystemInformation.VirtualScreen);
            if (area.Width < t.W || area.Height < t.H) return null;
            var sw = Stopwatch.StartNew();
            while (running)
            {
                Point c; Template which;
                bool ok;
                try { ok = stepFinder.Find(new[] { t }, area, job.MatchLevel, Exclude, out c, out which); }
                catch { ok = false; c = Point.Empty; }
                if (ok)
                {
                    NoteFind(stepFinder, t, job.MatchLevel);
                    try
                    {
                        var all = stepFinder.FindAllInLast(t, area, job.MatchLevel, Exclude, Rectangle.Empty);
                        foreach (var q in all)
                            if ((q.X - spot.X) * (long)(q.X - spot.X) + (q.Y - spot.Y) * (long)(q.Y - spot.Y) < (c.X - spot.X) * (long)(c.X - spot.X) + (c.Y - spot.Y) * (long)(c.Y - spot.Y)) c = q;
                    }
                    catch { }
                    return c;
                }
                if (sw.ElapsedMilliseconds >= 300) break;
                SleepI(60);
            }
            return null;
        }

        /// <summary>Is the step's picture on screen right now? Gives where its center is.</summary>
        static bool ImageOnScreen(MacroStep st, ClickJob job, out Point center)
        {
            center = Point.Empty;
            Template t;
            if (stepFinder == null || job.StepImages == null || !job.StepImages.TryGetValue(st.Text ?? "", out t)) return false;
            Template which;
            bool ok;
            try { ok = stepFinder.Find(new[] { t }, job.StepArea, job.MatchLevel, Exclude, out center, out which); }
            catch { return false; }
            if (ok) NoteFind(stepFinder, t, job.MatchLevel);
            return ok;
        }

        static bool IfTrue(MacroStep st, ClickJob job)
        {
            if (st.IsMathIf) return MathTrue(st);
            if (st.NeedsImage)
            {
                if (string.IsNullOrEmpty(st.Text)) return false;
                Point c;
                bool vis = ImageOnScreen(st, job, out c);
                return st.Button == 0 ? vis : !vis;
            }
            if (!st.At) return false;
            var fp = Follow(st.X, st.Y);
            int px = ReadPixel(fp.X, fp.Y);
            bool same = ColorNear(px, st.Color, 36);
            return st.Button == 2 ? same : (px >= 0 && !same);
        }

        /// <summary>Waits until the picture appears (and clicks it, if set) or disappears. Optional time limit.</summary>
        static void WaitForImage(MacroStep st, ClickJob job, Action releaseHeld, Action pressHeld)
        {
            var sw = Stopwatch.StartNew();
            while (running && !TimeUp() && !IdleCut())
            {
                if (PauseGate(releaseHeld, pressHeld)) sw.Restart();
                if (!running) return;
                Point c;
                bool vis = ImageOnScreen(st, job, out c);
                if (st.Button == 0 ? vis : !vis)
                {
                    if (vis) foundAt = c;
                    stepNote = vis ? "found it at " + c.X + ", " + c.Y : "it's gone";
                    if (vis && st.Count == 1)
                    {
                        var p = Jitter(c);
                        EnsureActive(p);
                        GlideTo(p.X, p.Y);
                        Thread.Sleep(70);
                        PressN(0, job.Double, Math.Max(50, Vary(50)));
                        Thread.Sleep(40);
                        stepNote += ", clicked it";
                    }
                    return;
                }
                if (st.Ms > 0 && sw.ElapsedMilliseconds >= st.Ms)
                {
                    stepNote = "gave up, the time limit passed";
                    if (st.Button == 0 && SaveMiss(stepFinder, st.Text, job.StepArea)) stepNote += " (saved what it saw)";
                    stepFailed = true;
                    return;
                }
                SleepI(40);
            }
        }

        /// <summary>
        /// Find any: waits until one of the step's pictures is on screen (clicks it, if set) and gives the step
        /// that picture goes to (0 = carry on). Gives 0 when the time limit passes or the run stops.
        /// </summary>
        static int FindAnyPicture(MacroStep st, ClickJob job, Action releaseHeld, Action pressHeld)
        {
            var branches = st.Branches();
            var list = new List<Template>();
            Template t;
            foreach (var b in branches)
                if (job.StepImages != null && job.StepImages.TryGetValue(b.Name, out t) && !list.Contains(t)) list.Add(t);
            if (list.Count == 0 || stepFinder == null) return 0;
            var sw = Stopwatch.StartNew();
            while (running && !TimeUp() && !IdleCut())
            {
                if (PauseGate(releaseHeld, pressHeld)) sw.Restart();
                if (!running) return 0;
                Point c; Template which = null;
                bool found;
                try { found = stepFinder.Find(list, job.StepArea, job.MatchLevel, Exclude, out c, out which); }
                catch { found = false; c = Point.Empty; }
                if (found && which != null)
                {
                    NoteFind(stepFinder, which, job.MatchLevel);
                    Interlocked.Increment(ref finds);
                    if (st.Count == 1)
                    {
                        var p = Jitter(c);
                        EnsureActive(p);
                        GlideTo(p.X, p.Y);
                        Thread.Sleep(70);
                        PressN(0, job.Double, Math.Max(50, Vary(50)));
                        Thread.Sleep(40);
                    }
                    foundAt = c;
                    var hit = branches.FirstOrDefault(b => b.Name == which.Name);
                    stepNote = "found \"" + which.Name + "\"" + (st.Count == 1 ? " and clicked it" : "");
                    return hit != null ? hit.Target : 0;
                }
                if (st.Ms > 0 && sw.ElapsedMilliseconds >= st.Ms)
                {
                    stepNote = "gave up, the time limit passed";
                    if (SaveMiss(stepFinder, string.Join(", ", list.Select(x => x.Name)), job.StepArea)) stepNote += " (saved what it saw)";
                    stepFailed = true;
                    return 0;
                }
                SleepI(40);
            }
            return 0;
        }

        static void Drag(MacroStep st, ClickJob job)
        {
            var a = Jitter(Follow(st.X, st.Y));
            var b = Jitter(Follow(st.X2, st.Y2));
            EnsureActive(a);
            GlideTo(a.X, a.Y);
            Thread.Sleep(50);
            uint down, up;
            Buttons(st.Button, out down, out up);
            SendMouse(down, 0, 0);
            try
            {
                Thread.Sleep(40);
                int dur = Math.Max(80, st.Ms > 0 ? Scaled(job, Vary(st.Ms)) : 300);
                int moves = Math.Max(6, dur / 15);
                int lx = a.X, ly = a.Y;
                for (int i = 1; i <= moves && running; i++)
                {
                    // paused mid-drag: let go of the button, then pick the drag up again where it stopped
                    PauseGate(() => SendMouse(up, 0, 0), () => { MoveReal(lx, ly); Thread.Sleep(40); SendMouse(down, 0, 0); Thread.Sleep(40); });
                    if (!running) break;
                    double f = (double)i / moves;
                    f = f * f * (3 - 2 * f);   // ease in and out
                    lx = (int)Math.Round(a.X + (b.X - a.X) * f);
                    ly = (int)Math.Round(a.Y + (b.Y - a.Y) * f);
                    MoveReal(lx, ly);
                    Thread.Sleep(Math.Max(1, dur / moves));
                }
                Thread.Sleep(40);
            }
            finally { SendMouse(up, 0, 0); }
        }

        /// <summary>Window step: waits until a window is open (with an optional time limit) and/or brings it to the front.</summary>
        static void WaitWindow(MacroStep st, Action releaseHeld, Action pressHeld)
        {
            string name = (st.Text ?? "").Trim();
            if (name.Length == 0) return;
            var sw = Stopwatch.StartNew();
            while (running && !TimeUp() && !IdleCut())
            {
                if (PauseGate(releaseHeld, pressHeld)) sw.Restart();
                if (!running) return;
                IntPtr h = WinFind.Find(name);
                if (h != IntPtr.Zero)
                {
                    stepNote = "\"" + name + "\" is open";
                    if (st.Button >= 1)
                    {
                        WinFind.Restore(h);
                        failedRoot = IntPtr.Zero;   // asked for on purpose: try even if Windows said no before
                        ActivateRoot(h, GetForegroundWindow());
                        stepNote += GetForegroundWindow() == h ? ", brought it to the front" : ", but Windows didn't let it come to the front";
                    }
                    return;
                }
                if (st.Button == 2) { stepNote = "\"" + name + "\" isn't open, carried on"; return; }
                if (st.Ms > 0 && sw.ElapsedMilliseconds >= st.Ms) { stepNote = "\"" + name + "\" didn't open in time, gave up"; stepFailed = true; return; }
                SleepI(150);
            }
        }

        /// <summary>Waits until a screen pixel becomes a color, or changes away from it (with an optional time limit).</summary>
        static void WaitForColor(MacroStep st)
        {
            var sw = Stopwatch.StartNew();
            while (running && !TimeUp() && !IdleCut())
            {
                if (PauseGate()) sw.Restart();
                var fp = Follow(st.X, st.Y);
                int c = ReadPixel(fp.X, fp.Y);
                bool same = ColorNear(c, st.Color, 36);
                if (c >= 0 && (st.Button == 0 ? same : !same)) { stepNote = st.Button == 0 ? "the color matched" : "the color changed"; return; }
                if (st.Ms > 0 && sw.ElapsedMilliseconds >= st.Ms) { stepNote = "gave up, the time limit passed"; stepFailed = true; return; }
                Thread.Sleep(15);
            }
        }

        /// <summary>While paused: run <paramref name="before"/>, wait, then <paramref name="after"/>. True if it paused.</summary>
        static bool PauseGate(Action before = null, Action after = null)
        {
            if (!running || !Held()) return false;
            if (before != null) before();
            if (macroRelease != null && !ReferenceEquals(before, macroRelease)) macroRelease();   // keys held by "Key down" steps
            runSw.Stop();
            int t0 = Environment.TickCount;
            while (running && Held())
            {
                if (GameClosedHit() || FailsafeHit()) break;   // the game was closed, or the emergency corner used, while paused
                if (hasStopAt && Environment.TickCount - stopAtEnd >= 0) break;   // "Stop at" time came while paused
                Thread.Sleep(20);
            }
            awayNow = false;
            if (hasRunFor) { runForEnd += Environment.TickCount - t0; UpdateDeadline(); }   // "Run for" counts active time only
            if (running)
            {
                runSw.Start();
                if (macroPress != null && !ReferenceEquals(after, macroPress)) macroPress();
                if (after != null) after();
            }
            return true;
        }

        /// <summary>The run ends at whichever comes first: "Run for" (moved later by pauses) or "Stop at" (fixed).</summary>
        static void UpdateDeadline()
        {
            hasDeadline = hasRunFor || hasStopAt;
            if (hasRunFor && hasStopAt) deadline = runForEnd - stopAtEnd < 0 ? runForEnd : stopAtEnd;
            else deadline = hasRunFor ? runForEnd : stopAtEnd;
            if (Mine) { pubHasDeadline = hasDeadline; pubDeadline = deadline; }
        }

        /// <summary>Sleep that wakes up early when stopped or when the timer ends, and doesn't count paused time.</summary>
        static void SleepI(int ms, Action beforePause = null, Action afterPause = null)
        {
            int left = ms;
            var t = Stopwatch.StartNew();
            while (left > 0 && running)
            {
                if (FailsafeHit() || GameClosedHit() || FrozenHit() || (hasDeadline && Environment.TickCount - deadline >= 0) || IdleCut()) return;
                if (Held()) { PauseGate(beforePause, afterPause); t.Restart(); continue; }
                Thread.Sleep(Math.Min(left, 25));
                left -= (int)t.ElapsedMilliseconds;
                t.Restart();
            }
        }

        static readonly int[] ExtendedVks = { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0x90, 0xA3, 0xA5 };

        /// <summary>One key down or up, sent by scan code (what games read), marked as Autoclicker's own.</summary>
        static void Key(int vk, bool up)
        {
            if (vk == 0x05 || vk == 0x06)
            {
                // Mouse 4 / Mouse 5 (side buttons): a mouse event, not a key
                var m = new INPUT[1];
                m[0].type = 0;
                m[0].mi.dwFlags = up ? 0x0100u : 0x0080u;           // XUP / XDOWN
                m[0].mi.mouseData = vk == 0x05 ? 1u : 2u;           // XBUTTON1 / XBUTTON2
                m[0].mi.dwExtraInfo = KeyHook.OwnMarker;
                SendInput(1, m, Marshal.SizeOf(typeof(INPUT)));
                return;
            }
            var k = new INPUTK[1];
            k[0].type = 1;
            k[0].ki.dwExtraInfo = KeyHook.OwnMarker;
            uint sc = MapVirtualKey((uint)vk, 4 /* MAPVK_VK_TO_VSC_EX */);
            bool ext = (sc & 0xFF00) == 0xE000 || Array.IndexOf(ExtendedVks, vk) >= 0;
            uint flags = ext ? 0x0001u : 0u;
            if ((sc & 0xFF) != 0)
            {
                k[0].ki.wScan = (ushort)(sc & 0xFF);
                k[0].ki.wVk = (ushort)vk;
                flags |= 0x0008; // KEYEVENTF_SCANCODE
            }
            else k[0].ki.wVk = (ushort)vk;
            if (up) flags |= 0x0002;
            k[0].ki.dwFlags = flags;
            SendInputK(1, k, Marshal.SizeOf(typeof(INPUTK)));
        }

        static int[] ModVks(int mods)
        {
            var l = new List<int>();
            if ((mods & 1) != 0) l.Add(0xA2);   // left Ctrl
            if ((mods & 2) != 0) l.Add(0xA0);   // left Shift
            if ((mods & 4) != 0) l.Add(0xA4);   // left Alt
            if ((mods & 8) != 0) l.Add(0x5B);   // Windows
            return l.ToArray();
        }

        static void ModKeys(int mods, bool up)
        {
            var l = ModVks(mods);
            if (up) Array.Reverse(l);
            foreach (int vk in l) Key(vk, up);
        }

        /// <summary>Press a key (with Ctrl/Shift/Alt/Win if set) and hold it. Always releases everything.</summary>
        static void KeyCombo(int vk, int mods, int holdMs)
        {
            ModKeys(mods, false);
            if (mods != 0) Thread.Sleep(15);
            Pace();
            Key(vk, false);
            try { SleepI(holdMs, () => { Key(vk, true); if (mods != 0) ModKeys(mods, true); }, () => { if (mods != 0) ModKeys(mods, false); Key(vk, false); }); }
            finally
            {
                Key(vk, true);
                if (mods != 0) { Thread.Sleep(10); ModKeys(mods, true); }
            }
        }

        static void TypeText(string text)
        {
            foreach (char ch in text)
            {
                PauseGate();   // stop typing while paused, carry on where it left off
                if (!running || IdleCut()) return;
                if (ch == '\r') continue;
                if (ch == '\n') { KeyCombo(0x0D, 0, 30); }
                else
                {
                    var k = new INPUTK[2];
                    k[0].type = 1; k[0].ki.wScan = ch; k[0].ki.dwFlags = 0x0004; k[0].ki.dwExtraInfo = KeyHook.OwnMarker;
                    k[1].type = 1; k[1].ki.wScan = ch; k[1].ki.dwFlags = 0x0004 | 0x0002; k[1].ki.dwExtraInfo = KeyHook.OwnMarker;
                    SendInputK(2, k, Marshal.SizeOf(typeof(INPUTK)));
                }
                Thread.Sleep(Math.Max(5, Vary(15)));
            }
        }

        /// <summary>If Autoclicker is the active window, switch back to the given window (e.g. your game) first.</summary>
        static void FocusIfOurs(IntPtr target)
        {
            if (bgHwnd != IntPtr.Zero) return;
            try
            {
                uint pid;
                IntPtr fg = GetForegroundWindow();
                GetWindowThreadProcessId(fg, out pid);
                if (fg != IntPtr.Zero && pid != myPid) return;
                ActivateRoot(target, fg);
            }
            catch { }
        }

        // ---------------- timers & humanize ----------------

        /// <summary>True once "Run for" / "Stop at" time is reached (also records why we stopped).</summary>
        /// <summary>The user pushed the mouse into the corner: stop everything (checked by every loop and wait).</summary>
        static bool FailsafeHit()
        {
            var j = cur;
            if (j == null || !j.Failsafe) return false;
            Point p;
            if (!GetCursorPosRaw(out p)) return false;   // your real mouse, also when clicks go to a window in the background
            if (Math.Abs(p.X - j.FailsafeCorner.X) > 2 || Math.Abs(p.Y - j.FailsafeCorner.Y) > 2) return false;
            End(EndReason.Failsafe);
            running = false;
            return true;
        }

        static bool TimeUp()
        {
            if (FailsafeHit()) return true;
            if (GameClosedHit()) return true;
            if (FrozenHit()) return true;
            if (!hasDeadline || Environment.TickCount - deadline < 0) return false;
            End(EndReason.Timer);
            return true;
        }

        /// <summary>The time between two clicks: the set interval, or a random one in the set range.</summary>
        static double Gap(ClickJob job, double interval)
        {
            if (job.IntervalMaxMs <= interval || rng == null) return interval;
            return interval + rng.NextDouble() * (job.IntervalMaxMs - interval);
        }

        /// <summary>Humanize: vary a duration by +/- JitterPct.</summary>
        static int Vary(double ms)
        {
            var j = cur;
            if (j == null || j.JitterPct <= 0 || ms <= 0 || rng == null) return (int)Math.Round(ms);
            double f = 1 + (rng.NextDouble() * 2 - 1) * j.JitterPct / 100.0;
            return (int)Math.Max(0, Math.Round(ms * f));
        }

        /// <summary>Humanize: a random point within JitterPx of the target.</summary>
        static Point Jitter(Point p)
        {
            var j = cur;
            if (j == null || j.JitterPx <= 0 || rng == null) return p;
            double a = rng.NextDouble() * Math.PI * 2, r = Math.Sqrt(rng.NextDouble()) * j.JitterPx;
            return new Point(p.X + (int)Math.Round(Math.Cos(a) * r), p.Y + (int)Math.Round(Math.Sin(a) * r));
        }

        // ---------------- low-level input ----------------

        // ---- Beta: in the background. Clicks, moves, wheel and keys become window messages to the linked game
        // window, so your real mouse and keyboard stay free. Many games read the mouse directly and ignore these.

        [ThreadStatic] static IntPtr bgHwnd;
        [ThreadStatic] static Point bgPos;       // where the run's "mouse" is (screen pixels)
        [ThreadStatic] static int bgButtons;     // MK_ flags of the buttons it holds down
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref Point p);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, Point p, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO { public int cbSize; public uint flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public int l, t, r, b; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);

        /// <summary>Clicks and keys go to this window (Zero: the real mouse and keyboard, as usual).</summary>
        static void BgStart(IntPtr h)
        {
            bgHwnd = h != IntPtr.Zero && IsWindow(h) ? h : IntPtr.Zero;
            bgButtons = 0;
            if (!GetCursorPosRaw(out bgPos)) bgPos = Point.Empty;
            ImageFinder.BgWindow = bgHwnd;
            if (bgHwnd != IntPtr.Zero) Log.Info("Clicking in the background (Beta): input goes to the game window, the mouse stays free");
        }

        /// <summary>
        /// Beta "Test": clicks once at <paramref name="p"/> in the window with window messages, and watches the window
        /// around that spot. 0 it changed after the click, 1 no change, 2 it keeps changing by itself (can't tell),
        /// 3 the window can't be seen. Takes about 2 seconds: call it off the window's thread.
        /// </summary>
        public static int BgTestClick(IntPtr hwnd, Point p)
        {
            if (IsRunning) return 3;
            BgStart(hwnd);
            var shots = new List<Bitmap>();
            try
            {
                if (bgHwnd == IntPtr.Zero) return 3;
                var area = new Rectangle(p.X - 120, p.Y - 120, 240, 240);
                Func<Bitmap> shot = () =>
                {
                    var b = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    using (var g = Graphics.FromImage(b)) ImageFinder.Grab(g, area);
                    shots.Add(b);
                    return b;
                };
                var before = shot();
                Thread.Sleep(500);
                if (Changed(before, shot()) > TestMoved) return 2;   // animated here: a change wouldn't mean anything
                BgMoveTo(p.X, p.Y);
                Thread.Sleep(40);
                BgButton(0x0201, 0x0001, true, 0);
                Thread.Sleep(60);
                BgButton(0x0202, 0x0001, false, 0);
                double most = 0;
                foreach (int ms in new[] { 150, 250, 500 })
                {
                    Thread.Sleep(ms);
                    most = Math.Max(most, Changed(before, shot()));
                }
                return most > TestMoved ? 0 : 1;
            }
            catch (Exception ex) { Log.Error(ex, "background click test"); return 3; }
            finally
            {
                BgStop();
                foreach (var b in shots) b.Dispose();
            }
        }

        /// <summary>Part of the pixels that must change for the test to count it as a change.</summary>
        const double TestMoved = 0.004;

        /// <summary>The part of the pixels (0 to 1) that clearly differ between two pictures of the same size.</summary>
        static unsafe double Changed(Bitmap a, Bitmap b)
        {
            var r = new Rectangle(0, 0, a.Width, a.Height);
            var da = a.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            var db = b.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                int n = 0;
                for (int y = 0; y < a.Height; y++)
                {
                    int* pa = (int*)((byte*)da.Scan0 + y * da.Stride), pb = (int*)((byte*)db.Scan0 + y * db.Stride);
                    for (int x = 0; x < a.Width; x++)
                    {
                        int u = pa[x], v = pb[x];
                        if (Math.Abs((u & 0xFF) - (v & 0xFF)) > 24 || Math.Abs(((u >> 8) & 0xFF) - ((v >> 8) & 0xFF)) > 24 || Math.Abs(((u >> 16) & 0xFF) - ((v >> 16) & 0xFF)) > 24) n++;
                    }
                }
                return n / (double)(a.Width * a.Height);
            }
            finally { a.UnlockBits(da); b.UnlockBits(db); }
        }

        static void BgStop()
        {
            if (bgHwnd == IntPtr.Zero) return;
            // let go of any button still held
            foreach (var b in new[] { 1, 2, 0x10 }) if ((bgButtons & b) != 0) BgButton(b == 1 ? 0x202u : b == 2 ? 0x205u : 0x208u, b, false, 0);
            bgHwnd = IntPtr.Zero;
            ImageFinder.BgWindow = IntPtr.Zero;
        }

        /// <summary>The deepest visible child of the game window under a screen point, and the point in its own pixels.</summary>
        static IntPtr BgTarget(Point screen, out Point local)
        {
            IntPtr h = bgHwnd;
            for (int i = 0; i < 8; i++)
            {
                var c = screen;
                ScreenToClient(h, ref c);
                IntPtr ch = ChildWindowFromPointEx(h, c, 1 | 2 | 4 /* skip invisible, disabled, transparent */);
                if (ch == IntPtr.Zero || ch == h) break;
                h = ch;
            }
            local = screen;
            ScreenToClient(h, ref local);
            return h;
        }

        static IntPtr XY(int x, int y) { return (IntPtr)((y & 0xFFFF) << 16 | (x & 0xFFFF)); }

        static void BgButton(uint msg, int mk, bool down, int xData)
        {
            if (down) bgButtons |= mk; else bgButtons &= ~mk;
            Point l;
            var h = BgTarget(bgPos, out l);
            int w = bgButtons | (xData << 16);
            PostMessage(h, msg, (IntPtr)w, XY(l.X, l.Y));
        }

        static void BgMoveTo(int x, int y)
        {
            bgPos = new Point(x, y);
            Point l;
            var h = BgTarget(bgPos, out l);
            PostMessage(h, 0x0200 /* WM_MOUSEMOVE */, (IntPtr)bgButtons, XY(l.X, l.Y));
        }

        static void BgMouse(MOUSEINPUT mi)
        {
            uint f = mi.dwFlags;
            if ((f & 0x0001) != 0 && (f & 0x8000) != 0)
            {
                // an absolute move: normalized 0..65535 over the whole desktop
                int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);
                int vw = Math.Max(2, GetSystemMetrics(78)), vh = Math.Max(2, GetSystemMetrics(79));
                BgMoveTo(vx + (int)Math.Round(mi.dx * (vw - 1) / 65535.0), vy + (int)Math.Round(mi.dy * (vh - 1) / 65535.0));
            }
            if ((f & 0x0002) != 0) BgButton(0x0201, 0x0001, true, 0);    // left down
            if ((f & 0x0004) != 0) BgButton(0x0202, 0x0001, false, 0);   // left up
            if ((f & 0x0008) != 0) BgButton(0x0204, 0x0002, true, 0);    // right down
            if ((f & 0x0010) != 0) BgButton(0x0205, 0x0002, false, 0);
            if ((f & 0x0020) != 0) BgButton(0x0207, 0x0010, true, 0);    // middle down
            if ((f & 0x0040) != 0) BgButton(0x0208, 0x0010, false, 0);
            if ((f & 0x0080) != 0) BgButton(0x020B, mi.mouseData == 1 ? 0x20 : 0x40, true, (int)mi.mouseData);    // side buttons
            if ((f & 0x0100) != 0) BgButton(0x020C, mi.mouseData == 1 ? 0x20 : 0x40, false, (int)mi.mouseData);
            if ((f & 0x0800) != 0)
            {
                Point l;
                var h = BgTarget(bgPos, out l);
                PostMessage(h, 0x020A /* WM_MOUSEWHEEL */, (IntPtr)((int)(short)mi.mouseData << 16 | bgButtons), XY(bgPos.X, bgPos.Y));   // wheel: screen pixels
            }
        }

        static void BgKey(KEYBDINPUT ki)
        {
            uint pid;
            uint th = GetWindowThreadProcessId(bgHwnd, out pid);
            var gi = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            IntPtr h = th != 0 && GetGUIThreadInfo(th, ref gi) && gi.hwndFocus != IntPtr.Zero ? gi.hwndFocus : bgHwnd;
            bool up = (ki.dwFlags & 0x0002) != 0;
            if ((ki.dwFlags & 0x0004) != 0)   // a typed character
            {
                if (!up) PostMessage(h, 0x0102 /* WM_CHAR */, (IntPtr)ki.wScan, (IntPtr)1);
                return;
            }
            int vk = ki.wVk;
            uint sc = ki.wScan != 0 ? ki.wScan : MapVirtualKey((uint)vk, 0) & 0xFF;
            bool ext = (ki.dwFlags & 0x0001) != 0;
            long l = 1 | (sc << 16) | (ext ? 1L << 24 : 0) | (up ? (1L << 30) | (1L << 31) : 0);
            bool alt = vk == 0x12 || vk == 0xA4 || vk == 0xA5;
            PostMessage(h, alt ? (up ? 0x0105u : 0x0104u) : (up ? 0x0101u : 0x0100u), (IntPtr)vk, (IntPtr)unchecked((int)l));
        }

        static bool GetCursorPos(out Point p)
        {
            if (bgHwnd != IntPtr.Zero) { p = bgPos; return true; }
            return GetCursorPosRaw(out p);
        }

        static bool SetCursorPos(int x, int y)
        {
            if (bgHwnd != IntPtr.Zero) { if (bgPos.X != x || bgPos.Y != y) BgMoveTo(x, y); return true; }
            return SetCursorPosRaw(x, y);
        }

        static uint SendInput(uint n, INPUT[] inputs, int size)
        {
            if (bgHwnd == IntPtr.Zero) return SendInputRaw(n, inputs, size);
            for (int i = 0; i < n && i < inputs.Length; i++)
            {
                var mi = inputs[i].mi;
                if ((mi.dwFlags & 0x8001) == 0x0001 && mi.dwFlags == 0x0001) continue;   // a tiny relative wiggle: nothing to do in the background
                BgMouse(mi);
            }
            return n;
        }

        static uint SendInputK(uint n, INPUTK[] inputs, int size)
        {
            if (bgHwnd == IntPtr.Zero) return SendInputKRaw(n, inputs, size);
            for (int i = 0; i < n && i < inputs.Length; i++) BgKey(inputs[i].ki);
            return n;
        }

        static bool CursorAt(int x, int y)
        {
            Point c;
            return GetCursorPos(out c) && c.X == x && c.Y == y;
        }

        static void SendMouse(uint flags, int dx, int dy)
        {
            var inp = new INPUT[1];
            inp[0].type = 0;
            inp[0].mi.dwFlags = flags;
            inp[0].mi.dx = dx;
            inp[0].mi.dy = dy;
            inp[0].mi.dwExtraInfo = KeyHook.OwnMarker;
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        static void SendWheel(int delta)
        {
            var inp = new INPUT[1];
            inp[0].type = 0;
            inp[0].mi.dwFlags = 0x0800;   // MOUSEEVENTF_WHEEL
            inp[0].mi.mouseData = unchecked((uint)delta);
            inp[0].mi.dwExtraInfo = KeyHook.OwnMarker;
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>Screen pixel as 0xRRGGBB, or -1 if it can't be read.</summary>
        public static int ReadPixel(int x, int y)
        {
            if (bgHwnd != IntPtr.Zero)
            {
                // in the background: the color in the game window, even when it is covered
                try
                {
                    using (var bmp = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                    {
                        using (var g = Graphics.FromImage(bmp)) ImageFinder.Grab(g, new Rectangle(x, y, 1, 1));
                        return bmp.GetPixel(0, 0).ToArgb() & 0xFFFFFF;
                    }
                }
                catch { return -1; }
            }
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                uint c = GetPixel(dc, x, y);
                if (c == 0xFFFFFFFF) return -1;
                return (int)(((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF));
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        public static bool ColorNear(int a, int b, int tol)
        {
            if (a < 0 || b < 0) return false;
            return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tol
                && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tol
                && Math.Abs((a & 255) - (b & 255)) <= tol;
        }

        // ---- spots follow the game window while it runs

        [ThreadStatic] static IntPtr followHwnd;
        [ThreadStatic] static Rectangle followFrom, followNow;
        [ThreadStatic] static int followTick;

        /// <summary>
        /// A saved spot, moved with the linked game window if it moved or changed size since the run started
        /// (Click tab > Game window). Reads the window's place at most 5 times a second.
        /// </summary>
        static Point Follow(int x, int y)
        {
            if (followHwnd == IntPtr.Zero || followFrom.Width <= 0 || followFrom.Height <= 0) return new Point(x, y);
            int now = Environment.TickCount;
            if (now - followTick > 200 || followTick == 0)
            {
                followTick = now;
                try
                {
                    RECTC r;
                    var p = new Point(0, 0);
                    if (!IsIconic(followHwnd) && GetClientRect(followHwnd, out r) && ClientToScreen(followHwnd, ref p) && r.R - r.L > 8 && r.B - r.T > 8)
                        followNow = new Rectangle(p.X, p.Y, r.R - r.L, r.B - r.T);
                }
                catch { }
            }
            if (followNow == followFrom || followNow.Width <= 0) return new Point(x, y);
            return new Point(followNow.X + (int)Math.Round((x - followFrom.X) * (double)followNow.Width / followFrom.Width),
                             followNow.Y + (int)Math.Round((y - followFrom.Y) * (double)followNow.Height / followFrom.Height));
        }

        static Rectangle FollowArea(Rectangle r)
        {
            if (followHwnd == IntPtr.Zero) return r;
            var a = Follow(r.Left, r.Top);
            var b = Follow(r.Right, r.Bottom);
            return Rectangle.FromLTRB(a.X, a.Y, Math.Max(a.X + 1, b.X), Math.Max(a.Y + 1, b.Y));
        }

        // ---- human-like mouse paths

        static readonly double[] GlideBaseMs = { 0, 45, 90, 170 }, GlideBitMs = { 0, 22, 45, 80 };

        /// <summary>
        /// Moves the mouse to (x, y) like a hand would: along a gentle curve, fast in the middle and slow at both ends.
        /// Far spots take longer than near ones (Fitts's law: time = a + b * log2(distance / size + 1)), with a bit of
        /// randomness so no two moves look the same. With Glide off (or a tiny distance) it jumps straight there.
        /// </summary>
        static void GlideTo(int x, int y)
        {
            var j = cur;
            int g = j == null ? 0 : Math.Max(0, Math.Min(3, j.Glide));
            Point from;
            if (g == 0 || !GetCursorPos(out from)) { MoveReal(x, y); return; }
            double dx = x - from.X, dy = y - from.Y, dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 6) { MoveReal(x, y); return; }
            var r = rng ?? new Random();
            double ms = (GlideBaseMs[g] + GlideBitMs[g] * Math.Log(dist / 10.0 + 1, 2)) * (0.85 + r.NextDouble() * 0.3);
            ms = Math.Min(1500, ms);
            // one control point a little to the side of the straight line: a soft bow, either way
            double bend = (r.NextDouble() * 2 - 1) * Math.Min(dist * 0.2, 140);
            double nx = -dy / dist, ny = dx / dist, along = 0.3 + r.NextDouble() * 0.4;
            double cx = from.X + dx * along + nx * bend, cy = from.Y + dy * along + ny * bend;
            int n = Math.Max(4, (int)(ms / 8));
            var sw = Stopwatch.StartNew();
            const uint MOVE = 0x0001, ABSOLUTE = 0x8000, VIRTUALDESK = 0x4000;
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);
            int vw = Math.Max(2, GetSystemMetrics(78)), vh = Math.Max(2, GetSystemMetrics(79));
            for (int i = 1; i < n && running; i++)
            {
                double t = (double)i / n;
                t = t * t * t * (10 - 15 * t + 6 * t * t);   // minimum-jerk easing: how people move
                double u = 1 - t;
                double px = u * u * from.X + 2 * u * t * cx + t * t * x, py = u * u * from.Y + 2 * u * t * cy + t * t * y;
                lastEngineMove = Environment.TickCount;
                SendMouse(MOVE | ABSOLUTE | VIRTUALDESK, (int)Math.Round((px - vx) * 65535.0 / (vw - 1)), (int)Math.Round((py - vy) * 65535.0 / (vh - 1)));
                double due = ms * i / n - sw.Elapsed.TotalMilliseconds;
                if (due > 1) Thread.Sleep((int)due);
            }
            MoveReal(x, y);
        }

        /// <summary>
        /// Moves the cursor with real input events (games like Roblox ignore SetCursorPos alone),
        /// then pins it to the exact pixel.
        /// </summary>
        static void MoveReal(int x, int y)
        {
            const uint MOVE = 0x0001, ABSOLUTE = 0x8000, VIRTUALDESK = 0x4000;
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);
            int vw = Math.Max(2, GetSystemMetrics(78)), vh = Math.Max(2, GetSystemMetrics(79));
            int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
            int ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
            lastEngineMove = Environment.TickCount;
            SendMouse(MOVE | ABSOLUTE | VIRTUALDESK, nx, ny);
            SendMouse(MOVE, 1, 0);   // tiny real wiggle so the game updates "what's under the mouse"
            SendMouse(MOVE, -1, 0);
            SetCursorPos(x, y);      // exact final position
            lastEngineMove = Environment.TickCount;
        }

        /// <summary>If the window under the point isn't the active window, activate it (so the click isn't eaten by activation).</summary>
        static void EnsureActive(Point p)
        {
            if (bgHwnd != IntPtr.Zero) return;   // in the background the game stays where it is
            try
            {
                IntPtr w = WindowFromPoint(p);
                if (w == IntPtr.Zero) return;
                IntPtr root = GetAncestor(w, 2 /* GA_ROOT */);
                if (root == IntPtr.Zero) root = w;
                IntPtr fg = GetForegroundWindow();
                if (fg == root) { if (awayTarget == IntPtr.Zero) awayTarget = root; return; }
                if (root == failedRoot) return;
                uint pid;
                GetWindowThreadProcessId(root, out pid);
                if (pid == myPid) return; // never activate Autoclicker itself
                ActivateRoot(root, fg);
            }
            catch { }
        }

        static void ActivateRoot(IntPtr root, IntPtr fg)
        {
            if (bgHwnd != IntPtr.Zero) return;
            try
            {
                if (root == IntPtr.Zero || root == failedRoot) return;
                uint fgPid;
                uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out fgPid);
                uint me = GetCurrentThreadId();
                bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
                try
                {
                    BringWindowToTop(root);
                    SetForegroundWindow(root);
                }
                finally { if (attached) AttachThreadInput(me, fgThread, false); }

                for (int i = 0; i < 15 && GetForegroundWindow() != root; i++) Thread.Sleep(20);
                if (GetForegroundWindow() == root) { Thread.Sleep(60); awayTarget = root; awayNow = false; }   // we switched to it on purpose
                else failedRoot = root;
            }
            catch { }
        }

        static void Buttons(int button, out uint down, out uint up)
        {
            if (button == 1) { down = 0x0008; up = 0x0010; }       // right
            else if (button == 2) { down = 0x0020; up = 0x0040; }  // middle
            else { down = 0x0002; up = 0x0004; }                   // left
        }

        /// <summary>Press and release, holding for <paramref name="holdMs"/>. The release is always sent.</summary>
        static void Press(int button, int holdMs)
        {
            uint down, up;
            Buttons(button, out down, out up);
            Pace();
            Point at;
            if (GetCursorPos(out at)) RecordSpot(at);
            SendMouse(down, 0, 0);
            try
            {
                // long holds (hold-click mode) stay responsive to Stop / timers
                var t = Stopwatch.StartNew();
                while (holdMs > 0 && t.ElapsedMilliseconds < holdMs)
                {
                    int left = holdMs - (int)t.ElapsedMilliseconds;
                    if (left > 0) Thread.Sleep(Math.Min(left, 25));
                    if (!running || paused || awayNow || FailsafeHit() || (hasDeadline && Environment.TickCount - deadline >= 0) || IdleCut()) break;
                }
            }
            finally { SendMouse(up, 0, 0); }
        }

        // ---- where the clicks landed (Stats > heat map) ----
        static readonly object spotLock = new object();
        static readonly List<Point> spots = new List<Point>();
        public const int MaxSpots = 200000;

        static void RecordSpot(Point p)
        {
            lock (spotLock) if (spots.Count < MaxSpots) spots.Add(p);
        }

        /// <summary>Every click of the current (or last) run, as screen points.</summary>
        public static Point[] ClickSpots() { lock (spotLock) return spots.ToArray(); }

        // ---- miss snapshots: what the screen looked like when a picture wasn't found ----
        static volatile bool missShots;
        public const int MissAfterMs = 60000;   // Find image: no picture found for this long
        public const int MissesKept = 30;
        public static string MissDir { get { return System.IO.Path.Combine(Settings.Folder, "Misses"); } }
        /// <summary>Set when a miss snapshot was saved (the window reads and clears it).</summary>
        public static volatile string LastMiss;

        /// <summary>
        /// Saves the screen shot the finder took last, named "picture  2026-12-16 15-04-05  @x,y.png" (where on screen it was),
        /// and keeps only the newest <see cref="MissesKept"/>.
        /// </summary>
        static bool SaveMiss(ImageFinder f, string what, Rectangle area)
        {
            if (!missShots || f == null) return false;
            try
            {
                System.IO.Directory.CreateDirectory(MissDir);
                string safe = new string((what ?? "picture").Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
                if (safe.Length > 60) safe = safe.Substring(0, 60);
                string path = System.IO.Path.Combine(MissDir, safe + "  " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)
                                                     + "  @" + f.LastArea.X + "," + f.LastArea.Y + ".png");
                if (!f.SaveLast(path)) return false;
                var old = new System.IO.DirectoryInfo(MissDir).GetFiles("*.png").OrderByDescending(x => x.LastWriteTimeUtc).Skip(MissesKept);
                foreach (var o in old) try { o.Delete(); } catch { }
                LastMiss = what;
                Log.Info("Miss snapshot saved: " + what);
                return true;
            }
            catch (Exception ex) { Log.Info("Miss snapshot: " + ex.Message); return false; }
        }

        // ---- drifting pictures: found, but only just (or only at another size), again and again ----
        static readonly object driftLock = new object();
        static readonly Dictionary<string, int> drift = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // picture: weak finds in a row (-1: saved this run)
        /// <summary>Weak finds in a row before its new look is saved.</summary>
        public const int DriftAfter = 3;
        public static string DriftDir { get { return System.IO.Path.Combine(Settings.Folder, "Drift"); } }
        /// <summary>Where a picture's new look is kept until you use it or keep the old one.</summary>
        public static string DriftFile(string name)
        {
            string safe = new string((name ?? "picture").Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
            return System.IO.Path.Combine(DriftDir, safe + ".png");
        }
        /// <summary>Set when a picture's new look was saved (the window reads and clears it).</summary>
        public static volatile string LastDrift;

        /// <summary>
        /// After a find: was it a weak one (it used more than half of the differences its match level allows, or was
        /// only found at another size)? A few weak finds in a row save how the picture looks now, for its menu to offer.
        /// </summary>
        static void NoteFind(ImageFinder f, Template t, int level)
        {
            if (f == null || t == null || t.IsColor) return;
            int lv = Math.Max(0, Math.Min(2, level));
            bool weak = Math.Abs(f.LastSize - 1f) > 0.001f || f.LastScore <= 100 - (int)Math.Ceiling(ImageFinder.Miss[lv] * 50);
            lock (driftLock)
            {
                int c;
                drift.TryGetValue(t.Name, out c);
                if (c < 0) return;                       // already saved in this run
                if (!weak) { if (c > 0) drift[t.Name] = 0; return; }
                if (++c < DriftAfter) { drift[t.Name] = c; return; }
                drift[t.Name] = -1;
            }
            try
            {
                using (var b = f.FreshLook())
                {
                    if (b == null) return;
                    System.IO.Directory.CreateDirectory(DriftDir);
                    b.Save(DriftFile(t.Name), System.Drawing.Imaging.ImageFormat.Png);
                }
                LastDrift = t.Name;
                Log.Info("Picture drifting: \"" + t.Name + "\" was found only just " + DriftAfter + " times in a row (" + f.LastScore + "%, size " + f.LastSize.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "). Saved its new look.");
            }
            catch (Exception ex) { Log.Info("Drift snapshot: " + ex.Message); }
        }

        // ---- Screenshot step ----
        public static string ShotDir { get { return System.IO.Path.Combine(Settings.Folder, "Screenshots"); } }

        static void TakeScreenshot(MacroStep st)
        {
            try
            {
                Rectangle r = Rectangle.Empty;
                IntPtr fg = GetForegroundWindow();
                if (st.Button == 1 && fg != IntPtr.Zero)
                {
                    RECTC cr; var o = Point.Empty;
                    if (GetClientRect(fg, out cr) && ClientToScreen(fg, ref o)) r = new Rectangle(o.X, o.Y, cr.R - cr.L, cr.B - cr.T);
                }
                if (r.Width <= 0 || r.Height <= 0)
                {
                    // the screen the window in front is on (or the main one)
                    r = fg != IntPtr.Zero ? System.Windows.Forms.Screen.FromHandle(fg).Bounds : System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                }
                r.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
                if (r.Width <= 0 || r.Height <= 0) { stepNote = "nothing to take a picture of"; stepFailed = true; return; }
                System.IO.Directory.CreateDirectory(ShotDir);
                string name = Vars.Fill(st.Text ?? "", GetVar).Trim();
                name = new string(name.Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
                if (name.Length > 60) name = name.Substring(0, 60);
                string file = (name.Length > 0 ? name + "  " : "") + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
                string path = System.IO.Path.Combine(ShotDir, file + ".png");
                for (int k = 2; System.IO.File.Exists(path); k++) path = System.IO.Path.Combine(ShotDir, file + " (" + k + ").png");
                using (var bmp = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp)) ImageFinder.Grab(g, r);
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                stepNote = "saved \"" + System.IO.Path.GetFileName(path) + "\"";
            }
            catch (Exception ex) { stepNote = "couldn't save the screenshot: " + ex.Message; stepFailed = true; }
        }

        static void PressN(int button, bool dbl, int holdMs)
        {
            Press(button, holdMs);
            if (dbl)
            {
                Thread.Sleep(Math.Max(1, Math.Min(60, holdMs)));
                Press(button, holdMs);
            }
        }

    }
#pragma warning restore 649, 169
}
