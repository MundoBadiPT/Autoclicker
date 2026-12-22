using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A tab page: dark panel that also lets you drag the window.</summary>
    class Page : Panel
    {
        public Page() { DoubleBuffered = true; BackColor = Theme.Bg; }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // on the window's edge: let the window take it, so the edge can be dragged to resize
            if (m.Msg == 0x84 && m.Result == (IntPtr)1)
            {
                var mf = FindForm() as MainForm;
                long lp = m.LParam.ToInt64();
                if (mf != null && mf.OnResizeEdge(new Point((short)(lp & 0xffff), (short)((lp >> 16) & 0xffff)))) m.Result = (IntPtr)(-1);   // HTTRANSPARENT
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            var f = FindForm();
            if (f != null) { f.ActiveControl = null; if (e.Button == MouseButtons.Left) Native.DragWindow(f.Handle); }
            base.OnMouseDown(e);
        }
    }

    /// <summary>A page that scrolls when its content is taller than the window (mouse wheel or drag the bar).</summary>
    class ScrollPanel : Control, IWheelTarget, IRescale
    {
        public readonly Page Content = new Page();
        int contentH, scroll;
        float contentL;   // content height in unscaled pixels
        bool dragging;
        int dragY, dragScroll;

        public ScrollPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Bg;
            Controls.Add(Content);
        }

        /// <summary>Content height in unscaled pixels.</summary>
        public float ContentHeight { set { contentL = value; contentH = Theme.S(value + growH); PlaceContent(); } }

        float roomX, roomW = -1, growH;
        /// <summary>The window has more room: the content column's left and width, and how much taller its lists got (unscaled).</summary>
        public void SetRoom(float x, float w, float g)
        {
            roomX = x; roomW = w; growH = g;
            contentH = Theme.S(contentL + growH);
            PlaceContent();
        }
        float ContentW { get { return roomW > 0 ? roomW : contentW; } }

        /// <summary>The app size changed: keep the same content and scroll place at the new size.</summary>
        public void Rescale(float from, float to)
        {
            scroll = (int)Math.Round(scroll * to / from);
            contentH = Theme.S(contentL + growH);
            PlaceContent();
        }
        /// <summary>Content width in unscaled pixels (the tabs' pages are 472).</summary>
        public float ContentWidth { set { contentW = value; PlaceContent(); } }
        float contentW = 472;

        int BarW { get { return Theme.S(6); } }
        int MaxScroll { get { return Math.Max(0, contentH - Height); } }

        void PlaceContent()
        {
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            Content.SetBounds(Theme.S(roomX), -scroll, Theme.S(ContentW), Math.Max(contentH, Height));
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PlaceContent(); }

        double wheelRest;

        public void Wheel(int delta)
        {
            int px = WheelMath.Take(ref wheelRest, delta, Theme.S(70));
            if (px == 0) return;
            scroll -= px;
            PlaceContent();
        }

        /// <summary>Scrolls so a control inside the content starts near the top (leaving room above it).</summary>
        public void ScrollToTop(Control c, int room)
        {
            int y = 0;
            for (var x = c; x != null && x != Content; x = x.Parent) y += x.Top;
            scroll = Math.Max(0, y - room);
            PlaceContent();
        }

        /// <summary>Scrolls so a control inside the content is visible.</summary>
        public void ScrollIntoView(Control c)
        {
            int y = 0;
            for (var x = c; x != null && x != Content; x = x.Parent) y += x.Top;
            if (y < scroll) scroll = Math.Max(0, y - Theme.S(40));
            else
            {
                // (a card taller than the view: its title row is what matters)
                int h = c is Card ? Theme.S(44) : c.Height;
                if (y + h > scroll + Height) scroll = y + h - Height + Theme.S(40);
            }
            PlaceContent();
        }

        RectangleF Thumb()
        {
            float th = Math.Max(Theme.SF(30), Height * (float)Height / Math.Max(1, contentH));
            float ty = MaxScroll == 0 ? 0 : scroll * (Height - th) / MaxScroll;
            return new RectangleF(Width - BarW, ty, BarW, th);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (MaxScroll == 0 || e.X < Width - BarW - Theme.S(4)) return;
            var t = Thumb();
            if (e.Y < t.Top || e.Y > t.Bottom)
            {
                scroll = (int)((e.Y - t.Height / 2f) * MaxScroll / Math.Max(1f, Height - t.Height));
                PlaceContent();
            }
            dragging = true; dragY = e.Y; dragScroll = scroll; Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            float th = Thumb().Height;
            scroll = dragScroll + (int)((e.Y - dragY) * MaxScroll / Math.Max(1f, Height - th));
            PlaceContent();
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (!Backdrop.Paint(g, this)) g.Clear(BackColor);
            if (MaxScroll == 0) return;
            Theme.Hi(g);
            var track = new RectangleF(Width - BarW, 0, BarW, Height);
            using (var p = Theme.Round(track, 0)) using (var b = new SolidBrush(Backdrop.Active(this) ? Theme.Chip : Theme.Track)) g.FillPath(b, p);
            using (var p = Theme.Round(Thumb(), 0)) using (var b = new SolidBrush(dragging ? Theme.Muted : Theme.Faint)) g.FillPath(b, p);
        }
    }

    partial class MainForm : Form, IGlassHost
    {
        readonly Settings cfg;
        Bitmap titleIcon;
        readonly ToolTip tips = new ToolTip();
        readonly Tray tray = new Tray();
        readonly KeyHook keys = new KeyHook();
        bool startHidden, exiting;

        // title + left column
        IconButton btnClose, btnMin, btnPin;
        StartButton startBtn;
        TextLabel countLbl, statusLbl, modeLbl;
        HotkeyHint hotkeys;

        // tabs
        NavRail tabs;
        readonly Page[] pages = new Page[8];
        const int TabClick = 0, TabSequence = 1, TabImage = 2, TabKeys = 3, TabFlow = 4, TabSessions = 5, TabSettings = 6, TabStats = 7;

        // Macro tab (keyboard macro)
        TextLabel keysInfo;
        PillButton btnRecord, btnAddStep, btnClearSteps, btnSlotMenu, btnStopImg, btnDryRun, btnSpots;
        bool showSpots;
        int spotsTick;
        DryRun dry;
        MacroPicker slotPicker;
        PillButton btnNewSlot;
        ToggleSwitch tglStopImg;
        ScrollList stepList;
        Stepper stepGap;
        ToggleSwitch tglUseMacro;
        StepRow stepCap;                 // step waiting for a key
        int capMods;
        bool recording, clearStepsArmed;
        List<MacroRecorder.Ev> rec;
        int lastNonMacro, lastActiveStep = -1;
        bool runMacro;              // the current run plays a macro
        int runSlot = -1;           // which macro slot it plays
        int runStepCount;
        string[] runNotes = new string[0];   // the notes of the running macro's steps

        /// <summary>" (note)" for the step the run is on, or nothing.</summary>
        string RunNote(int i) { return i >= 0 && i < runNotes.Length && runNotes[i].Length > 0 ? " (" + runNotes[i] + ")" : ""; }
        int slotOverride = -1;      // set by a slot hotkey: play that slot

        /// <summary>Show macro status: while running, if a macro is playing; otherwise if Macro mode is chosen.</summary>
        bool MacroUi { get { return ClickEngine.IsRunning ? runMacro : segMode.SelectedIndex == 4; } }

        /// <summary>"Farm · " when you have several macros, so you know which one is playing.</summary>
        string RunLabel()
        {
            if (runSlot < 0 || cfg.Slots.Count(x => x.Count > 0) < 2) return "";
            return cfg.SlotNames[runSlot] + "  \u00b7  ";
        }
        IntPtr lastOtherFg;              // last window in front that isn't Autoclicker (your game)

        // updates
        PillButton btnUpdateBadge, btnCheckNow;
        ThemeChip themeChip;
        Segmented segUpdateEvery, segThemeAuto;
        ToggleSwitch tglGameClosed, tglTouch, tglFollowWin, tglBgClicks, tglBreak, tglKeepAwake;
        PillButton btnTestBg;
        Stepper stepBreakEvery, stepBreakFor;
        InfoLabel winInfo;
        PillButton btnLinkWin;
        KeyCapture kcRecord, kcSession;
        TextBox setSearch;
        PillButton btnBackup, btnRestore, btnChangelog;
        readonly KeyCapture[] kcSlot = new KeyCapture[Settings.SlotCount];
        readonly TextLabel[] lblSlotKey = new TextLabel[Settings.SlotCount];
        Card cardHotkeys;
        TextLabel hkHint;
        int slotRowsShown = Settings.OldSlotCount;   // macro hotkey rows the Settings page has room for now
        const int SettingsBaseHeight = 1812 - 34 + 36 * (Settings.OldSlotCount - 4) + 36 + 98 + 44 + 44 + 274;   // shorter theme row, + session hotkey row, + Portable card, + Keep awake row, + daily backup row, + Automatic card
        InfoLabel autoBackupInfo;
        ToggleSwitch tglAutoBackup;
        int forceSlotRow = -1;                       // a macro whose hotkey row shows even if it's unused (you're giving it a key)

        /// <summary>
        /// The Settings page lists hotkey rows only for the macros you use (they have steps, a name or a key), so a big
        /// macro library doesn't make a huge page. The cards below move up or down to fit.
        /// </summary>
        void LayoutSlotKeyRows()
        {
            if (cardHotkeys == null || hkHint == null) return;
            var show = Enumerable.Range(0, Settings.SlotCount)
                .Where(k => k == forceSlotRow || cfg.Slots[k].Count > 0 || cfg.SlotKeys[k] != 0 || cfg.SlotNames[k] != "Macro " + (k + 1)).ToList();
            if (show.Count == 0) show.Add(cfg.CurSlot);
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                int row = show.IndexOf(k);
                bool vis = row >= 0;
                if (lblSlotKey[k].Visible != vis) { lblSlotKey[k].Visible = vis; kcSlot[k].Visible = vis; }
                if (!vis) continue;
                int y = Theme.S(254 + 36 * row);   // rows sit inside the card
                if (lblSlotKey[k].Top != y) { lblSlotKey[k].Top = y; kcSlot[k].Top = y; }
            }
            int n = show.Count;
            hkHint.Top = Theme.S(254 + 36 * n + 2);
            cardHotkeys.Height = Theme.S(254 + 36 * n + 34);
            int delta = n - slotRowsShown;
            if (delta == 0) return;
            foreach (Control c in setScroll.Content.Controls)
                if (c != cardHotkeys && c.Top > cardHotkeys.Top) c.Top += Theme.S(36 * delta);
            slotRowsShown = n;
            setScroll.ContentHeight = SettingsBaseHeight + 36 * (n - Settings.OldSlotCount);
        }
        TextLabel lblVersion;
        Updater.Release pendingUpdate;
        bool checkingUpdate, updateWaiting, updatePrompted, updateOpen, balloonIsUpdate, balloonIsWhatsNew, whatsNewNoted;
        readonly int startedAt = Environment.TickCount;

        /// <summary>You're not looking at the app: hidden in the tray, minimized, or another window is in front.</summary>
        bool NotInFront { get { return !Visible || WindowState == FormWindowState.Minimized || Form.ActiveForm == null; } }
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        readonly System.Windows.Forms.Timer clearStepsTimer = new System.Windows.Forms.Timer { Interval = 3000 };

        // Click tab: hold, timer, humanize
        ToggleSwitch tglHold, tglRunFor, tglStopAt, tglHuman;
        Segmented segGlide;
        Stepper stepHold, stepDelay, stepRunFor, stepHumanPct, stepHumanPx;
        InputBox stopAtBox;

        // Settings tab: sounds, hotkeys, auto-load
        ToggleSwitch tglSoundFound, tglSoundDone, tglAutoLoad, tglBgCheck;
        KeyCapture kcStart, kcFixed, kcAdd, kcPause, capturing;
        IconButton btnMini, btnHelp;
        RailSearch btnSearch;
        bool tutorialPending;
        PillButton btnPresets;
        ToggleSwitch tglFailsafe, tglRapidGuard;
        MiniForm mini;
        MouseHook mhook;
        ToggleSwitch tglRecMouse;
        PillButton btnLogs, btnReport, btnUndo, btnShare, btnTiming, btnRedo, btnTextView;
        FlowGutter flowGutter;
        Card cardPlay;
        TextLabel lblOwnLimits;
        readonly Stepper[] stepOwn = new Stepper[3];
        readonly ToggleSwitch[] tglOwn = new ToggleSwitch[3];
        bool showingOwn;
        ScrollPanel keysScroll;
        bool wasPaused, whatsNewPending;
        Stepper stepSpeedM;
        ToggleSwitch tglAwayK, tglAway, tglOverlay;
        Segmented segOverlayPos;
        AccentPicker segAccent;
        OverlayForm overlay;
        // undo / redo for the macro editor
        readonly List<List<MacroStep>> undoStack = new List<List<MacroStep>>(), redoStack = new List<List<MacroStep>>();
        List<MacroStep> stepSnap = new List<MacroStep>();
        int lastEditTick, lastEditRow = -1;
        int startStepOverride = -1;          // "Play from here"
        int seqStartOverride = -1, seqTestOverride = -1;   // Sequence: play from this row / test this row once
        bool rehearseNext, rehearsing;                     // Sequence: go through it without clicking (the next run / this run)
        List<ClickPoint> ranPoints;                        // Sequence: the points as they were in the last run, for its report
        string ranSeq = "";
        SeqMore ranMore;
        bool ranRehearsed;
        MacroStep testStepOverride;          // "Test this step"
        InfoLabel bgInfo;

        // Stats tab
        StatTile tRunClicks, tRunTime, tRunFinds, tAllClicks, tAllTime, tAllFinds, tAllRuns, tAllAvg, tSince;
        PillButton btnResetStats;
        bool resetArmed;
        readonly System.Windows.Forms.Timer resetTimer = new System.Windows.Forms.Timer { Interval = 3000 };

        // auto-load, sounds
        string lastFgName = "", lastAutoLoaded = "";
        bool applying;
        int lastFgCheck;
        List<SessionInfo> sessionCache;
        byte[] sndFound, sndDone;
        long lastFinds;

        // Image tab
        TextLabel imgInfo;
        PillButton btnCapture, btnArea;
        Segmented segLevel, segOnce;
        ToggleSwitch tglReturn;
        List<Template> targets = new List<Template>();
        FileSystemWatcher watcher;
        readonly System.Windows.Forms.Timer watchTimer = new System.Windows.Forms.Timer { Interval = 500 };

        // Click tab
        Card cardPos, cardSpeed, cardOpt, cardTimer, cardHuman, cardWin;
        ScrollPanel clickScroll, setScroll;
        int searchHit = -1;
        StartSummary startSummary;
        MacroPicker clickSlotPicker;
        ChipRow speedChips;
        static readonly double[] SpeedChips = { 1, 5, 10, 20, 50, 100 };
        Segmented segMode, segUnit, segButton;
        /// <summary>The two big tiles in WHAT TO CLICK. segMode (hidden) still holds the mode 0-4; the tabs pick 2-4.</summary>
        Segmented segClick;
        TextLabel coordLbl, speedHint, lblLimit, lblSpeedTo;
        PillButton actionBtn;
        Stepper stepSpeed, stepLimit, stepSpeedTo;
        ToggleSwitch tglSpeedRange;
        ToggleSwitch tglDouble, tglLimit;

        // Sequence tab

        PillButton btnAdd, btnShow, btnSeqMore;
        ScrollList pointList;

        // Settings tab
        ToggleSwitch tglBackground, tglHide, tglStartup, tglTop;

        readonly System.Windows.Forms.Timer ui = new System.Windows.Forms.Timer { Interval = 33 };
        readonly System.Windows.Forms.Timer clearTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer showTimer = new System.Windows.Forms.Timer { Interval = 170 };
        bool prevF6, prevF7, prevF8, wasRunning, endHandled, everRan, clearArmed;
        EndReason lastEnd = EndReason.User;
        int[] litSides = new int[0];      // rows playing alongside, lit in the lists
        int unitNow, lastActive = -1, showIdx, flashUntil, lastTray;
        string flashText = "";

        const int W = 760, H = 586;

        public MainForm(bool startInTray)
        {
            startHidden = startInTray;
            Backdrop.Track(this);   // repaint glass controls when they move (Windows copies their old pixels)
            cfg = Settings.Load();
            SeqModel.Library = FindSeq;
            if (AppInfo.PortableDir == null && !StoreApp.IsStore) ShareLinks.Register(Application.ExecutablePath);   // .acsession files and "Open in Autoclicker" links (a portable copy leaves no trace)
            HandleCreated += (s, e) => BeginInvoke(new Action(ProcessImports));
            // The background update check task is set up a few minutes after start, not the moment the installer
            // opens the app: a new program adding a scheduled task right away looks like malware to antivirus apps.
            var bgSync = new System.Windows.Forms.Timer { Interval = 3 * 60 * 1000 };
            bgSync.Tick += (s, e) => { bgSync.Stop(); bgSync.Dispose(); SyncBgCheck(); };
            bgSync.Start();
            StartAutoBackups();
            Theme.UseTheme(cfg.ThemeIdx);
            Theme.UseAccent(cfg.Accent);
            Theme.IconColors = cfg.IconColors();
            StepRow.ImageThumb = name => { var t = targets.FirstOrDefault(x => x.Name == name); return t != null ? t.Thumb : null; };
            StepRow.SlotName = k => k >= 0 && k < Settings.SlotCount ? cfg.SlotNames[k] : "Macro " + (k + 1);
            if (!cfg.Loaded) cfg.LastVersion = AppInfo.Version;                       // fresh install: nothing new to show
            if (!cfg.TutorialSeen) { tutorialPending = !cfg.Loaded; cfg.TutorialSeen = true; }   // first launch ever: show the tutorial once
            else if (cfg.LastVersion != AppInfo.Version) { whatsNewPending = true; cfg.LastVersion = AppInfo.Version; }

            Text = AppInfo.Name;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            Size = new Size(Theme.S(W), Theme.S(H));   // no frame: the window's size is its inside
            titleIcon = Theme.AppBitmap(Theme.S(38));
            shownIconKey = Theme.LogoKey;

            Log.Mark("setup");
            BuildUi();
            Log.Mark("ui");
            ApplyAll();
            Log.Mark("apply");
            RestoreWindowSize();
            PlaceWindow();
            InitZoom();
            Log.Mark("place");

            tray.IsRunning = () => ClickEngine.IsRunning;
            tray.StartKey = () => Settings.KeyName(cfg.HkStart);
            tray.OpenRequested += ShowFromTray;
            tray.ToggleRequested += () => { if (ClickEngine.IsRunning) ClickEngine.Stop(); else StartClicking(0); };
            tray.ExitRequested += ExitApp;
            tray.SessionRequested += si => LoadSession(si, Visible);
            ClickEngine.LoadWays(WaysFile);
            ClickEngine.MetScreen = KeepMet;
            tray.Macros = () => Enumerable.Range(0, Settings.SlotCount).Where(k => cfg.Slots[k].Count > 0)
                .OrderByDescending(k => cfg.SlotFavs[k]).ThenBy(k => k)
                .Select(k => Tuple.Create(k, cfg.SlotNames[k], cfg.SlotKeys[k] > 0 ? Settings.KeyName(cfg.SlotKeys[k]) : "")).ToList();
            tray.MacroRequested += k => PlaySlotFromAnywhere(k, "Started from the tray");
            // a new resolution or monitor: spots keep their place on their screen (not during a run: the next start does it)
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreensChanged;
            tray.BalloonClicked += () =>
            {
                if (balloonIsWhatsNew)
                {
                    balloonIsWhatsNew = false;
                    ShowFromTray();
                    if (whatsNewPending && !ClickEngine.IsRunning && !updateOpen) ShowWhatsNew();
                    return;
                }
                if (!balloonIsUpdate || pendingUpdate == null) return;
                ShowFromTray();
                ShowUpdate();
            };
            updateTimer.Tick += (s, e) =>
            {
                updateTimer.Interval = 60 * 1000;   // first look shortly after start, then once a minute
                if (UpdateDue()) CheckForUpdate(false);
            };
            updateTimer.Start();

            keys.KeyPressed += vk =>
            {
                if (!IsHandleCreated) return;
                if (recording) { int t = Environment.TickCount; bool ours = OursInFront(); BeginInvoke(new Action(() => RecKey(vk, true, t, ours))); return; }
                if (stepCap != null) { BeginInvoke(new Action(() => StepCapKey(vk, true))); return; }
                if (picKeyCap != null) { BeginInvoke(new Action(() => { var c = picKeyCap; if (c != null) c(vk); })); return; }
                if (capturing != null) { BeginInvoke(new Action(() => FinishCapture(vk))); return; }
                if (vk != cfg.HkStart && vk != cfg.HkFixed && vk != cfg.HkAdd && vk != cfg.HkPause && vk != cfg.HkRecord && vk != cfg.HkSession && vk != cfg.HkPicture && Array.IndexOf(cfg.SlotKeys, vk) < 0 && !IsComboKey(vk)) return;
                BeginInvoke(new Action(() => OnHotkey(vk)));
            };
            keys.KeyReleased += vk =>
            {
                if (!IsHandleCreated) return;
                if (recording) { int t = Environment.TickCount; bool ours = OursInFront(); BeginInvoke(new Action(() => RecKey(vk, false, t, ours))); return; }
                if (stepCap != null) BeginInvoke(new Action(() => StepCapKey(vk, false)));
                if (vk == cfg.HkStart && cfg.Click.HoldKey) BeginInvoke(new Action(() => CheckHoldKey(true)));
            };
            clearStepsTimer.Tick += (s, e) => DisarmClearSteps();
            resetTimer.Tick += (s, e) => DisarmReset();
            sndFound = ReadSound("found.wav");
            sndDone = ReadSound("done.wav");
            clearTimer.Tick += (s, e) => DisarmClear();
            showTimer.Tick += (s, e) => ShowNextPoint();
            ui.Tick += (s, e) => Tick();
            ui.Start();
        }

        // ---------------- Window chrome ----------------

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;  // CS_DROPSHADOW
                cp.Style |= 0x00020000;    // WS_MINIMIZEBOX
                return cp;
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = null;
            if (cfg.WinMax && !cfg.Mini && WindowState != FormWindowState.Maximized) ToggleMaximize();
            if (cfg.Mini) BeginInvoke(new Action(EnterMini));
            SyncShortcutIcons();   // an update puts the shortcuts back to the exe's icon: give them yours again
            if (!ClickEngine.IsRunning) RescaleForScreens();
            BeginInvoke(new Action(() => Log.MarksDone()));   // after the first paint
        }

        void OnScreensChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            try { BeginInvoke(new Action(() => { if (!ClickEngine.IsRunning && !recording && !picking) RescaleForScreens(); })); } catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            ActiveControl = null;
            // double-click the title bar: maximize / restore, like any window
            if (e.Button == MouseButtons.Left && e.Clicks >= 2 && e.Y < Theme.S(PageY)) { ToggleMaximize(); base.OnMouseDown(e); return; }
            if (e.Button == MouseButtons.Left) Native.DragWindow(Handle);
            base.OnMouseDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            PaintTitles(g);
            PaintGrip(g);
            using (var pen = new Pen(Theme.CardBorder, 1f))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        public void ShowFromTray()
        {
            if (mini != null && mini.Visible) { mini.Hide(); cfg.Mini = false; cfg.Save(); }
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            TopMost = cfg.OnTop;
            Activate();
            BringToFront();
        }

        void HideToTray()
        {
            CollectSettings();
            cfg.Save();
            Hide();
            if (!cfg.TrayTipShown)
            {
                TrayNote(AppInfo.Name + " is still running",
                    "It's in the tray (bottom right). " + Settings.KeyName(cfg.HkStart) + " starts and stops clicking. Right-click the icon to exit.");
                cfg.TrayTipShown = true;
                cfg.Save();
            }
        }

        public void ExitApp()
        {
            exiting = true;
            Close();
        }

        bool updateExit;
        int updateExitTries;

        /// <summary>
        /// The installer is replacing the app (it asked us to exit, or we started it). Close without questions:
        /// a "Save changes?" box could hide behind the installer, which force-closes the app after a few seconds.
        /// Unsaved session changes are kept in the settings either way. Any open dialog is closed first.
        /// </summary>
        public void ExitForUpdate()
        {
            if (!updateExit) Log.Info("Update: closing the app so the installer can replace it");
            updateExit = true;
            if (IsDisposed) return;
            var modal = Application.OpenForms.Cast<Form>().Where(f => f != this && !f.IsDisposed && f.Modal).ToList();
            if (modal.Count > 0 && updateExitTries++ < 5)
            {
                foreach (var f in modal) try { f.Close(); } catch { }
                BeginInvoke(new Action(ExitForUpdate));   // once the dialog's own loop has ended
                return;
            }
            if (recording) StopRecording();
            ExitApp();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && cfg.Background && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (!restoring && !restartingApp && !updateExit && (exiting || e.CloseReason == CloseReason.UserClosing) && !AskSaveBeforeClose())
            {
                e.Cancel = true;
                return;
            }
            ui.Stop();
            keys.Dispose();
            ClickEngine.Stop();
            if (!restoring)
            {
                CollectSettings();
                cfg.Save();
                KeepVersions();
            }
            if (deferredSetup != null && !restartingApp && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                // "Update when I close it" (or a run that never ended): install quietly, don't reopen
                try { if (System.IO.File.Exists(deferredSetup)) Updater.RunInstaller(deferredSetup, false); Log.Info("Installing the update on close"); }
                catch (Exception ex) { Log.Error(ex, "update on close"); }
                deferredSetup = null;
            }
            // hidden in the tray while an update replaces the app: the installer reopens it in the tray
            if (updateExit && !Visible && !InMini && AppInfo.PortableDir == null)
                try { File.WriteAllText(AppInfo.ReopenInTrayFlag, ""); } catch { }
            tray.Dispose();
            if (mini != null) mini.Dispose();
            if (overlay != null) overlay.Dispose();
            if (mhook != null) mhook.Dispose();
            StartTouchWatch(false);
            Log.Info(AppInfo.Name + " closed");
            if (!e.Cancel) Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnScreensChanged;
            base.OnFormClosing(e);
        }

        // ---------------- Layout ----------------

        static T At<T>(Control parent, T c, float x, float y, float w, float h, Color back) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = back;
            parent.Controls.Add(c);
            return c;
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control { return At(this, c, x, y, w, h, Theme.Bg); }

        void BuildUi()
        {
            // ----- title bar
            btnClose = Put(new IconButton { Glyph = IconButton.Kind.Close }, W - 46, 0, 46, 40);
            btnMax = Put(new IconButton { Glyph = IconButton.Kind.Maximize }, W - 92, 0, 46, 40);
            btnMin = Put(new IconButton { Glyph = IconButton.Kind.Minimize }, W - 138, 0, 46, 40);
            btnClose.Pressed += (s, e) => Close();
            btnMax.Pressed += (s, e) => ToggleMaximize();
            btnMin.Pressed += (s, e) => WindowState = FormWindowState.Minimized;
            tips.SetToolTip(btnMax, "Maximize / restore (or double-click the title bar). Drag any edge to resize.");
            btnUpdateBadge = Put(new PillButton { Text = "Update", Icon = "down", Primary = true, FontPx = 11.5f }, W - 240, 8, 94, 26);
            btnUpdateBadge.Visible = false;
            btnUpdateBadge.Pressed += (s, e) => ShowUpdate();
            titleRight.AddRange(new Control[] { btnClose, btnMax, btnMin, btnUpdateBadge });
            zoomBadge = Put(new ZoomBadge(), PageX + 230, 9, 120, 26);
            tips.SetToolTip(btnMin, "Minimize");
            tips.SetToolTip(btnClose, "Close (keeps running in the tray if that's turned on)");

            // ----- the menu on the left
            btnSearch = Put(new RailSearch(), 14, 84, RailW - 28, 30);
            btnSearch.AccessibleName = "Quick search";
            btnSearch.Pressed += (s, e) => ShowQuickSearch();
            tips.SetToolTip(btnSearch, "Quick search (Ctrl+K): find any setting, macro, session or action");
            tabs = Put(new NavRail(NavItems, NavGroups), 1, 118, RailW - 2, 360);
            tabs.Height = Theme.S(tabs.Need);
            tabs.Changed += (s, e) => { TitlesChanged(); SelectTab(tabs.SelectedIndex); FollowTab(tabs.SelectedIndex); };
            tabs.MouseUp += (s, e) => BeginInvoke(new Action(FlowTakeKeys));   // after the click picked the tab
            themeChip = Put(new ThemeChip(), 14, H - 40, 108, 28);
            themeChip.AccessibleName = "Theme";
            themeChip.Pressed += (s, e) => ShowThemeMenu();
            tips.SetToolTip(themeChip, "Theme: pick a look (more in Settings)");
            btnHelp = Put(new IconButton { Glyph = IconButton.Kind.Help }, 126, H - 43, 32, 34);
            btnHelp.Pressed += (s, e) => ShowTutorial();
            tips.SetToolTip(btnHelp, "Tutorial: what each part does");
            btnMini = Put(new IconButton { Glyph = IconButton.Kind.Mini }, 159, H - 43, 32, 34);
            btnMini.Pressed += (s, e) => EnterMini();
            tips.SetToolTip(btnMini, "Mini mode: a small window that stays on top");
            btnPin = Put(new IconButton { Glyph = IconButton.Kind.Pin }, 192, H - 43, 32, 34);
            btnPin.Pressed += (s, e) => SetTopMost(!TopMost);
            tips.SetToolTip(btnPin, "Keep this window on top");
            railBottom.AddRange(new Control[] { themeChip, btnHelp, btnMini, btnPin });

            // ----- the dock (always visible): Start, what it's doing, and the keys
            startBtn = Put(new StartButton(), PageX - 4, DockY, DockH, DockH);
            startBtn.Pressed += (s, e) => ToggleFromButton();
            countLbl = Put(new TextLabel { TextFont = Theme.Display(28f), Text = "0", Gradient = true, Tail = "clicks" }, 356, DockY + 5, 240, 36);
            statusLbl = Put(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true }, 358, DockY + 41, 236, 34);
            modeLbl = Put(new TextLabel { TextFont = Theme.F(11f, true), Color = Theme.Faint }, 358, DockY + 76, 236, 17);
            hotkeys = Put(new HotkeyHint { RowH = 21 }, 608, DockY + 7, 132, 86);
            dockParts.AddRange(new Control[] { startBtn, countLbl, statusLbl, modeLbl, hotkeys });

            // ----- pages
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = Put(new Page(), PageX, PageY, 486, 408);
                pages[i].Visible = false;
            }

            clickScroll = At(pages[TabClick], new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            clickScroll.ContentHeight = 1212;
            BuildClickPage(clickScroll.Content);
            BuildSequencePage(pages[TabSequence]);
            BuildImagePage(pages[TabImage]);
            keysScroll = At(pages[TabKeys], new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            keysScroll.ContentHeight = 460;
            BuildKeysPage(keysScroll.Content);
            LayoutKeysPage();
            BuildSessionsPage(pages[TabSessions]);
            setScroll = At(pages[TabSettings], new ScrollPanel(), 0, 44, 486, 364, Theme.Bg);
            setScroll.ContentHeight = SettingsBaseHeight;   // shorter theme row, + session hotkey row, + Portable card, + Keep awake row
            BuildSettingsPage(setScroll.Content);
            statScroll = At(pages[TabStats], new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            BuildStatsPage(statScroll.Content);
            BuildFlowPage(pages[TabFlow]);
            LayoutHistory();
            UpdateHotkeyLabels();
            tabs.AccessibleName = "Tabs";
            segClick.AccessibleName = "What to click";
            NameControls(this);
        }

        void BuildClickPage(Control pg)
        {
            // ----- what Start will do, in one sentence
            startSummary = At(pg, new StartSummary(), 0, 0, 472, 58, Theme.Bg);

            // ----- what to click: two big tiles, then that mode's own line.
            // Sequence, Find image and Macro are picked by opening their tab (FollowTab); segMode holds
            // all five modes but stays hidden, and no tile is lit while one of those three is in use.
            cardPos = At(pg, new Card { Title = "WHAT TO CLICK" }, 0, 70, 472, 166, Theme.Bg);
            segMode = cardPos.Add(new Segmented("Follow mouse", "Fixed spot", "Sequence", "Find image", "Macro"), 16, 38, 440, 68);
            segMode.Visible = false;
            segClick = cardPos.Add(new Segmented("Follow mouse", "Fixed spot", "Area")
            {
                Stacked = true,
                FontPx = 12f,
                Icons = new[] { "cursor", "crosshair", "expand" },
                Tooltips = new[] { "Clicks wherever your mouse is", "Clicks one spot you pick", "Clicks all over a box you draw: random spots, rows or a spiral" }
            }, 16, 38, 440, 68);
            segClick.Changed += (s, e) => { if (!segClick.NoPick) PickClickTile(segClick.SelectedIndex); };
            segMode.Changed += (s, e) =>
            {
                int m = segMode.SelectedIndex;
                if (m < 2) segClick.SelectedIndex = m == 1 && cfg.Click.AreaOn ? 2 : m;   // also clears NoPick
                else if (!segClick.NoPick) { segClick.NoPick = true; segClick.Invalidate(); }
            };
            segMode.Changed += (s, e) =>
            {
                if (segMode.SelectedIndex != 4) lastNonMacro = segMode.SelectedIndex;
                if (tglUseMacro != null && tglUseMacro.Checked != (segMode.SelectedIndex == 4)) tglUseMacro.Checked = segMode.SelectedIndex == 4;
            };
            coordLbl = cardPos.Add(new TextLabel { TextFont = Theme.F(13f, true) }, 16, 118, 290, 34);
            clickSlotPicker = cardPos.Add(new MacroPicker(), 16, 114, 290, 42);
            clickSlotPicker.Visible = false;
            clickSlotPicker.Pressed += (s, e) => ShowSlotPicker(clickSlotPicker);
            tips.SetToolTip(clickSlotPicker, "Which macro Start plays");
            actionBtn = cardPos.Add(new PillButton { Text = "Pick spot", Icon = "crosshair" }, 316, 118, 140, 34);
            btnDryRun = cardPos.Add(new PillButton { Text = "Dry run", Icon = "eye" }, 280, 6, 90, 24);
            btnDryRun.FontPx = 11f;
            btnDryRun.Pressed += (s, e) => ToggleDryRun();
            tips.SetToolTip(btnDryRun, "Shows where every click would land, in order, without clicking anything");
            btnSpots = cardPos.Add(new PillButton { Text = "Spots", Icon = "target" }, 376, 6, 80, 24);
            btnSpots.FontPx = 11f;
            btnSpots.Pressed += (s, e) => { showSpots = !showSpots; btnSpots.Primary = showSpots; btnSpots.Invalidate(); UpdateSpotPins(); Flash(showSpots ? "Showing your spots on screen. Click Spots again to hide them." : "Spots hidden"); };
            tips.SetToolTip(btnSpots, "Pins your fixed spot, sequence points and macro spots on screen while you edit. Hidden during runs.");
            segMode.Changed += (s, e) => { UpdatePositionUi(); UpdateLocks(); UpdateLimitLabel(); UpdateSpeedHint(); RefreshImgSummary(); };
            actionBtn.Pressed += (s, e) =>
            {
                if (segMode.SelectedIndex == 2) SelectTab(TabSequence);
                else if (segMode.SelectedIndex == 3) SelectTab(TabImage);
                else if (segMode.SelectedIndex == 4) SelectTab(TabKeys);
                else if (AreaMode) PickClickArea();
                else PickFixed();
            };
            coordLbl.Pressed += (s, e) => { if (AreaMode) PickClickArea(); else if (segMode.SelectedIndex == 1) Marker.Ping(new Point(cfg.X, cfg.Y)); };
            tips.SetToolTip(coordLbl, "Click to show this spot on screen");

            // ----- speed: the number, one-tap chips, and an optional random range
            cardSpeed = At(pg, new Card { Title = "SPEED" }, 0, 248, 472, 150, Theme.Bg);
            stepSpeed = cardSpeed.Add(new Stepper(), 16, 36, 196, 36);
            segUnit = cardSpeed.Add(new Segmented("per second", "ms delay"), 224, 37, 232, 34);
            speedChips = cardSpeed.Add(new ChipRow
            {
                Labels = SpeedChips.Select(v => Num(v, "0") + "/s").ToArray(),
                Tips = SpeedChips.Select(v => Num(v, "0") + " clicks per second" + (v > 20 ? " (can get you flagged in online games)" : "")).ToArray()
            }, 16, 80, 282, 30);
            speedChips.Chosen += k => SetSpeedChip(k);
            cardSpeed.Add(new TextLabel { Text = "Random", Align = StringAlignment.Far, TextFont = Theme.F(12.5f), Color = Theme.Muted }, 304, 80, 100, 30);
            tglSpeedRange = cardSpeed.Add(new ToggleSwitch(), 412, 83, 44, 24);
            lblSpeedTo = cardSpeed.Add(new TextLabel { Text = "Random, up to" }, 16, 118, 210, 32);
            stepSpeedTo = cardSpeed.Add(new Stepper(), 236, 118, 164, 32);
            tips.SetToolTip(stepSpeedTo, "Each click picks a random speed between the one above and this one");
            tips.SetToolTip(tglSpeedRange, "Random speed: every click waits a different time, inside a range you set");
            stepSpeedTo.ValueChanged += (s, e) => UpdateSpeedHint();
            tglSpeedRange.Changed += (s, e) => { UpdateLocks(); UpdateSpeedHint(); };
            speedHint = cardSpeed.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 16, 118, 440, 20);
            btnPresets = cardSpeed.Add(new PillButton { Text = "Recommended", Icon = "chart" }, 330, 6, 126, 24);
            btnPresets.FontPx = 11f;
            btnPresets.Pressed += (s, e) => ShowSpeedPresets();
            tips.SetToolTip(btnPresets, "Suggested speeds for common games");
            stepSpeed.ValueChanged += (s, e) => UpdateSpeedHint();
            segUnit.Changed += (s, e) => OnUnitChanged();

            // ----- click style (folds up)
            cardOpt = At(pg, new Card { Title = "CLICK STYLE", Foldable = true, OpenHeight = 152 }, 0, 410, 472, 152, Theme.Bg);
            cardOpt.Add(new TextLabel { Text = "Clicks with" }, 16, 36, 180, 32);
            segButton = cardOpt.Add(new Segmented("Left", "Right", "Middle", "Key") { FontPx = 11.5f }, 236, 36, 220, 32);
            lblDouble = cardOpt.Add(new TextLabel { Text = "Double click" }, 16, 76, 180, 28);
            tglDouble = cardOpt.Add(new ToggleSwitch(), 412, 78, 44, 24);
            cardOpt.Add(new TextLabel { Text = "Hold each click (seconds)" }, 16, 110, 210, 32);
            stepHold = cardOpt.Add(new Stepper(), 236, 110, 164, 32);
            tglHold = cardOpt.Add(new ToggleSwitch(), 412, 114, 44, 24);
            tips.SetToolTip(stepHold, "Keeps the mouse button pressed this long on every click (for charging, mining, dragging...)");
            stepHold.Decimals = 1;
            stepHold.SetRange(0.1, 600);
            stepHold.StepFn = v => v < 1 ? 0.1 : v < 10 ? 0.5 : 5;
            tglHold.Changed += (s, e) => { UpdateLocks(); UpdateSpeedHint(); };

            // ----- only when a color shows (folds up)
            cardWhen = At(pg, new Card { Title = "ONLY CLICK WHEN", Foldable = true, OpenHeight = 86 }, 0, 562, 472, 86, Theme.Bg);

            // ----- start & stop: every rule in one place (folds up)
            var timer = cardTimer = At(pg, new Card { Title = "START & STOP", Foldable = true, OpenHeight = 278 }, 0, 574, 472, 278, Theme.Bg);
            timer.Add(new TextLabel { Text = "Wait before starting (s)" }, 16, 36, 210, 32);
            stepDelay = timer.Add(new Stepper(), 236, 36, 164, 32);
            lblLimit = timer.Add(new TextLabel { Text = "Stop after (clicks)" }, 16, 76, 200, 32);
            stepLimit = timer.Add(new Stepper(), 236, 76, 164, 32);
            tglLimit = timer.Add(new ToggleSwitch(), 412, 80, 44, 24);
            timer.Add(new TextLabel { Text = "Run for (minutes)" }, 16, 116, 210, 32);
            stepRunFor = timer.Add(new Stepper(), 236, 116, 164, 32);
            tglRunFor = timer.Add(new ToggleSwitch(), 412, 120, 44, 24);
            timer.Add(new TextLabel { Text = "Stop at (time)" }, 16, 156, 210, 32);
            stopAtBox = timer.Add(new InputBox { Placeholder = "18:00" }, 236, 156, 164, 32);
            stopAtBox.Box.TextAlign = HorizontalAlignment.Center;
            tglStopAt = timer.Add(new ToggleSwitch(), 412, 160, 44, 24);
            stepDelay.Decimals = 0;
            stepDelay.SetRange(0, 3600);
            stepDelay.StepFn = v => v < 10 ? 1 : v < 60 ? 5 : 30;
            stepRunFor.Decimals = 0;
            stepRunFor.SetRange(1, 1440);
            stepRunFor.StepFn = v => v < 10 ? 1 : v < 60 ? 5 : 15;
            tips.SetToolTip(stepDelay, "Waits this long after Start (or your hotkey) before the first click");
            tips.SetToolTip(stopAtBox, "A clock time like 18:00. If it has already passed today, it means tomorrow.");
            tglRunFor.Changed += (s, e) => UpdateLocks();
            tglStopAt.Changed += (s, e) => UpdateLocks();
            timer.Add(new TextLabel { Text = "Stop when it sees" }, 16, 196, 210, 32);
            btnStopImg = timer.Add(new PillButton { Text = "Pick a picture", Icon = "image" }, 236, 196, 164, 32);
            btnStopImg.FontPx = 11.5f;
            tglStopImg = timer.Add(new ToggleSwitch(), 412, 200, 44, 24);
            tips.SetToolTip(btnStopImg, "Stops the run when this picture shows up on screen (like a \"Full inventory\" popup). Works in every mode.");
            btnStopImg.Pressed += (s, e) => ShowStopImageMenu();
            tglStopImg.Changed += (s, e) =>
            {
                if (applying) return;
                cfg.StopImgOn = tglStopImg.Checked;
                cfg.Save();
                if (cfg.StopImgOn && string.IsNullOrEmpty(cfg.StopImg)) BeginInvoke(new Action(ShowStopImageMenu));
                RefreshClickSummary();
            };

            // ----- humanize (folds up)
            var human = cardHuman = At(pg, new Card { Title = "HUMANIZE", Foldable = true, OpenHeight = 330 }, 0, 824, 472, 330, Theme.Bg);
            human.Add(new InfoLabel { Title = "Mouse moves", Sub = "How it gets to each spot." }, 16, 156, 140, 40);
            segGlide = human.Add(new Segmented("Jump", "Quick", "Natural", "Slow")
            {
                FontPx = 11.5f,
                Tooltips = new[] { "Jumps straight to the spot (fastest)",
                                   "Glides there along a slight curve, quickly",
                                   "Glides like a hand: a gentle curve, slower for far spots",
                                   "Glides slowly and calmly, like someone taking their time" }
            }, 160, 160, 296, 32);
            segGlide.Changed += (s, e) => RefreshClickSummary();
            human.Add(new InfoLabel { Title = "Take short breaks", Sub = "Rests now and then, like a person. Times vary a bit." }, 16, 202, 380, 40);
            tglBreak = human.Add(new ToggleSwitch(), 412, 210, 44, 24);
            human.Add(new TextLabel { Text = "About every (minutes)" }, 16, 248, 210, 32);
            stepBreakEvery = human.Add(new Stepper(), 236, 248, 164, 32);
            human.Add(new TextLabel { Text = "Rest for about (minutes)" }, 16, 286, 210, 32);
            stepBreakFor = human.Add(new Stepper(), 236, 286, 164, 32);
            stepBreakEvery.Decimals = 0; stepBreakEvery.SetRange(1, 1440); stepBreakEvery.StepFn = v => v < 10 ? 1 : v < 60 ? 5 : 15;
            stepBreakFor.Decimals = 1; stepBreakFor.SetRange(0.5, 240); stepBreakFor.StepFn = v => v < 2 ? 0.5 : v < 10 ? 1 : 5;
            tips.SetToolTip(tglBreak, "Pauses the run for a few minutes about every hour (each time a bit different). Breaks don't count toward Run for.");
            tglBreak.Changed += (s, e) => UpdateLocks();
            human.Add(new InfoLabel { Title = "Act more like a person", Sub = "Small random changes to timing and position." }, 16, 32, 380, 40);
            tglHuman = human.Add(new ToggleSwitch(), 412, 40, 44, 24);
            human.Add(new TextLabel { Text = "Timing varies by (± %)" }, 16, 82, 210, 32);
            stepHumanPct = human.Add(new Stepper(), 236, 82, 164, 32);
            human.Add(new TextLabel { Text = "Position varies by (± px)" }, 16, 120, 210, 32);
            stepHumanPx = human.Add(new Stepper(), 236, 120, 164, 32);
            stepHumanPct.Decimals = 0;
            stepHumanPct.SetRange(0, 50);
            stepHumanPct.StepFn = v => 5;
            stepHumanPx.Decimals = 0;
            stepHumanPx.SetRange(0, 50);
            stepHumanPx.StepFn = v => 1;
            tips.SetToolTip(stepHumanPx, "Not used in Follow mouse mode");
            tglHuman.Changed += (s, e) => UpdateLocks();
            tglDouble.Changed += (s, e) => UpdateSpeedHint();
            tglLimit.Changed += (s, e) => UpdateLocks();
            tips.SetToolTip(segButton, "In Sequence mode each point has its own button (Sequence tab)");

            // ----- game window (folds up)
            cardWin = At(pg, new Card { Title = "GAME WINDOW", Foldable = true, OpenHeight = 136 }, 0, 1122, 472, 136, Theme.Bg);
            winInfo = cardWin.Add(new InfoLabel { Title = "Spots follow the game window" }, 16, 38, 300, 40);
            btnLinkWin = cardWin.Add(new PillButton { Text = "Link", Icon = "link" }, 318, 44, 86, 28);
            btnLinkWin.FontPx = 11.5f;
            tglFollowWin = cardWin.Add(new ToggleSwitch(), 412, 46, 44, 24);
            tips.SetToolTip(btnLinkWin, "Click your game window. Do it while the game is where your spots are.");
            tips.SetToolTip(tglFollowWin, "If the game window moves or changes size, every spot moves with it");
            btnLinkWin.Pressed += (s, e) => LinkGameWindow();
            cardWin.Add(new InfoLabel { Title = "Click without moving my mouse", Sub = "Clicks and keys go straight to the game." }, 16, 84, 300, 40);
            btnTestBg = cardWin.Add(new PillButton { Text = "Test", Icon = "play" }, 318, 90, 86, 28);
            btnTestBg.FontPx = 11.5f;
            tglBgClicks = cardWin.Add(new ToggleSwitch(), 412, 92, 44, 24);
            tips.SetToolTip(btnTestBg, "Checks if Autoclicker can see your game while it is behind other windows");
            tips.SetToolTip(tglBgClicks, "Your mouse and keyboard stay free while it runs. Some games ignore clicks sent this way: press Test.");
            btnTestBg.Pressed += (s, e) => TestBackgroundClicks();
            tglBgClicks.Changed += (s, e) =>
            {
                if (applying) return;
                if (tglBgClicks.Checked && string.IsNullOrEmpty(cfg.WinApp))
                {
                    // it needs to know the game's window: link it first
                    BeginInvoke(new Action(() =>
                    {
                        LinkGameWindow();
                        bool on = !string.IsNullOrEmpty(cfg.WinApp);
                        applying = true; tglBgClicks.Checked = on; applying = false;
                        if (on) { cfg.BgClicks = true; cfg.Save(); RefreshClickSummary(); }
                    }));
                    return;
                }
                cfg.BgClicks = tglBgClicks.Checked;
                cfg.Save();
                RefreshClickSummary();
                if (cfg.BgClicks) Flash("Not every game takes these clicks. Press Test with your game open to check.", 4500);
            };
            tglFollowWin.Changed += (s, e) =>
            {
                if (applying) return;
                if (tglFollowWin.Checked && string.IsNullOrEmpty(cfg.WinApp)) { BeginInvoke(new Action(LinkGameWindow)); return; }
                cfg.FollowWin = tglFollowWin.Checked;
                cfg.Save();
                UpdateWinInfo();
                RefreshClickSummary();
            };

            BuildClickExtras();

            stepLimit.SetRange(1, 10000000);
            stepLimit.Decimals = 0;
            stepLimit.StepFn = v => v < 10 ? 1 : v < 100 ? 10 : v < 1000 ? 100 : 1000;

            // Fitts's law: a row's label is part of its switch's target, so the whole row flips it
            Action<Card, string, ToggleSwitch> tie = (card, text, t) =>
            {
                foreach (Control c in card.Controls)
                {
                    var tl = c as TextLabel; var il = c as InfoLabel;
                    if (tl != null && tl.Text == text) { tl.IsLink = true; tl.Pressed += (s, e) => { if (!t.Locked) t.Checked = !t.Checked; }; }
                    else if (il != null && il.Title == text) { il.Tappable = true; il.Pressed += (s, e) => { if (!t.Locked) t.Checked = !t.Checked; }; }
                }
            };
            tie(cardSpeed, "Random", tglSpeedRange);
            tie(cardOpt, "Double click", tglDouble);
            tie(cardOpt, "Hold each click (seconds)", tglHold);
            tie(cardTimer, "Run for (minutes)", tglRunFor);
            tie(cardTimer, "Stop at (time)", tglStopAt);
            tie(cardTimer, "Stop when it sees", tglStopImg);
            tie(cardHuman, "Act more like a person", tglHuman);
            tie(cardHuman, "Take short breaks", tglBreak);
            tie(cardWin, "Spots follow the game window", tglFollowWin);
            tie(cardWin, "Click without moving my mouse", tglBgClicks);
            lblLimit.IsLink = true;
            lblLimit.Pressed += (s, e) => { if (!tglLimit.Locked) tglLimit.Checked = !tglLimit.Checked; };

            // fold state is remembered; summaries follow every change
            var folds = new[] { cardOpt, cardTimer, cardHuman, cardWin };
            for (int i = 0; i < folds.Length; i++)
            {
                int bit = 1 << i;
                folds[i].Folded = (cfg.ClickFolds & bit) != 0;
                folds[i].FoldChanged += (s, e) =>
                {
                    cfg.ClickFolds = ((Card)s).Folded ? cfg.ClickFolds | bit : cfg.ClickFolds & ~bit;
                    cfg.Save();
                    LayoutClickPage();
                };
            }
            foreach (var st in new[] { stepHold, stepDelay, stepLimit, stepRunFor, stepHumanPct, stepHumanPx, stepBreakEvery, stepBreakFor })
                st.ValueChanged += (s, e) => RefreshClickSummary();
            foreach (var t in new[] { tglDouble, tglHold, tglLimit, tglRunFor, tglStopAt, tglHuman, tglBreak })
                t.Changed += (s, e) => RefreshClickSummary();
            segButton.Changed += (s, e) => RefreshClickSummary();
            stopAtBox.Box.TextChanged += (s, e) => RefreshClickSummary();
        }

        bool Fits(Template t)
        {
            var a = PictureArea(t);
            return t.W <= a.Width && t.H <= a.Height;
        }

        /// <summary>Where a picture is looked for: the tab's area, cut down to the picture's own box if it has one.</summary>
        Rectangle PictureArea(Template t)
        {
            var a = SearchArea();
            var own = t == null ? Rectangle.Empty : cfg.Opt(t.Name).Area;
            if (own.IsEmpty) return a;
            if (LookKey() == "window") return own;   // the window moves: checked on every look while it runs
            var both = Rectangle.Intersect(a, own);
            return both.Width > 0 && both.Height > 0 ? both : Rectangle.Empty;
        }

        bool InView(Template t)
        {
            string g = cfg.ImgGroup ?? "";
            if (g == FolderBar.AllKey) return !Template.IsHidden(t.Group);   // All pictures: every folder at once
            return string.Equals(t.Group, g, StringComparison.OrdinalIgnoreCase);   // like a folder on your PC: only what's right in it
        }

        bool ActiveForSearch(Template t) { return cfg.IsImgOn(t.Name) && t.Group != Template.HiddenGroup && Fits(t); }

        int ActiveTargetCount() { return targets.Count(ActiveForSearch); }

        string CaptureTarget(bool forStep = false)
        {
            if (ClickEngine.IsRunning) return null;
            Bitmap crop = null;
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap c;
                var rr = PickOverlay.PickRegion("Drag a box around what to find. Or click once to pick a color.     Esc to cancel", true, out c);
                crop = c;
                return rr;
            });
            if (!r.HasValue || crop == null) return null;
            try
            {
                Directory.CreateDirectory(Template.Folder);
                string name;
                if (crop.Width == 1 && crop.Height == 1)
                    name = "Color " + (crop.GetPixel(0, 0).ToArgb() & 0xFFFFFF).ToString("X6");
                else
                {
                    int n = 1;
                    while (File.Exists(Path.Combine(Template.Folder, "Target " + n + ".png"))
                           || targets.Any(t => string.Equals(t.Name, "Target " + n, StringComparison.OrdinalIgnoreCase))) n++;
                    name = "Target " + n;
                }
                string destDir = AddFolder();
                crop.Save(Path.Combine(destDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                if (forStep) { cfg.SetImgOn(name, false); }   // only for the macro, not for Find image
                else { cfg.SetImgOn(name, true); segMode.SelectedIndex = 3; }
                RefreshTargets();
                Flash("Saved \"" + name + "\". Rename it in the folder if you like");
                CollectSettings(); cfg.Save();
                return name;
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); return null; }
            finally { crop.Dispose(); }
        }

        // ----- image folders / groups

        /// <summary>Where a row's menu opens: at the mouse, or under the row when opened from the keyboard.</summary>
        static Point MenuPoint(Control row)
        {
            var p = row.PointToClient(Cursor.Position);
            return row.ClientRectangle.Contains(p) ? p : new Point(Theme.S(40), row.Height);
        }

        ContextMenuStrip DarkMenu()
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);   // menus are made each time: free them after
            return m;
        }

        void AddItem(ContextMenuStrip m, string text, Action act, bool on = true, bool bold = false)
        {
            var it = new ToolStripMenuItem(text) { Enabled = on, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            if (bold) it.Font = Theme.F(12.5f, true);
            if (act != null) it.Click += (s, e) => BeginInvoke(act);
            m.Items.Add(it);
        }

        /// <summary>Opens a folder ("" = the top, FolderBar.AllKey = every picture).</summary>
        void SelectGroup(string g)
        {
            g = g ?? "";
            bool changed = g != (cfg.ImgGroup ?? "");
            cfg.ImgGroup = g;
            cfg.Save();
            RefreshTargets();
            if (changed && tileGrid != null) tileGrid.ScrollHome();
        }

        static string CleanFolderName(string n)
        {
            if (string.IsNullOrWhiteSpace(n)) return null;
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            foreach (var c in new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) n = n.Replace(c.ToString(), "");
            n = n.Trim().Trim('.');
            if (n.Length == 0 || string.Equals(n, Template.HiddenGroup, StringComparison.OrdinalIgnoreCase)) return null;
            return n.Length > 40 ? n.Substring(0, 40) : n;
        }

        /// <summary>
        /// Asks for a folder name and makes it inside the folder you're in (you stay there and see it as a tile).
        /// With <paramref name="move"/> set, that picture moves into it.
        /// </summary>
        void NewFolder(Template move)
        {
            string here = cfg.ImgGroup ?? "";
            if (here == FolderBar.AllKey || Template.IsHidden(here)) here = "";
            if (here.Length > 0 && here.Split('\\').Length >= Template.MaxDepth) { Flash("Folders can go " + Template.MaxDepth + " deep. Make this one higher up."); return; }
            string raw = PromptForm.Ask(this, "New folder", "Folder name, like Farm", "");
            string name = CleanFolderName(raw);
            if (name == null) { if (raw != null) Flash("That folder name can't be used"); return; }
            string key = here.Length == 0 ? name : here + "\\" + name;
            bool existed = Directory.Exists(Template.DirOf(key));
            try { Directory.CreateDirectory(Template.DirOf(key)); }
            catch (Exception ex) { Flash("Couldn't make the folder: " + ex.Message); return; }
            if (move != null) { MoveTarget(move, key); Flash("Moved \"" + move.Name + "\" to " + name); return; }
            if (cfg.ImgGroup == FolderBar.AllKey || Template.IsHidden(cfg.ImgGroup ?? "")) SelectGroup(here);
            else RefreshTargets();
            Flash(existed ? "There's already a folder named \"" + name + "\" here" : "Made \"" + name + "\". Drag pictures onto it, or click it to open it.");
        }

        void MoveTarget(Template t, string group)
        {
            try
            {
                string destDir = Template.DirOf(group);
                Directory.CreateDirectory(destDir);
                string dest = Path.Combine(destDir, Path.GetFileName(t.Path));
                if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(t.Path), StringComparison.OrdinalIgnoreCase)) return;
                if (File.Exists(dest))
                {
                    string baseN = Path.GetFileNameWithoutExtension(dest), ext = Path.GetExtension(dest);
                    int k = 2;
                    while (File.Exists(dest)) dest = Path.Combine(destDir, baseN + " (" + k++ + ")" + ext);
                }
                File.Move(t.Path, dest);
                string newName = Path.GetFileNameWithoutExtension(dest);
                bool renamed = newName != t.Name;
                if (renamed) CopyPictureSettings(t.Name, newName);   // a picture with its name was there: it keeps its own settings
                RefreshTargets();
                cfg.Save();
                if (detT == t) ReopenDetails(dest);
                if (renamed) Flash("A picture named \"" + t.Name + "\" was already there, so this one is now \"" + newName + "\"");
            }
            catch (Exception ex) { Flash("Couldn't move the picture: " + ex.Message); }
        }

        void OpenImagesFolder()
        {
            try
            {
                Directory.CreateDirectory(Template.Folder);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Template.Folder + "\"");
            }
            catch (Exception ex) { Flash("Couldn't open the folder: " + ex.Message); }
        }

        void BuildSettingsPage(Control pg)
        {
            var sb = At(pages[TabSettings], new InputBox { Placeholder = "Search settings (theme, hotkey, update...)" }, 0, 0, 472, 34, Theme.Bg);
            setSearch = sb.Box;
            setSearch.TextChanged += (s, e) => SearchSettings(false);
            setSearch.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SearchSettings(true); } };
            tips.SetToolTip(sb, "Type to jump to a setting. Enter goes to the next match.");
            const float lookExtra = 10;    // the App icon row (+44) less the theme row, shorter than the old picker (-34)
            var look = At(pg, new Card { Title = "LOOK" }, 0, 0, 472, 258 + lookExtra, Theme.Bg);
            look.Add(new TextLabel { Text = "Theme" }, 16, 36, 80, 44);
            themeDrop = look.Add(new ThemeDrop(), 96, 36, 360, 44);
            themeDrop.SelectedIndex = cfg.ThemeIdx;
            themeDrop.Pressed += (s, e) => ShowThemeTable();
            tips.SetToolTip(themeDrop, "Pick a theme. Each one comes with its accent (you can change it below).");
            look.Add(new TextLabel { Text = "Accent" }, 16, 92, 80, 32);
            segAccent = look.Add(new AccentPicker { AccessibleName = "Accent" }, 96, 92, 360, 32);
            segAccent.SelectedIndex = Math.Max(0, Math.Min(Theme.Accents.Length - 1, cfg.Accent));
            segAccent.Changed += (s, e) => ApplyAccent(segAccent.SelectedIndex);
            look.Add(new TextLabel { Text = "Light mode" }, 16, 136, 80, 32);
            segThemeAuto = look.Add(new Segmented("My pick", "Like Windows", "Light by day")
            {
                FontPx = 11.5f,
                Tooltips = new[] { "Always the theme you picked above",
                                   "Light when Windows is in light mode, your theme when it's dark",
                                   "Light from 7:00 to 19:00, your theme at night" }
            }, 96, 136, 360, 32);
            segThemeAuto.Changed += (s, e) => { if (applying) return; cfg.ThemeAuto = segThemeAuto.SelectedIndex; cfg.Save(); RefreshTheme(); };
            look.Add(new TextLabel { Text = "App size" }, 16, 178, 80, 32);
            stepZoom = look.Add(new Stepper { Decimals = 0, StepFn = v => ZoomStep, Suffix = "%", FontPx = 13f, AccessibleNameText = "App size" }, 96, 178, 140, 32);
            stepZoom.SetRange(Settings.ZoomMin, Settings.ZoomMax);
            stepZoom.ValueChanged += (s, e) => { if (!applying) SetZoom((int)stepZoom.Value); };
            var zoomReset = look.Add(new PillButton { Text = "100%", FontPx = 12f }, 244, 178, 64, 32);
            zoomReset.Pressed += (s, e) => SetZoom(100);
            look.Add(new TextLabel { Text = "Or Ctrl + scroll over the window", TextFont = Theme.F(11f), Color = Theme.Faint, Wrap = true }, 316, 176, 140, 36);
            tips.SetToolTip(stepZoom, "How big the whole app is. Ctrl + scroll over the window, or Ctrl + plus / minus, does it too.");
            tips.SetToolTip(zoomReset, "Back to normal size (Ctrl + 0)");
            BuildIconRow(look, 220);

            var bg = At(pg, new Card { Title = "BACKGROUND" }, 0, 270, 472, 174, Theme.Bg);
            bgInfo = bg.Add(new InfoLabel { Title = "Keep running in the tray", Sub = "Closing the window keeps your hotkeys working." }, 16, 34, 380, 40);
            tglBackground = bg.Add(new ToggleSwitch(), 412, 42, 44, 24);
            bg.Add(new InfoLabel { Title = "Hide window while clicking", Sub = "Tucks into the tray when clicking starts." }, 16, 78, 380, 40);
            tglHide = bg.Add(new ToggleSwitch(), 412, 86, 44, 24);
            bg.Add(new InfoLabel { Title = "Start with Windows", Sub = StoreApp.IsStore ? "Opens Windows Settings > Startup to switch it." : "Opens quietly in the tray when you sign in." }, 16, 122, 380, 40);
            tglStartup = bg.Add(new ToggleSwitch(), 412, 130, 44, 24);

            var win = At(pg, new Card { Title = "WINDOW" }, 0, 456, 472, 86, Theme.Bg);
            win.Add(new InfoLabel { Title = "Always on top", Sub = "Keep this window above other apps." }, 16, 34, 380, 40);
            tglTop = win.Add(new ToggleSwitch(), 412, 42, 44, 24);

            var snd = At(pg, new Card { Title = "SOUNDS" }, 0, 554, 472, 128, Theme.Bg);
            snd.Add(new InfoLabel { Title = "Image found", Sub = "A soft ping when Find image spots something." }, 16, 34, 380, 40);
            tglSoundFound = snd.Add(new ToggleSwitch(), 412, 42, 44, 24);
            snd.Add(new InfoLabel { Title = "Finished", Sub = "A chime when a limit or timer ends the run." }, 16, 78, 380, 40);
            tglSoundDone = snd.Add(new ToggleSwitch(), 412, 86, 44, 24);

            int slotRows = 36 * (Settings.OldSlotCount - 4) + 36;   // room for 8 macro rows (and the session row); LayoutSlotKeyRows fits it to your macros
            var hk = cardHotkeys = At(pg, new Card { Title = "HOTKEYS (WORK EVERYWHERE, EVEN IN GAMES)" }, 0, 694, 472, 396 + slotRows, Theme.Bg);
            hk.Add(new TextLabel { Text = "Start / Stop" }, 16, 38, 220, 30);
            kcStart = hk.Add(new KeyCapture(), 316, 38, 140, 30);
            hk.Add(new TextLabel { Text = "Set fixed spot to mouse" }, 16, 74, 220, 30);
            kcFixed = hk.Add(new KeyCapture(), 316, 74, 140, 30);
            hk.Add(new TextLabel { Text = "Add mouse spot to sequence" }, 16, 110, 240, 30);
            kcAdd = hk.Add(new KeyCapture(), 316, 110, 140, 30);
            hk.Add(new TextLabel { Text = "Pause / Resume" }, 16, 146, 240, 30);
            kcPause = hk.Add(new KeyCapture(), 316, 146, 140, 30);
            hk.Add(new TextLabel { Text = "Record a new macro" }, 16, 182, 240, 30);
            kcRecord = hk.Add(new KeyCapture(), 316, 182, 140, 30);
            tips.SetToolTip(kcRecord, "Starts recording from anywhere, into an empty macro. Press it again (or Esc) to stop.");
            hk.Add(new TextLabel { Text = "Next saved session" }, 16, 218, 240, 30);
            kcSession = hk.Add(new KeyCapture(), 316, 218, 140, 30);
            tips.SetToolTip(kcSession, "Loads your saved sessions one after another (A to Z), even from inside a game. Not while a run is going.");
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                lblSlotKey[k] = hk.Add(new TextLabel(), 16, 254 + 36 * k, 290, 30);
                kcSlot[k] = hk.Add(new KeyCapture(), 316, 254 + 36 * k, 140, 30);
                tips.SetToolTip(kcSlot[k], "Plays this macro from anywhere, whatever mode you're in. Press it again to stop.");
            }
            hkHint = hk.Add(new TextLabel { Text = "Click one, then press a key or Mouse 4/5. Esc cancels, Backspace clears.", TextFont = Theme.F(11.5f), Color = Theme.Faint }, 16, 364 + slotRows, 440, 22);
            foreach (var kc in AllKeyCaptures())
            {
                kc.Namer = Settings.KeyName;
                var me = kc;
                kc.CaptureStarted += (s, e) =>
                {
                    if (capturing != null && capturing != me) capturing.Capturing = false;
                    capturing = me;
                };
            }

            var wr = At(pg, new Card { Title = "WHILE RUNNING" }, 0, 1102 + slotRows, 472, 390, Theme.Bg);
            wr.Add(new InfoLabel { Title = "Pause when another app is in front", Sub = "Off: it keeps clicking everywhere, the desktop too." }, 16, 34, 380, 40);
            tglAway = wr.Add(new ToggleSwitch(), 412, 42, 44, 24);
            wr.Add(new InfoLabel { Title = "Status badge on top of the game", Sub = "Shows the step, round or count while it runs." }, 16, 78, 380, 40);
            tglOverlay = wr.Add(new ToggleSwitch(), 412, 86, 44, 24);
            wr.Add(new TextLabel { Text = "Badge position", TextFont = Theme.F(12.5f), Color = Theme.Muted }, 16, 126, 150, 30);
            segOverlayPos = wr.Add(new Segmented("Top left", "Top middle", "Top right") { FontPx = 11.5f }, 176, 124, 280, 32);
            tglAway.Changed += (s, e) => SetPauseAway(tglAway.Checked);
            tips.SetToolTip(tglAway, "On: alt-tab away and it waits. Come back and it continues.");
            tglOverlay.Changed += (s, e) => { cfg.Overlay = tglOverlay.Checked; segOverlayPos.Locked = !cfg.Overlay; cfg.Save(); };
            segOverlayPos.Changed += (s, e) => { cfg.OverlayPos = segOverlayPos.SelectedIndex; cfg.Save(); };
            tips.SetToolTip(tglOverlay, "Works in windowed and borderless games. Exclusive fullscreen hides it.");
            wr.Add(new InfoLabel { Title = "Emergency stop (failsafe)", Sub = "Push the mouse into the top-left corner to stop instantly." }, 16, 166, 380, 40);
            tglFailsafe = wr.Add(new ToggleSwitch(), 412, 174, 44, 24);
            tglFailsafe.Changed += (s, e) => { cfg.Failsafe = tglFailsafe.Checked; cfg.Save(); };
            tips.SetToolTip(tglFailsafe, "Works even if your hotkey stops responding. Keep your click spots away from that exact corner.");
            wr.Add(new InfoLabel { Title = "Crash guard for fast macros", Sub = "Caps speed at 200 clicks a second, stops if the app freezes." }, 16, 210, 380, 40);
            tglRapidGuard = wr.Add(new ToggleSwitch(), 412, 218, 44, 24);
            tglRapidGuard.Changed += (s, e) => { cfg.RapidGuard = tglRapidGuard.Checked; cfg.Save(); };
            tips.SetToolTip(tglRapidGuard, "Keeps super fast macros from flooding Windows and freezing the app or the game. A step that goes wrong is skipped (5 in a row stop the run). Turn off only if you need more than 200 clicks a second.");
            wr.Add(new InfoLabel { Title = "Stop when the game closes", Sub = "Off: it keeps going when a window closes." }, 16, 254, 380, 40);
            tglGameClosed = wr.Add(new ToggleSwitch(), 412, 262, 44, 24);
            tglGameClosed.Changed += (s, e) => { cfg.StopGameClosed = tglGameClosed.Checked; cfg.Save(); };
            tips.SetToolTip(tglGameClosed, "On: if the game quits or crashes, the run stops too. It watches the window that is in front once the run starts, or your linked game when it clicks in the background.");
            wr.Add(new InfoLabel { Title = "Pause when I use the mouse", Sub = "Move the mouse yourself and it waits. Let go and it goes on." }, 16, 298, 380, 40);
            tglTouch = wr.Add(new ToggleSwitch(), 412, 306, 44, 24);
            tglTouch.Changed += (s, e) => { cfg.PauseOnTouch = tglTouch.Checked; cfg.Save(); };
            tips.SetToolTip(tglTouch, "Not used in Follow mouse mode, where you move the mouse on purpose.");
            wr.Add(new InfoLabel { Title = "Keep the PC awake", Sub = "No sleep and no screen off while it runs." }, 16, 342, 380, 40);
            tglKeepAwake = wr.Add(new ToggleSwitch(), 412, 350, 44, 24);
            tglKeepAwake.Changed += (s, e) => { cfg.KeepAwake = tglKeepAwake.Checked; cfg.Save(); };
            tips.SetToolTip(tglKeepAwake, "Long runs keep going overnight: Windows won't sleep or turn the screen off until the run ends. Your usual power settings come back after.");

            BuildAutomaticCard(pg, 1504 + slotRows);
            var auto = At(pg, new Card { Title = "SESSIONS" }, 0, 1778 + slotRows, 472, 86, Theme.Bg);
            auto.Add(new InfoLabel { Title = "Auto-load linked sessions", Sub = "Loads a session when its linked app comes to the front." }, 16, 34, 380, 40);
            tglAutoLoad = auto.Add(new ToggleSwitch(), 412, 42, 44, 24);

            var data = At(pg, new Card { Title = "BACKUP" }, 0, 1876 + slotRows, 472, 130, Theme.Bg);
            data.Add(new InfoLabel { Title = "Back up everything", Sub = "Sessions, pictures and settings in one file." }, 16, 34, 240, 40);
            autoBackupInfo = data.Add(new InfoLabel { Title = "Back up by itself every day", Sub = "" }, 16, 78, 380, 40);
            tglAutoBackup = data.Add(new ToggleSwitch(), 412, 86, 44, 24);
            tglAutoBackup.Changed += (s, e) => { if (applying) return; cfg.AutoBackup = tglAutoBackup.Checked; cfg.Save(); if (cfg.AutoBackup) AutoBackupIfDue(); };
            tips.SetToolTip(tglAutoBackup, "Once a day it saves a backup in the Backups folder and keeps the last 7. Restore shows them first.");
            UpdateBackupInfo();
            btnBackup = data.Add(new PillButton { Text = "Back up", Icon = "down" }, 258, 40, 96, 30);
            btnRestore = data.Add(new PillButton { Text = "Restore", Icon = "undo" }, 360, 40, 96, 30);
            btnBackup.FontPx = btnRestore.FontPx = 12f;
            btnBackup.Pressed += (s, e) => BackupAll();
            btnRestore.Pressed += (s, e) => ShowRestoreMenu();
            tips.SetToolTip(btnBackup, "Saves a .zip you can keep, or move to another PC");
            tips.SetToolTip(btnRestore, "Loads a backup (your daily ones are listed first). Your current data is backed up first, just in case.");

            BuildPortableCard(pg, 2018 + slotRows);
            var upd = At(pg, new Card { Title = "UPDATES & HELP" }, 0, 2116 + slotRows, 472, 244, Theme.Bg);
            var updInfo = upd.Add(new InfoLabel { Title = "Check for updates", Sub = "Always asks first. Never stops a run." }, 16, 34, 200, 40);
            segUpdateEvery = upd.Add(new Segmented("30 min", "1 hour", "1 day", "Never") { FontPx = 11.5f }, 216, 38, 240, 32);
            segUpdateEvery.Changed += (s, e) =>
            {
                if (applying) return;
                cfg.UpdateEvery = segUpdateEvery.SelectedIndex;
                cfg.AutoUpdate = cfg.UpdateEvery != 3;
                cfg.Save();
                SyncBgCheck();
            };
            lblVersion = upd.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, IsLink = true }, 16, 82, 206, 30);
            btnLogs = upd.Add(new PillButton { Text = "Open logs", Icon = "folder" }, 224, 82, 100, 30);
            btnLogs.FontPx = 12f;
            btnLogs.Pressed += (s, e) => Log.OpenFolder();
            tips.SetToolTip(btnLogs, "If something goes wrong, the details are saved here. Send the newest file to get it fixed.");
            btnCheckNow = upd.Add(new PillButton { Text = "Check now", Icon = "down" }, 330, 82, 126, 30);
            tips.SetToolTip(lblVersion, "Open " + AppInfo.Name + " on GitHub");
            lblVersion.Pressed += (s, e) => { try { System.Diagnostics.Process.Start(pendingUpdate != null ? pendingUpdate.Page : AppInfo.RepoUrl); } catch { } };
            btnCheckNow.Pressed += (s, e) =>
            {
                if (pendingUpdate != null) ShowUpdate();
                else CheckForUpdate(true);
            };
            btnReport = upd.Add(new PillButton { Text = "Report a bug", Icon = "link" }, 16, 118, 140, 30);
            btnReport.FontPx = 12f;
            btnReport.Pressed += (s, e) => ReportBug();
            tips.SetToolTip(btnReport, "Opens a GitHub issue with your log. Asks first.");
            btnChangelog = upd.Add(new PillButton { Text = "Changelog", Icon = "list" }, 162, 118, 120, 30);
            btnChangelog.FontPx = 12f;
            btnChangelog.Pressed += (s, e) => ShowChangelog();
            tips.SetToolTip(btnChangelog, "What changed in every version");
            upd.Add(new TextLabel { Text = "F1: tutorial", TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Far }, 290, 118, 166, 30);
            var bgCheckInfo = upd.Add(new InfoLabel { Title = "Check when it's closed", Sub = "A Windows task checks on this schedule and notifies you." }, 16, 154, 380, 40);
            tglBgCheck = upd.Add(new ToggleSwitch(), 412, 162, 44, 24);
            tglBgCheck.Changed += (s, e) =>
            {
                if (applying) return;
                cfg.BgCheck = tglBgCheck.Checked;
                cfg.Save();
                SyncBgCheck();
            };
            if (AppInfo.PortableDir != null) bgCheckInfo.Visible = tglBgCheck.Visible = false;   // a portable copy leaves no trace
            if (StoreApp.IsStore)   // the Microsoft Store does the updates
            {
                bgCheckInfo.Visible = tglBgCheck.Visible = segUpdateEvery.Visible = false;
                updInfo.Sub = "The Microsoft Store keeps it up to date.";
                btnCheckNow.Text = "Store updates";
                tips.SetToolTip(btnCheckNow, "Opens Downloads and updates in the Microsoft Store");
            }
            upd.Add(new TextLabel
            {
                Text = "Privacy: " + AppInfo.Name + " only goes online to check GitHub for updates, and when you press Report a bug. It never sends your keys, clicks or screen anywhere.",
                TextFont = Theme.F(11.5f), Color = Theme.Faint, Wrap = true, VAlign = StringAlignment.Near
            }, 16, 200, 440, 36);

            tglBackground.Changed += (s, e) => { cfg.Background = tglBackground.Checked; cfg.Save(); };
            tglHide.Changed += (s, e) => { cfg.HideWhileClicking = tglHide.Checked; cfg.Save(); };
            tglStartup.Changed += (s, e) => Startup.Set(tglStartup.Checked);
            tglTop.Changed += (s, e) => SetTopMost(tglTop.Checked);
            tglSoundFound.Changed += (s, e) => { cfg.SoundFound = tglSoundFound.Checked; cfg.Save(); if (tglSoundFound.Checked && !applying) PlaySound(sndFound); };
            tglSoundDone.Changed += (s, e) => { cfg.SoundDone = tglSoundDone.Checked; cfg.Save(); if (tglSoundDone.Checked && !applying) PlaySound(sndDone); };
            tglAutoLoad.Changed += (s, e) => { cfg.AutoLoad = tglAutoLoad.Checked; cfg.Save(); };

            // everything below the Look card moves down to make room for its App icon row
            foreach (Control c in pg.Controls) if (c != look) c.Top += Theme.S(lookExtra);
        }

        static readonly Dictionary<string, string> SearchWords = new Dictionary<string, string>
        {
            { "LOOK", "theme dark light mode color colour accent text size app size zoom resize font bigger larger smaller scale day night windows app icon thumbnail logo taskbar shortcut" },
            { "BACKGROUND", "tray startup start with windows boot hide minimize" },
            { "WINDOW", "always on top pin" },
            { "SOUNDS", "sound ping chime audio beep" },
            { "HOTKEYS", "hotkey keys shortcut key f6 f7 f8 f9 record macro play slot session next cycle switch" },
            { "WHILE RUNNING", "pause away alt tab badge overlay status failsafe emergency stop corner crash game closes mouse touch sleep awake screen off power overnight" },
            { "AUTOMATIC", "stuck frozen disconnect rescue reconnect watchdog screen not changing miss missed snapshot what it saw battery laptop charger unplug power low battery" },
            { "SESSIONS", "auto load linked session" },
            { "BACKUP", "backup restore export save zip copy move pc daily automatic auto every day" },
            { "PORTABLE", "portable usb stick copy folder next to exe" },
            { "UPDATES", "update updates version logs log bug report changelog privacy github tutorial help closed background task notification skip" },
        };

        /// <summary>Settings search: outlines every card that matches and scrolls to it (Enter: next match).</summary>
        void SearchSettings(bool next)
        {
            string q = setSearch.Text.Trim().ToLowerInvariant();
            var cards = setScroll.Content.Controls.OfType<Card>().OrderBy(c => c.Top).ToList();
            var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hits = new List<Card>();
            foreach (var c in cards)
            {
                var sb = new System.Text.StringBuilder(c.Title).Append(' ');
                foreach (var kv in SearchWords) if (c.Title.StartsWith(kv.Key, StringComparison.Ordinal)) sb.Append(kv.Value).Append(' ');
                foreach (Control k in c.Controls)
                {
                    var tl = k as TextLabel; if (tl != null) sb.Append(tl.Text).Append(' ');
                    var il = k as InfoLabel; if (il != null) sb.Append(il.Title).Append(' ').Append(il.Sub).Append(' ');
                    var pb = k as PillButton; if (pb != null) sb.Append(pb.Text).Append(' ');
                    var sg = k as Segmented; if (sg != null) sb.Append(string.Join(" ", sg.Items)).Append(' ');
                }
                string hay = sb.ToString().ToLowerInvariant();
                bool hit = words.Length > 0 && words.All(w => hay.Contains(w));
                c.Found = hit;
                if (hit) hits.Add(c);
            }
            if (words.Length == 0) { searchHit = -1; return; }
            if (hits.Count == 0) { Flash("No setting matches \"" + setSearch.Text.Trim() + "\""); return; }
            searchHit = next ? (searchHit + 1) % hits.Count : 0;
            setScroll.ScrollToTop(hits[searchHit], Theme.S(40));
        }

        /// <summary>
        /// Gives every control a name a screen reader can say: a button's text, an icon button's purpose,
        /// or for switches, number boxes and choices, the label on the same line. Tooltips become descriptions.
        /// </summary>
        void NameControls(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (string.IsNullOrEmpty(c.AccessibleName))
                {
                    string name = null;
                    var pb = c as PillButton;
                    var ib = c as IconButton;
                    var tl = c as TextLabel;
                    if (pb != null) name = !string.IsNullOrEmpty(pb.Text) ? pb.Text : tips.GetToolTip(pb);
                    else if (ib != null)
                        name = ib.Glyph == IconButton.Kind.Close ? "Close" : ib.Glyph == IconButton.Kind.Minimize ? "Minimize"
                             : ib.Glyph == IconButton.Kind.Pin ? "Always on top" : ib.Glyph == IconButton.Kind.Mini ? "Mini mode"
                             : ib.Glyph == IconButton.Kind.Help ? "Tutorial" : ib.Glyph == IconButton.Kind.Search ? "Quick search" : "Expand";
                    else if (tl != null && tl.IsLink) name = tl.Text;
                    else if (c is ToggleSwitch || c is Stepper || c is Segmented || c is KeyCapture || c is InputBox)
                        name = LabelFor(c);
                    if (!string.IsNullOrEmpty(name))
                    {
                        var sk = c as SkControl;
                        if (sk != null) sk.AccessibleNameText = name; else c.AccessibleName = name;
                        var ibx = c as InputBox;
                        if (ibx != null) ibx.Box.AccessibleName = name;
                    }
                }
                if (c is PillButton || c is IconButton) c.AccessibleRole = AccessibleRole.PushButton;
                string tip = tips.GetToolTip(c);
                if (!string.IsNullOrEmpty(tip) && string.IsNullOrEmpty(c.AccessibleDescription)) c.AccessibleDescription = tip;
                if (c.HasChildren) NameControls(c);
            }
        }

        /// <summary>The text label on the same line, to the left of a control.</summary>
        static string LabelFor(Control c)
        {
            if (c.Parent == null) return null;
            Control best = null;
            foreach (Control k in c.Parent.Controls)
            {
                if (k == c || k.Right > c.Left + 4) continue;
                if (k.Bottom <= c.Top || k.Top >= c.Bottom) continue;
                if (!(k is TextLabel) && !(k is InfoLabel)) continue;
                if (best == null || k.Right > best.Right) best = k;
            }
            var il = best as InfoLabel;
            if (il != null) return il.Title;
            var tl = best as TextLabel;
            if (tl != null) return tl.Text;
            var ib = c as InputBox;
            return ib != null ? ib.Placeholder : null;
        }

        IEnumerable<KeyCapture> AllKeyCaptures()
        {
            yield return kcStart; yield return kcFixed; yield return kcAdd; yield return kcPause; yield return kcRecord; yield return kcSession;
            if (kcPic != null) yield return kcPic;
            foreach (var k in kcSlot) yield return k;
        }

        // ----- run history

        TableView histTable;
        TextBox histFilter;
        InputBox histFilterBox;
        Card histCard, statFoot;
        ScrollPanel statScroll;
        Segmented segHistView;
        ChipBar histChips;
        ChartView[] histCharts;

        static string FormatMinutes(double m)
        {
            if (m < 1 && m > 0) return (int)Math.Round(m * 60) + "s";
            if (m < 60) return ((int)Math.Round(m)) + "m";
            return (m / 60).ToString(m < 600 ? "0.#" : "0", CultureInfo.CurrentCulture) + "h";
        }

        /// <summary>Charts view: slicers + 4 charts. Table view: filter box + table. The card grows to fit.</summary>
        void LayoutHistory()
        {
            if (histCard == null) return;
            bool charts = segHistView.SelectedIndex == 0;
            int chipsH = Math.Max(26, (int)Math.Ceiling(histChips.Needed / Theme.Scale));
            histChips.Height = Theme.S(chipsH);
            int y = 78 + chipsH + 12;
            foreach (var c in histCharts) c.Visible = charts;
            histFilterBox.Visible = histTable.Visible = !charts;
            Action<Control, int, int> at = (c, top, h) => c.SetBounds(c.Left, Theme.S(top), c.Width, Theme.S(h));
            if (charts)
            {
                int[] hs = { 210, 210, 236, 210 };
                for (int i = 0; i < histCharts.Length; i++) { at(histCharts[i], y, hs[i]); y += hs[i] + 10; }
            }
            else
            {
                at(histFilterBox, y, 32); y += 40;
                at(histTable, y, 290); y += 300;
            }
            at(lblHistCount, y, 30); at(btnHistExport, y, 30); at(btnHistClear, y, 30);
            y += 42;
            at(histCard, 340, y);
            at(heatCard, 340 + y + 12, HeatCardH);
            at(statFoot, 340 + y + 12 + HeatCardH + 12, 68);
            statScroll.ContentHeight = 340 + y + 12 + HeatCardH + 12 + 68;
        }
        Segmented segHistRange;
        TextLabel lblHistCount;
        PillButton btnHistExport, btnHistClear;
        List<RunRecord> histAll;
        bool histClearArmed;
        DateTime runStarted;
        string runWhat = "";
        bool runIsTest;

        void RefreshHistory()
        {
            if (histTable == null || tabs.SelectedIndex != TabStats) return;   // only kept up to date while you look at it
            if (histAll == null) histAll = History.Load();
            // session slicer items: most played first
            histChips.SetItems(histAll.GroupBy(r => SessionLabel(r)).OrderByDescending(gr => gr.Sum(r => r.Ms)).Select(gr => gr.Key).Take(12));
            bool charts = segHistView.SelectedIndex == 0;
            string q = charts ? "" : (histFilter.Text ?? "").Trim();
            int range = segHistRange.SelectedIndex;
            DateTime from = range == 0 ? DateTime.Today : range == 1 ? DateTime.Today.AddDays(-6) : range == 2 ? DateTime.Today.AddDays(-29) : DateTime.MinValue;
            var picked = histChips.Picked;
            var rows = histAll.Where(r => r.When >= from && (picked.Count == 0 || picked.Contains(SessionLabel(r))) && (q.Length == 0
                || r.Session.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                || r.What.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                || r.Ended.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).Cast<object>().ToList();
            if (charts) FillCharts(rows.Cast<RunRecord>().ToList(), range, from);
            else histTable.SetRows(rows);
            long ms = rows.Sum(o => ((RunRecord)o).Ms);
            lblHistCount.Text = rows.Count + (rows.Count == 1 ? " run" : " runs") + (rows.Count > 0 ? ", " + Dur(ms) : "");
            lblHistCount.Invalidate();
            btnHistExport.Locked = rows.Count == 0;
        }

        static string SessionLabel(RunRecord r) { return r.Session.Length == 0 ? "Unsaved" : r.Session; }

        /// <summary>It stopped by itself (limit, timer, counter, stop picture) or was stopped early (you, failsafe, error, game quit).</summary>
        static bool FinishedByItself(RunRecord r) { return r.Ended == "Limit" || r.Ended == "Timer" || r.Ended == "Counter" || r.Ended == "Picture"; }

        static readonly Color ChartOrange = Color.FromArgb(255, 150, 60);

        void FillCharts(List<RunRecord> rows, int range, DateTime from)
        {
            var cc = CultureInfo.CurrentCulture;
            Color main = Theme.Accent2;
            // time buckets: hours for Today, days for 7 / 30 days, days or weeks for All
            DateTime start, end = DateTime.Now;
            int unit;   // 0 hour, 1 day, 2 week
            if (range == 0) { start = DateTime.Today; unit = 0; }
            else if (range != 3) { start = from; unit = 1; }
            else
            {
                start = rows.Count > 0 ? rows.Min(r => r.When).Date : DateTime.Today.AddDays(-6);
                unit = (DateTime.Today - start).TotalDays > 60 ? 2 : 1;
                if (unit == 2) start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));   // weeks start on Monday
                if ((DateTime.Today - start).TotalDays < 6) start = DateTime.Today.AddDays(-6);
            }
            Func<DateTime, int> bucket = d => unit == 0 ? d.Hour : unit == 1 ? (int)(d.Date - start).TotalDays : (int)((d.Date - start).TotalDays / 7);
            int n = unit == 0 ? 24 : bucket(end) + 1;
            n = Math.Max(1, Math.Min(400, n));
            var cats = new string[n];
            for (int i = 0; i < n; i++)
                cats[i] = unit == 0 ? i.ToString(cc) : (unit == 1 ? start.AddDays(i) : start.AddDays(i * 7)).ToString(n <= 8 ? "d MMM" : "d/M", cc);

            var self = new double[n]; var early = new double[n]; var mins = new double[n];
            var byHour = new double[24];
            foreach (var r in rows)
            {
                int b = bucket(r.When);
                if (b >= 0 && b < n)
                {
                    if (FinishedByItself(r)) self[b]++; else early[b]++;
                    mins[b] += r.Ms / 60000.0;
                }
                byHour[r.When.Hour] += r.Ms / 60000.0;
            }
            string per = unit == 0 ? "hour" : unit == 1 ? "day" : "week";
            histCharts[0].Title = "Runs per " + per;
            histCharts[0].SetData(cats, new[]
            {
                new ChartView.Series { Name = "Finished by itself", Color = main, Values = self },
                new ChartView.Series { Name = "Stopped early", Color = ChartOrange, Values = early },
            });
            var hours = Enumerable.Range(0, 24).Select(h => h.ToString(cc)).ToArray();
            histCharts[1].SetData(hours, new[] { new ChartView.Series { Name = "Time played", Color = main, Values = byHour } });

            // by session, or by macro / mode when one session is picked
            bool bySession = histChips.Picked.Count != 1;
            histCharts[2].Title = bySession ? "How runs end, by session" : "How runs end, by macro or mode";
            var groups = rows.GroupBy(r => bySession ? SessionLabel(r) : r.What).OrderByDescending(gr => gr.Count()).Take(8).ToList();
            histCharts[2].SetData(groups.Select(gr => gr.Key).ToArray(), new[]
            {
                new ChartView.Series { Name = "Finished by itself", Color = main, Values = groups.Select(gr => (double)gr.Count(FinishedByItself)).ToArray() },
                new ChartView.Series { Name = "Stopped early", Color = ChartOrange, Values = groups.Select(gr => (double)gr.Count(r => !FinishedByItself(r))).ToArray() },
            });
            histCharts[3].Title = "Time played per " + per + " (with trend)";
            histCharts[3].SetData(cats, new[] { new ChartView.Series { Name = "Time played", Color = main, Values = mins } });
        }

        static string EndText(EndReason r)
        {
            switch (r)
            {
                case EndReason.User: return "You";
                case EndReason.Limit: return "Limit";
                case EndReason.Timer: return "Timer";
                case EndReason.Error: return "Error";
                case EndReason.Failsafe: return "Failsafe";
                case EndReason.Picture: return "Picture";
                case EndReason.GameClosed: return "Game quit";
                case EndReason.Counter: return "Counter";
                case EndReason.MacroStop: return "Stop step";
                case EndReason.Frozen: return "Crash guard";
            }
            return r.ToString();
        }

        void ExportHistory()
        {
            if (histTable == null || histTable.Rows.Count == 0) return;
            using (var d = new SaveFileDialog
            {
                Title = "Export run history",
                Filter = "CSV file (*.csv)|*.csv",
                FileName = AppInfo.Name + " history " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    History.Export(histTable.Rows.Cast<RunRecord>(), d.FileName);
                    Flash("Exported " + histTable.Rows.Count + " runs");
                }
                catch (Exception ex) { Flash("Couldn't export: " + ex.Message); }
            }
        }

        void ClearHistory()
        {
            if (!histClearArmed)
            {
                histClearArmed = true;
                btnHistClear.Text = "Sure?";
                btnHistClear.Danger = true;
                btnHistClear.Invalidate();
                var t = new System.Windows.Forms.Timer { Interval = 3000 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); histClearArmed = false; btnHistClear.Text = "Clear"; btnHistClear.Danger = false; btnHistClear.Invalidate(); };
                t.Start();
                return;
            }
            histClearArmed = false;
            btnHistClear.Text = "Clear"; btnHistClear.Danger = false; btnHistClear.Invalidate();
            History.Clear();
            histAll = new List<RunRecord>();
            RefreshHistory();
            Flash("Run history cleared");
        }

        void BuildStatsPage(Page pg)
        {
            var run = At(pg, new Card { Title = "THIS RUN" }, 0, 0, 472, 120, Theme.Bg);
            tRunClicks = run.Add(new StatTile { Label = "clicks / steps", ValueColor = Theme.Accent2 }, 16, 36, 140, 70);
            tRunTime = run.Add(new StatTile { Label = "time clicking" }, 166, 36, 140, 70);
            tRunFinds = run.Add(new StatTile { Label = "images found" }, 316, 36, 140, 70);

            var all = At(pg, new Card { Title = "ALL TIME" }, 0, 132, 472, 196, Theme.Bg);
            tAllClicks = all.Add(new StatTile { Label = "total actions", ValueColor = Theme.Accent2 }, 16, 36, 140, 70);
            tAllTime = all.Add(new StatTile { Label = "time clicking" }, 166, 36, 140, 70);
            tAllFinds = all.Add(new StatTile { Label = "images found" }, 316, 36, 140, 70);
            tAllRuns = all.Add(new StatTile { Label = "runs" }, 16, 114, 140, 70);
            tAllAvg = all.Add(new StatTile { Label = "actions per run" }, 166, 114, 140, 70);
            tSince = all.Add(new StatTile { Label = "counting since" }, 316, 114, 140, 70);

            var hist = histCard = At(pg, new Card { Title = "RUN HISTORY" }, 0, 340, 472, 420, Theme.Bg);
            segHistView = hist.Add(new Segmented("Charts", "Table") { FontPx = 11.5f }, 16, 36, 150, 32);
            segHistView.Changed += (s, e) => { LayoutHistory(); RefreshHistory(); };
            segHistRange = hist.Add(new Segmented("Today", "7 days", "30 days", "All") { FontPx = 11.5f }, 196, 36, 260, 32);
            segHistRange.SelectedIndex = 1;
            segHistRange.Changed += (s, e) => RefreshHistory();
            histChips = hist.Add(new ChipBar(), 16, 78, 440, 28);
            histChips.Changed += (s, e) => RefreshHistory();
            histChips.HeightChanged += (s, e) => LayoutHistory();
            tips.SetToolTip(histChips, "Pick one or more sessions to compare (like a slicer). All shows everything.");
            histCharts = new[]
            {
                hist.Add(new ChartView { Title = "Runs over time", Kind = ChartView.Kinds.Line }, 16, 120, 440, 210),
                hist.Add(new ChartView { Title = "Time played by hour of day", Kind = ChartView.Kinds.Bars, Format = FormatMinutes }, 16, 340, 440, 210),
                hist.Add(new ChartView { Title = "How runs end, by session", Kind = ChartView.Kinds.Stacked }, 16, 560, 440, 230),
                hist.Add(new ChartView { Title = "Time played per day", Kind = ChartView.Kinds.Bars, Trend = true, Format = FormatMinutes }, 16, 800, 440, 210),
            };
            var hf = hist.Add(new InputBox { Placeholder = "Filter: session, macro, how it ended..." }, 16, 120, 440, 32);
            histFilterBox = hf;
            histFilter = hf.Box;
            histFilter.TextChanged += (s, e) => RefreshHistory();
            histTable = hist.Add(new TableView { EmptyText = "No runs yet. Every run you do shows up here." }, 16, 160, 440, 290);
            var cc = CultureInfo.CurrentCulture;
            histTable.Columns.Add(new TableView.Column { Title = "Started", Weight = 1.15f, Text = o => ((RunRecord)o).When.ToString("d MMM HH:mm", cc), Key = o => ((RunRecord)o).When });
            histTable.Columns.Add(new TableView.Column { Title = "Session", Weight = 1.05f, Text = o => ((RunRecord)o).Session.Length == 0 ? "-" : ((RunRecord)o).Session, Key = o => ((RunRecord)o).Session });
            histTable.Columns.Add(new TableView.Column { Title = "What", Weight = 1.2f, Text = o => ((RunRecord)o).What, Key = o => ((RunRecord)o).What });
            histTable.Columns.Add(new TableView.Column { Title = "Time", Weight = 0.85f, Align = StringAlignment.Far, Text = o => Dur(((RunRecord)o).Ms), Key = o => ((RunRecord)o).Ms });
            histTable.Columns.Add(new TableView.Column { Title = "Actions", Weight = 0.8f, Align = StringAlignment.Far, Text = o => ((RunRecord)o).Actions.ToString("N0", cc), Key = o => ((RunRecord)o).Actions });
            histTable.Columns.Add(new TableView.Column { Title = "Ended", Weight = 1f, Text = o => ((RunRecord)o).Ended, Key = o => ((RunRecord)o).Ended });
            tips.SetToolTip(histTable, "Click a column title to sort by it. Click again to flip the order.");
            lblHistCount = hist.Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted }, 16, 378, 200, 30);
            btnHistExport = hist.Add(new PillButton { Text = "Export", Icon = "export" }, 236, 378, 108, 30);
            btnHistClear = hist.Add(new PillButton { Text = "Clear", Icon = "trash" }, 350, 378, 106, 30);
            btnHistExport.FontPx = btnHistClear.FontPx = 12f;
            tips.SetToolTip(btnHistExport, "Saves the rows you see as a .csv file (opens in Excel or Google Sheets)");
            btnHistExport.Pressed += (s, e) => ExportHistory();
            btnHistClear.Pressed += (s, e) => ClearHistory();

            heatCard = At(pg, new Card { Title = "WHERE IT CLICKED  \u00b7  LAST RUN" }, 0, 772, 472, HeatCardH, Theme.Bg);
            heat = heatCard.Add(new HeatMap(), 16, 36, 440, HeatCardH - 50);
            tips.SetToolTip(heat, "Every click of the last run, on a map of your screens. Hot spots are where it clicked the most.");
            var foot = statFoot = At(pg, new Card { Title = "" }, 0, 772 + HeatCardH + 12, 472, 68, Theme.Bg);
            foot.Add(new TextLabel { Text = "Stats are kept on this PC only.", TextFont = Theme.F(12f), Color = Theme.Muted }, 16, 18, 280, 32);
            btnResetStats = foot.Add(new PillButton { Text = "Reset stats" }, 326, 18, 130, 32);
            btnResetStats.Pressed += (s, e) => ResetStats();
        }

        static string Dur(long ms)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            if (t.TotalHours >= 1) return (int)t.TotalHours + "h " + t.Minutes.ToString("00") + "m";
            if (t.TotalMinutes >= 1) return t.Minutes + "m " + t.Seconds.ToString("00") + "s";
            return t.Seconds + "s";
        }

        void UpdateStats(bool running)
        {
            if (!pages[TabStats].Visible) return;
            long rc = ClickEngine.Clicks, rms = ClickEngine.RunMs, rf = ClickEngine.Finds;
            var cc = CultureInfo.CurrentCulture;
            tRunClicks.Set(rc.ToString("N0", cc));
            tRunTime.Set(Dur(rms));
            tRunFinds.Set(rf.ToString("N0", cc));
            long ac = cfg.StatClicks + (running ? rc : 0), ams = cfg.StatMs + (running ? rms : 0), af = cfg.StatFinds + (running ? rf : 0);
            long runs = cfg.StatRuns + (running ? 1 : 0);
            tAllClicks.Set(ac.ToString("N0", cc));
            tAllTime.Set(Dur(ams));
            tAllFinds.Set(af.ToString("N0", cc));
            tAllRuns.Set(runs.ToString("N0", cc));
            tAllAvg.Set(runs == 0 ? "0" : (ac / runs).ToString("N0", cc));
            tSince.Set(string.IsNullOrEmpty(cfg.StatSince) ? "today" : cfg.StatSince);
        }

        void ResetStats()
        {
            if (!resetArmed)
            {
                resetArmed = true;
                btnResetStats.Text = "Sure?";
                btnResetStats.Danger = true;
                btnResetStats.Invalidate();
                resetTimer.Start();
                return;
            }
            DisarmReset();
            cfg.StatClicks = cfg.StatMs = cfg.StatFinds = cfg.StatRuns = 0;
            cfg.StatSince = DateTime.Now.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
            cfg.Save();
            UpdateStats(ClickEngine.IsRunning);
            Flash("Stats reset");
        }

        void DisarmReset()
        {
            resetTimer.Stop();
            resetArmed = false;
            btnResetStats.Text = "Reset stats";
            btnResetStats.Danger = false;
            btnResetStats.Invalidate();
        }

        // ---------------- hotkeys ----------------

        void UpdateHotkeyLabels()
        {
            string a = Settings.KeyName(cfg.HkStart), b = Settings.KeyName(cfg.HkFixed), c = Settings.KeyName(cfg.HkAdd), d = Settings.KeyName(cfg.HkPause);
            hotkeys.Rows = new[] { new[] { a, "Start / Stop" }, new[] { d, "Pause" }, new[] { b, "Fixed spot" }, new[] { c, "Add a point" } };
            hotkeys.Invalidate();
            startBtn.KeyLabel = a;
            if (kcStart != null) { kcStart.Key = cfg.HkStart; kcFixed.Key = cfg.HkFixed; kcAdd.Key = cfg.HkAdd; kcPause.Key = cfg.HkPause; kcRecord.Key = cfg.HkRecord; kcSession.Key = cfg.HkSession; }
            if (kcPic != null) { kcPic.Key = cfg.HkPicture; RefreshImgMoreSummary(); }
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                if (kcSlot[k] != null) kcSlot[k].Key = cfg.SlotKeys[k];
                if (lblSlotKey[k] != null) { lblSlotKey[k].Text = "Play \"" + cfg.SlotNames[k] + "\""; lblSlotKey[k].Invalidate(); }
            }
            LayoutSlotKeyRows();
            UpdateSlotBar();
            pointList.EmptyText = "No points yet.\nPress Add points and click spots on screen, or hover a spot and press " + c + ".";
            pointList.Invalidate();
        }

        void FinishCapture(int vk)
        {
            var kc = capturing;
            capturing = null;
            if (kc == null) return;
            kc.Capturing = false;
            forceSlotRow = -1;
            if (vk == 0x1B) return;              // Esc: cancel
            if (vk == 0x08) vk = 0;              // Backspace: no hotkey
            if (vk == 0x5B || vk == 0x5C || vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5)
            {
                Flash("Pick a normal key (not Shift, Ctrl, Alt or Windows)");
                return;
            }
            // a key can only do one thing: free it from the other actions
            int slotIdx = Array.IndexOf(kcSlot, kc);
            if (vk != 0)
            {
                if (kc != kcStart && cfg.HkStart == vk) cfg.HkStart = 0;
                if (kc != kcFixed && cfg.HkFixed == vk) cfg.HkFixed = 0;
                if (kc != kcAdd && cfg.HkAdd == vk) cfg.HkAdd = 0;
                if (kc != kcPause && cfg.HkPause == vk) cfg.HkPause = 0;
                if (kc != kcRecord && cfg.HkRecord == vk) cfg.HkRecord = 0;
                if (kc != kcSession && cfg.HkSession == vk) cfg.HkSession = 0;
                if (kc != kcPic && cfg.HkPicture == vk) cfg.HkPicture = 0;
                for (int k = 0; k < Settings.SlotCount; k++) if (k != slotIdx && cfg.SlotKeys[k] == vk) cfg.SlotKeys[k] = 0;
                foreach (var q in AllSeqs()) if (q.More.Key == vk) q.More.Key = 0;   // a combo's key
            }
            if (slotIdx >= 0) cfg.SlotKeys[slotIdx] = vk;
            else if (kc == kcRecord) cfg.HkRecord = vk;
            else if (kc == kcSession) cfg.HkSession = vk;
            else if (kc == kcPic) cfg.HkPicture = vk;
            else if (kc == kcStart) cfg.HkStart = vk;
            else if (kc == kcFixed) cfg.HkFixed = vk;
            else if (kc == kcPause) cfg.HkPause = vk;
            else cfg.HkAdd = vk;
            cfg.Save();
            UpdateHotkeyLabels();
            Flash(vk == 0 ? "Hotkey cleared" : "Hotkey set to " + Settings.KeyName(vk));
            if (vk >= 0x41 && vk <= 0x5A || vk >= 0x30 && vk <= 0x39)
                Flash("Set to " + Settings.KeyName(vk) + ". Careful: it also triggers while you type");
        }

        // ---------------- sounds ----------------

        static byte[] ReadSound(string name)
        {
            try
            {
                using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (st == null) return null;
                    var ms = new MemoryStream();
                    st.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        static void PlaySound(byte[] wav)
        {
            if (wav == null) return;
            try { new System.Media.SoundPlayer(new MemoryStream(wav)).Play(); } catch { }
        }

        // ---------------- auto-load ----------------

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);

        static string ProcessNameOf(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || pid == ownPid) return "";
                using (var pr = System.Diagnostics.Process.GetProcessById((int)pid)) return pr.ProcessName;
            }
            catch { return ""; }
        }

        IntPtr lastFgHwnd;

        void CheckAutoLoad(bool running)
        {
            if (Environment.TickCount - lastFgCheck < 500) return;
            lastFgCheck = Environment.TickCount;
            // only look up the program's name when a different window comes to the front (that lookup isn't free)
            IntPtr fgw;
            try { fgw = GetForegroundWindow(); } catch { return; }
            if (fgw == lastFgHwnd) return;
            lastFgHwnd = fgw;
            string fg;
            try { fg = ProcessNameOf(fgw); } catch { return; }
            if (fg.Length == 0 || fg == lastFgName) return;
            lastFgName = fg;
            if (!cfg.AutoLoad || running || capturing != null) return;
            if (sessionCache == null) sessionCache = Settings.ListSessions();
            var si = sessionCache.FirstOrDefault(x => string.Equals(x.AutoApp, fg, StringComparison.OrdinalIgnoreCase));
            if (si == null || si.Path == lastAutoLoaded) return;
            LoadSession(si);
            if (!Visible) TrayNote("Loaded \"" + si.Name + "\"", fg + " is in front, so its session was loaded.");
        }

        void SelectTab(int i)
        {
            i = Math.Max(0, Math.Min(pages.Length - 1, i));
            if (capturing != null) { capturing.Capturing = false; capturing = null; }
            CancelStepCapture();
            SuspendLayout();
            for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i;
            ResumeLayout();
            if (tabs.SelectedIndex != i) tabs.SelectedIndex = i;
            cfg.Tab = i;
            if (i == TabSessions) RefreshSessions();
            if (i == TabImage) RefreshTargets();
            if (i == TabStats) { UpdateStats(ClickEngine.IsRunning); RefreshHistory(); }
            if (i == TabFlow) RefreshFlow();
            if (Tour.Current == null) MaybeInvite(i);
        }

        /// <summary>
        /// The tab you open decides what Start does: opening Sequence, Image or Macro makes Start run
        /// that. Called only when you pick a tab yourself (tab bar or Ctrl+number), never from tours,
        /// session loads or startup. The Click tab, Sessions, Settings and Stats keep the current choice.
        /// </summary>
        void FollowTab(int tab)
        {
            int m = tab == TabSequence ? 2 : tab == TabImage ? 3 : tab == TabKeys || tab == TabFlow ? 4 : -1;
            if (m < 0 || segMode == null || segMode.SelectedIndex == m || ClickEngine.IsRunning || recording) return;
            segMode.SelectedIndex = m;
            Flash(m == 2 ? "Start now clicks your sequence" : m == 3 ? "Start now looks for your pictures" : "Start now plays this macro");
        }

        void SetTopMost(bool v)
        {
            TopMost = v;
            btnPin.Active = v;
            if (tglTop.Checked != v) tglTop.Checked = v;
            cfg.OnTop = v;
        }

        // ---------------- Settings <-> UI ----------------

        void ConfigureSpeedStepper(int unit)
        {
            foreach (var st in new[] { stepSpeed, stepSpeedTo })
            {
                if (unit == 0)
                {
                    st.Decimals = 1;
                    st.SetRange(0.1, 200);
                    st.StepFn = v => v < 1 ? 0.1 : v < 20 ? 1 : v < 100 ? 5 : 10;
                }
                else
                {
                    st.Decimals = 0;
                    st.SetRange(5, 600000);
                    st.StepFn = v => v < 10 ? 1 : v < 100 ? 5 : v < 1000 ? 50 : v < 10000 ? 500 : 5000;
                }
            }
        }

        void ApplyAll()
        {
            var prim = Screen.PrimaryScreen.Bounds;
            if (cfg.X == -1 && cfg.Y == -1) { cfg.X = prim.X + prim.Width / 2; cfg.Y = prim.Y + prim.Height / 2; }

            ApplySession();
            InitCurrentSession();

            applying = true;
            tglSoundFound.Checked = cfg.SoundFound;
            tglSoundDone.Checked = cfg.SoundDone;
            applying = false;
            tglAutoLoad.Checked = cfg.AutoLoad;
            tglRecMouse.Checked = cfg.RecordMouse;
            applying = true;
            segUpdateEvery.SelectedIndex = cfg.UpdateEvery;
            tglBgCheck.Checked = cfg.BgCheck;
            segThemeAuto.SelectedIndex = cfg.ThemeAuto;
            stepZoom.Value = cfg.UiZoom;
            applying = false;
            tglGameClosed.Checked = cfg.StopGameClosed;
            tglTouch.Checked = cfg.PauseOnTouch;
            tglAway.Checked = cfg.PauseAway;
            tglFailsafe.Checked = cfg.Failsafe;
            tglKeepAwake.Checked = cfg.KeepAwake;
            ApplyAutomaticUi();
            applying = true; tglAutoBackup.Checked = cfg.AutoBackup; applying = false;
            tglRapidGuard.Checked = cfg.RapidGuard;
            tglAwayK.Checked = cfg.PauseAway;
            tglOverlay.Checked = cfg.Overlay;
            segOverlayPos.SelectedIndex = cfg.OverlayPos;
            segOverlayPos.Locked = !cfg.Overlay;
            UpdateVersionLabel();
            if (string.IsNullOrEmpty(cfg.StatSince)) { cfg.StatSince = DateTime.Now.ToString("d MMM yyyy", CultureInfo.CurrentCulture); cfg.Save(); }
            UpdateHotkeyLabels();
            tglBackground.Checked = cfg.Background;
            tglHide.Checked = cfg.HideWhileClicking;
            tglStartup.Checked = Startup.IsEnabled;
            SetTopMost(cfg.OnTop);
            SelectTab(cfg.Tab);
        }

        /// <summary>Push the clicking setup (cfg) into the controls.</summary>
        bool settingUp, summaryLater;

        void ApplySession()
        {
            settingUp = true;
            try { ApplySessionNow(); }
            finally { settingUp = false; }
            if (summaryLater) { summaryLater = false; RefreshClickSummary(); }
        }

        void ApplySessionNow()
        {
            segMode.SelectedIndex = cfg.Mode;
            unitNow = cfg.Unit;
            segUnit.SelectedIndex = unitNow;
            ConfigureSpeedStepper(unitNow);
            stepSpeed.Value = cfg.Speed;
            stepSpeedTo.Value = cfg.SpeedTo;
            tglSpeedRange.Checked = cfg.SpeedRangeOn;
            ApplyClickExtras();
            tglDouble.Checked = cfg.Double;
            stepLimit.Value = cfg.Limit;
            tglLimit.Checked = cfg.LimitOn;
            segLevel.SelectedIndex = cfg.ImgLevel;
            segOnce.SelectedIndex = cfg.ImgOnce ? 0 : 1;
            SyncImageUi();
            tglReturn.Checked = cfg.ImgReturn;
            tglImgAll.Checked = cfg.ImgAll;
            stepHold.Value = cfg.HoldSec;
            tglHold.Checked = cfg.HoldOn;
            stepDelay.Value = cfg.StartDelaySec;
            stepRunFor.Value = cfg.RunForMin;
            tglRunFor.Checked = cfg.RunForOn;
            stopAtBox.Box.Text = cfg.StopAt;
            tglStopAt.Checked = cfg.StopAtOn;
            stepHumanPct.Value = cfg.HumanPct;
            stepHumanPx.Value = cfg.HumanPx;
            stepBreakEvery.Value = cfg.BreakEveryMin;
            stepBreakFor.Value = cfg.BreakForMin;
            applying = true;
            tglBreak.Checked = cfg.BreakOn;
            tglFollowWin.Checked = cfg.FollowWin;
            tglBgClicks.Checked = cfg.BgClicks;
            applying = false;
            UpdateWinInfo();
            tglHuman.Checked = cfg.HumanOn;
            segGlide.SelectedIndex = Math.Max(0, Math.Min(3, cfg.Glide));
            stepGap.Value = cfg.MacroGapMs;
            stepSpeedM.Value = cfg.MacroSpeed;
            tglUseMacro.Checked = cfg.Mode == 4;
            applying = true;
            tglStopImg.Checked = cfg.StopImgOn;
            applying = false;
            UpdateStopImg();
            UpdateHotkeyLabels();
            RefreshTargets();
            RebuildPoints();
            ApplySequenceSettings();
            RebuildSteps();
            ResetUndo();
            UpdatePositionUi();
            UpdateSpeedHint();
            UpdateLimitLabel();
            UpdateLocks();
        }

        void CollectSettings()
        {
            stepSpeed.Commit();
            stepLimit.Commit();
            cfg.Mode = segMode.SelectedIndex;
            cfg.Unit = segUnit.SelectedIndex;
            cfg.Speed = stepSpeed.Value;
            stepSpeedTo.Commit();
            cfg.SpeedTo = stepSpeedTo.Value;
            cfg.SpeedRangeOn = tglSpeedRange.Checked;
            cfg.Button = segButton.SelectedIndex == 3 ? lastMouseButton : segButton.SelectedIndex;
            foreach (var st in new[] { stepAreaStep, stepRhythmA, stepRhythmB, stepWatchTol }) st.Commit();
            cfg.Double = tglDouble.Checked;
            cfg.LimitOn = tglLimit.Checked;
            cfg.Limit = stepLimit.Value;
            cfg.ImgLevel = segLevel.SelectedIndex;
            cfg.ImgOnce = segOnce.SelectedIndex == 0;
            cfg.ImgReturn = tglReturn.Checked;
            cfg.ImgAll = tglImgAll.Checked;
            cfg.ImgUseArea = LookKey() == "box";
            stepImgAfter.Commit();
            cfg.ImgAfterMs = (int)stepImgAfter.Value;
            foreach (var st in new[] { stepHold, stepDelay, stepRunFor, stepHumanPct, stepHumanPx }) st.Commit();
            cfg.HoldOn = tglHold.Checked;
            cfg.HoldSec = stepHold.Value;
            cfg.StartDelaySec = stepDelay.Value;
            cfg.RunForOn = tglRunFor.Checked;
            cfg.RunForMin = stepRunFor.Value;
            cfg.StopAtOn = tglStopAt.Checked;
            cfg.StopAt = stopAtBox.Box.Text.Trim();
            cfg.HumanOn = tglHuman.Checked;
            cfg.Glide = segGlide.SelectedIndex;
            cfg.HumanPct = stepHumanPct.Value;
            cfg.HumanPx = stepHumanPx.Value;
            stepBreakEvery.Commit(); stepBreakFor.Commit();
            cfg.BreakOn = tglBreak.Checked;
            cfg.BreakEveryMin = stepBreakEvery.Value;
            cfg.BreakForMin = stepBreakFor.Value;
            stepGap.Commit();
            cfg.MacroGapMs = stepGap.Value;
            stepSpeedM.Commit();
            cfg.MacroSpeed = stepSpeedM.Value;
            cfg.OnTop = TopMost;
            cfg.CurSession = currentSession ?? "";
            if (Visible && WindowState == FormWindowState.Normal) { cfg.WinX = Left; cfg.WinY = Top; }
        }

        void PlaceWindow()
        {
            var r = new Rectangle(cfg.WinX, cfg.WinY, Width, Height);
            bool visible = false;
            if (cfg.WinX != int.MinValue)
                foreach (var s in Screen.AllScreens)
                {
                    var inter = Rectangle.Intersect(s.WorkingArea, r);
                    if (inter.Width > Theme.S(120) && inter.Height > Theme.S(60)) { visible = true; break; }
                }
            if (visible) Location = r.Location;
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
            }
        }

        // ---------------- Click tab ----------------

        double IntervalMs()
        {
            double ms = ToMs(stepSpeed.Value);
            if (tglSpeedRange != null && tglSpeedRange.Checked) ms = Math.Min(ms, ToMs(stepSpeedTo.Value));
            return Math.Max(5.0, ms);   // safety cap: 200 clicks per second at most
        }

        /// <summary>Random speed on: the slowest gap between clicks (ms). 0 when off.</summary>
        double IntervalMaxMs()
        {
            if (tglSpeedRange == null || !tglSpeedRange.Checked) return 0;
            return Math.Max(5.0, Math.Max(ToMs(stepSpeed.Value), ToMs(stepSpeedTo.Value)));
        }

        double ToMs(double v) { return segUnit.SelectedIndex == 0 ? 1000.0 / Math.Max(0.01, v) : v; }

        static string Num(double v, string fmt) { return v.ToString(fmt, CultureInfo.CurrentCulture); }

        void UpdateSpeedHint()
        {
            double ms = IntervalMs();
            bool seq = segMode.SelectedIndex == 2;
            string txt;
            if (segUnit.SelectedIndex == 0)
                txt = ms >= 1000 ? "One click every " + Num(ms / 1000.0, "0.##") + " seconds"
                                 : "One click every " + Num(ms, "0.#") + " ms";
            else
                txt = "That's " + Num(1000.0 / ms, "0.##") + " clicks per second";
            double maxMs = IntervalMaxMs();
            if (maxMs > ms)
                txt = segUnit.SelectedIndex == 0 ? "A random speed between " + Num(1000.0 / maxMs, "0.##") + " and " + Num(1000.0 / ms, "0.##") + " clicks per second"
                                                 : "A random wait between " + Num(ms, "#,##0") + " and " + Num(maxMs, "#,##0") + " ms (" + Num(1000.0 / maxMs, "0.##") + " to " + Num(1000.0 / ms, "0.##") + " per second)";
            if (seq) txt += ", plus each point's extra wait";
            else if (segMode.SelectedIndex == 3) txt += " while the image is visible";
            else if (tglDouble.Checked) txt += " (double clicks)";
            if (tglHold != null && tglHold.Checked)
                txt = "Holds each click " + Num(stepHold.Value, "0.#") + " s, then waits " + Num(ms, "0.#") + " ms" + (seq ? ", plus each point's extra wait" : "");
            if (PlainClicks && cfg.Click.Rhythm != 0)
            {
                double avg = ClickRhythm.Average(cfg.Click, maxMs > ms ? (ms + maxMs) / 2 : ms);
                txt = cfg.Click.Rhythm == 2 ? "Starts at " + Num(Math.Min(1000 / ms, cfg.Click.WarmFrom), "0.#") + " a second and reaches " + Num(1000.0 / ms, "0.##") + " after " + Num(cfg.Click.WarmSec, "0") + " s"
                                            : "About " + Num(avg, "0.#") + " clicks a second on average, up to " + Num(1000.0 / ms, "0.##");
            }
            double cps = 1000.0 / ms;
            Color hc = Theme.Muted;
            if (segMode.SelectedIndex != 4 && !(tglHold != null && tglHold.Checked))
            {
                if (cps > 60) { txt += "\nToo fast: most games ignore clicks over 60/s"; hc = Color.FromArgb(255, 196, 77); }
                else if (cps > 20) { txt += "\nOver 20/s can get you flagged in online games"; hc = Color.FromArgb(255, 196, 77); }
            }
            if (PlainClicks && cfg.Click.HasKey) txt = txt.Replace("clicks", "presses").Replace("click", "press");
            if (segMode.SelectedIndex == 4) txt = "Not used by macros. Each step has its own timing (Macro tab)";
            speedHint.Color = hc;
            speedHint.Text = txt;
            speedHint.Invalidate();
            speedHint.Tag = txt.Contains("\n");
            UpdateSpeedChips();
            LayoutClickPage();
            UpdateModeLbl();
        }

        /// <summary>
        /// Stacks the Click tab's cards from the top. The Speed card grows for the random range and for a
        /// warning line, and folded cards are short, so everything below moves (Backdrop.Track repaints moved cards).
        /// </summary>
        void LayoutClickPage()
        {
            if (cardWin == null || clickScroll == null) return;
            bool rnd = tglSpeedRange.Checked;
            bool warn = speedHint.Tag is bool && (bool)speedHint.Tag;
            lblSpeedTo.Visible = rnd;
            stepSpeedTo.Visible = rnd;
            float hy = rnd ? 156 : 118, hh = warn ? 40 : 20;
            Action<Control, float, float> put = (c, y, h) =>
            {
                var b = new Rectangle(c.Left, Theme.S(y), c.Width, Theme.S(h));
                if (c.Bounds != b) c.Bounds = b;
            };
            put(speedHint, hy, hh);
            float top = 0;
            put(startSummary, top, 58); top += 58 + 12;
            float ph = LayoutArea();
            put(cardPos, top, ph); top += ph + 12;
            float sh = LayoutRhythm(hy + hh + 16, put);
            put(cardSpeed, top, sh); top += sh + 12;
            foreach (var c in new[] { cardOpt, cardWhen, cardTimer, cardHuman, cardWin })
            {
                if (c == cardWhen) { bool plain = PlainClicks; c.Visible = plain; if (!plain) continue; }
                put(c, top, c.WantHeight);
                top += c.WantHeight + 12;
            }
            clickScroll.ContentHeight = top - 12;
        }

        void SetSpeedChip(int k)
        {
            if (ClickEngine.IsRunning || k < 0 || k >= SpeedChips.Length) return;
            double cps = SpeedChips[k];
            if (tglSpeedRange.Checked) tglSpeedRange.Checked = false;
            stepSpeed.Value = segUnit.SelectedIndex == 0 ? cps : 1000.0 / cps;
            UpdateSpeedHint();
            CollectSettings();
            cfg.Save();
        }

        void UpdateSpeedChips()
        {
            if (speedChips == null) return;
            int pick = -1;
            if (!tglSpeedRange.Checked)
            {
                double cps = 1000.0 / Math.Max(0.01, ToMs(stepSpeed.Value));
                for (int k = 0; k < SpeedChips.Length; k++) if (Math.Abs(cps - SpeedChips[k]) < 0.01) pick = k;
            }
            speedChips.Picked = pick;
        }

        // ----- the Click tab's sentence and the folded cards' summaries

        static void SetSummary(Card c, string text)
        {
            if (c == null || c.Summary == text) return;
            c.Summary = text;
            c.Invalidate(new Rectangle(0, 0, c.Width, Theme.S(40)));
        }

        /// <summary>The ways a run stops, short: "100 clicks", "30 min", "at 18:00".</summary>
        List<string> StopRules(bool sentence)
        {
            int m = segMode.SelectedIndex;
            var list = new List<string>();
            if (tglLimit.Checked)
                list.Add((sentence ? "after " : "") + Num(stepLimit.Value, "#,##0") + (m == 2 || m == 4 ? (stepLimit.Value == 1 ? " round" : " rounds") : (stepLimit.Value == 1 ? " click" : " clicks")));
            if (tglRunFor.Checked) list.Add((sentence ? "after " : "") + Num(stepRunFor.Value, "0") + " min");
            string at = stopAtBox.Box.Text.Trim();
            if (tglStopAt.Checked && at.Length > 0) list.Add("at " + at);
            if (tglStopImg.Checked && !string.IsNullOrEmpty(cfg.StopImg)) list.Add(sentence ? "when it sees " + cfg.StopImg : "on a picture");
            if (m == 4)
            {
                string own = cfg.SlotLimits[cfg.CurSlot].Text();   // the macro's own limits (Playback card)
                if (own.Length > 0) list.Add(sentence ? own.Substring("stops ".Length) : "its own limits");
            }
            return list;
        }

        string StartSentence()
        {
            int m = segMode.SelectedIndex;
            string what, after = "", rate = null;
            if (m == 4)
            {
                int sc = cfg.Steps.Count;
                if (sc == 0) return "Pick a macro that has steps, or make one in the **Macro** tab.";
                what = "play " + cfg.SlotNames[cfg.CurSlot];
                after = " (" + sc + (sc == 1 ? " step" : " steps") + ") over and over";
            }
            else
            {
                bool key = PlainClicks && segButton.SelectedIndex == 3;
                if (m == 1 && cfg.Click.AreaOn && !cfg.Click.HasArea) return "Press **Pick area** and drag a box around the place to click in.";
                if (key && cfg.Click.KeyVk == 0) return "Choose the key to press under **Click style**.";
                string btn = new[] { "left", "right", "middle" }[Math.Max(0, Math.Min(2, segButton.SelectedIndex == 3 ? lastMouseButton : segButton.SelectedIndex))];
                string verb = m == 2 ? "click"
                            : key ? "press " + ClickKeyText() + (tglHold.Checked ? " for " + Num(stepHold.Value, "0.#") + " s" : tglDouble.Checked ? " twice" : "")
                            : tglHold.Checked ? btn + "-click and hold " + Num(stepHold.Value, "0.#") + " s"
                            : tglDouble.Checked ? btn + " double-click" : btn + "-click";
                int n = cfg.Points.Where((p, k) => !p.IsGroup && SeqModel.Plays(cfg.Points, k)).Count(), tn = targets.Count == 0 ? 0 : ActiveTargetCount();
                if (m == 2 && SeqModel.PointCount(cfg.Points) == 0) return "Add points in the **Sequence** tab, then press Start.";
                if (m == 2 && n == 0) return "Every point is off. Turn one on in the **Sequence** tab.";
                if (m == 3 && tn == 0) return "Capture a picture in the **Image** tab, then press Start.";
                what = m == 0 ? (key ? verb : verb + " wherever your mouse is")
                     : AreaMode ? verb + " in a " + AreaText()
                     : m == 1 ? verb + " at " + cfg.X + ", " + cfg.Y
                     : m == 2 ? verb + " " + n + (n == 1 ? " point" : " points") + (OnBeat ? " on the beat" : cfg.SeqShuffle ? " in random order" : " in order")
                     : verb + " " + tn + (tn == 1 ? " picture" : " pictures");
                if (m == 3) after = " when " + (tn == 1 ? "it shows" : "they show") + " up";
                double ms = IntervalMs(), maxMs = IntervalMaxMs();
                rate = maxMs > ms ? Num(1000.0 / maxMs, "0.#") + " to " + Num(1000.0 / ms, "0.#") + " per second"
                     : segUnit.SelectedIndex == 0 ? Num(1000.0 / ms, "0.##") + " per second"
                     : "every " + Num(ms, "#,##0") + " ms";
                if (m == 2 && OnBeat) rate = Num(Beats.Bpm(cfg.SeqMore.StepMs / Math.Max(0.05, cfg.SeqSpeed)), "0") + " beats a minute";
                if (PlainClicks && cfg.Click.Watch == 2) rate = null;   // the color sets the pace
            }
            var stops = StopRules(true);
            string s = "Start will **" + what + "**" + after + (rate != null ? ", **" + rate + "**" : "");
            if (PlainClicks) s += RhythmText() + WatchText();
            if (cfg.Click.HoldKey) s += ", while you hold **" + Settings.KeyName(cfg.HkStart) + "**" + (stops.Count == 0 ? "." : ", or until it stops **" + string.Join(" or ", stops) + "**.");
            else s += stops.Count == 0 ? ", until you press **" + Settings.KeyName(cfg.HkStart) + "**." : ", and stop **" + string.Join(" or ", stops) + "**.";
            if (stepDelay.Value > 0) s += " It waits **" + Num(stepDelay.Value, "0") + " s** first.";
            return s;
        }

        void RefreshClickSummary()
        {
            if (settingUp) { summaryLater = true; return; }   // once at the end, not for every control
            if (startSummary == null || cardWin == null || segMode == null || stopAtBox == null) return;
            startSummary.Sentence = StartSentence();
            RefreshMacroSummary();
            int m = segMode.SelectedIndex;

            bool keyNow = PlainClicks && segButton.SelectedIndex == 3;
            string btn = keyNow ? (cfg.Click.KeyVk > 0 ? "Presses " + ClickKeyText() : "Choose a key")
                                : new[] { "Left", "Right", "Middle" }[Math.Max(0, Math.Min(2, segButton.SelectedIndex == 3 ? lastMouseButton : segButton.SelectedIndex))];
            SetSummary(cardWhen, new[] { "Always", "While the color is there", "Once each time the color appears", "While the color is gone" }[cfg.Click.Watch]);
            SetSummary(cardOpt, m == 2 ? "Set on each point" : m == 4 ? "Set in each step"
                : btn + "  ·  " + (tglHold.Checked ? "hold " + Num(stepHold.Value, "0.#") + " s" : tglDouble.Checked ? (keyNow ? "twice" : "double click") : keyNow ? "over and over" : "single click"));

            var parts = new List<string>();
            if (cfg.Click.HoldKey) parts.Add("runs while you hold " + Settings.KeyName(cfg.HkStart));
            if (stepDelay.Value > 0) parts.Add("waits " + Num(stepDelay.Value, "0") + " s");
            var stops = StopRules(false);
            if (stops.Count > 0) parts.Add("stops " + (stops[0].StartsWith("at ") || stops[0] == "on a picture" ? "" : "after ") + string.Join(" or ", stops));
            string ss = parts.Count == 0 ? "Runs until you stop it" : string.Join("  ·  ", parts);
            SetSummary(cardTimer, char.ToUpper(ss[0]) + ss.Substring(1));

            parts.Clear();
            if (tglHuman.Checked) parts.Add("±" + Num(stepHumanPct.Value, "0") + "% timing, ±" + Num(stepHumanPx.Value, "0") + " px");
            if (segGlide.SelectedIndex > 0) parts.Add(new[] { "", "quick", "natural", "slow" }[segGlide.SelectedIndex] + " mouse moves");
            if (tglBreak.Checked) parts.Add("breaks every " + Num(stepBreakEvery.Value, "0") + " min");
            SetSummary(cardHuman, parts.Count == 0 ? "Off" : string.Join("  ·  ", parts));

            SetSummary(cardWin, string.IsNullOrEmpty(cfg.WinApp) ? "Not linked"
                : (cfg.FollowWin ? "Spots follow " : "Linked to ") + cfg.WinApp + (cfg.FollowWin ? "" : " (off)")
                  + (cfg.BgClicks ? "  ·  mouse stays free" : ""));
        }

        void OnUnitChanged()
        {
            int newUnit = segUnit.SelectedIndex;
            if (newUnit == unitNow) return;
            double v = stepSpeed.Value, v2 = stepSpeedTo.Value;
            double ms = unitNow == 0 ? 1000.0 / v : v, ms2 = unitNow == 0 ? 1000.0 / v2 : v2;
            unitNow = newUnit;
            ConfigureSpeedStepper(newUnit);
            stepSpeed.Value = newUnit == 0 ? 1000.0 / ms : ms;
            stepSpeedTo.Value = newUnit == 0 ? 1000.0 / ms2 : ms2;
            UpdateSpeedHint();
        }

        void UpdateLimitLabel()
        {
            int lm = segMode.SelectedIndex;
            lblLimit.Text = lm == 2 || lm == 4 ? "Stop after (rounds)" : "Stop after (clicks)";
            tips.SetToolTip(stepLimit, lm == 4 ? "How many times to play the whole macro"
                : lm == 2 ? "How many times to go through the whole sequence"
                : "Number of clicks before it stops by itself");
        }

        void UpdatePositionUi()
        {
            int m = segMode.SelectedIndex;
            if (AreaMode)
            {
                coordLbl.Text = AreaText();
                coordLbl.Color = cfg.Click.HasArea ? Theme.Text : Theme.Muted;
                coordLbl.TextFont = Theme.F(12.5f, true);
                coordLbl.IsLink = true;
            }
            else if (m == 1)
            {
                coordLbl.Text = "X " + cfg.X + "    Y " + cfg.Y;
                coordLbl.Color = Theme.Text;
                coordLbl.TextFont = Theme.F(13f, true);
                coordLbl.IsLink = true;
            }
            else
            {
                int n = SeqModel.PointCount(cfg.Points);
                int tn = targets.Count == 0 ? 0 : ActiveTargetCount();
                int sn = cfg.Steps.Count;
                coordLbl.Text = m == 4 ? (sn == 0 ? "No steps yet. Add some in the Macro tab" : "Plays " + sn + (sn == 1 ? " step" : " steps") + " in order")
                              : m == 3 ? (tn == 0 ? "Image tab: no pictures yet" : "Image tab: " + tn + (tn == 1 ? " picture" : " pictures") + ", clicked when found")
                              : m == 0 ? "Clicks wherever your cursor is"
                              : n == 0 ? "Sequence tab: no points yet"
                              : "Sequence tab: " + SeqLine();
                coordLbl.Color = Theme.Muted;
                coordLbl.TextFont = Theme.F(12.5f);
                coordLbl.IsLink = false;
            }
            if (clickSlotPicker != null) { clickSlotPicker.Visible = m == 4; coordLbl.Visible = m != 4; }
            actionBtn.Text = m == 2 ? "Edit points" : m == 3 ? "Edit images" : m == 4 ? "Edit macro" : AreaMode ? "Pick area" : "Pick spot";
            actionBtn.Icon = m == 2 ? "list" : m == 3 ? "image" : m == 4 ? "keyboard" : "crosshair";
            actionBtn.Invalidate();
            coordLbl.Invalidate();
            UpdateModeLbl();
        }

        /// <summary>"5 points, 1 off, in order" for the Click tab.</summary>
        string SeqLine()
        {
            int n = SeqModel.PointCount(cfg.Points), off = cfg.Points.Count(p => !p.IsGroup && p.Off);
            return n + (n == 1 ? " point" : " points") + (off > 0 ? ", " + off + " off" : "") + ", " + (OnBeat ? "on the beat" : OrderNames[Math.Max(0, Math.Min(3, cfg.SeqOrder))].ToLowerInvariant())
                + (Math.Abs(cfg.SeqSpeed - 1) > 0.01 ? ", " + SpeedText(cfg.SeqSpeed) : "");
        }

        void UpdateModeLbl()
        {
            if (modeLbl == null || segMode == null) return;
            int m = segMode.SelectedIndex;
            int n = SeqModel.PointCount(cfg.Points);
            string mode = m == 3 ? "Find image" : m == 2 ? "Sequence, " + n + (n == 1 ? " point" : " points") : AreaMode ? "Area" : m == 1 ? "Fixed spot" : "Follow mouse";
            string speed = segUnit.SelectedIndex == 0 ? Num(stepSpeed.Value, "0.#") + " per second" : "every " + Num(stepSpeed.Value, "#,##0") + " ms";
            if (m == 2 && OnBeat) speed = Num(Beats.Bpm(cfg.SeqMore.StepMs / Math.Max(0.05, cfg.SeqSpeed)), "0") + " beats a minute";
            int sc = cfg.Steps.Count;
            modeLbl.Text = m == 4 ? "Keyboard macro, " + sc + (sc == 1 ? " step" : " steps") : mode + "  ·  " + speed;
            RefreshClickSummary();
        }

        void SetSpot(Point p)
        {
            cfg.X = p.X;
            cfg.Y = p.Y;
            segMode.SelectedIndex = 1;
            UpdatePositionUi();
        }

        bool picking;

        T WithWindowHidden<T>(Func<T> f)
        {
            bool top = TopMost;
            RebaseSpots(false);
            picking = true;
            SpotPins.Hide();
            Hide();
            Application.DoEvents();
            Thread.Sleep(220);
            try { return f(); }
            finally
            {
                picking = false;
                Show();
                TopMost = top;
                Activate();
            }
        }

        void PickFixed()
        {
            if (ClickEngine.IsRunning) return;
            Point? p = WithWindowHidden(() => PickOverlay.Pick());
            if (p.HasValue)
            {
                SetSpot(p.Value);
                Marker.Ping(p.Value);
                CollectSettings(); cfg.Save();
            }
        }

        // ---------------- Sequence tab ----------------

        /// <summary>The spots of the points (keys and groups have none), for the pick overlay.</summary>
        List<Point> PointsOnScreen() { return cfg.Points.Where(p => p.HasSpot).Select(p => new Point(p.X, p.Y)).ToList(); }

        /// <summary>A row's place among PointsOnScreen (-1 if it has no spot).</summary>
        int SpotSlot(int row)
        {
            if (row < 0 || row >= cfg.Points.Count || !cfg.Points[row].HasSpot) return -1;
            return cfg.Points.Take(row).Count(p => p.HasSpot);
        }

        /// <summary>
        /// Moves rows (the picked ones, if the dragged row is one of them). A group moves with its points.
        /// A point dropped right under a group or one of its points joins that group; dropped elsewhere it leaves it.
        /// </summary>
        void MovePoints(int from, int to) { MovePoints(from, to, pointList); }

        void MovePoints(int from, int to, ScrollList list)
        {
            if (ClickEngine.IsRunning) return;
            var pts = cfg.Points;
            if (from < 0 || from >= pts.Count) return;
            var pick = list != null ? list.Selected.ToList() : new List<int>();
            if (!(pick.Count > 1 && pick.Contains(from))) pick = new List<int> { from };
            // a group takes its points along
            var rows = new SortedSet<int>(pick);
            foreach (int k in pick.ToList()) if (pts[k].IsGroup) foreach (int mbr in SeqModel.Members(pts, k)) rows.Add(mbr);
            var moved = rows.Select(k => pts[k]).ToList();
            var rest = pts.Where((x, k) => !rows.Contains(k)).ToList();
            // 'to' is where the dragged row would end up if it moved alone: the row right above it there is the anchor,
            // and everything that moves goes right under the anchor (rows that move along aren't anchors)
            to = Math.Max(0, Math.Min(pts.Count - 1, to));
            int a = to > from ? to : to - 1;
            while (a >= 0 && rows.Contains(a)) a--;
            if (to > from && a < from) return;   // dropped inside its own group: nothing moves
            int at = a < 0 ? 0 : rest.IndexOf(pts[a]) + 1;
            if (moved.Any(p => p.IsGroup))
            {
                // a group never lands inside another group: it goes before or after that whole group
                if (to < from) { while (at > 0 && at < rest.Count && rest[at].Grouped) at--; }
                else { while (at < rest.Count && rest[at].Grouped) at++; }
            }
            rest.InsertRange(at, moved);
            // join or leave groups by where they landed
            var above = at > 0 ? rest[at - 1] : null;
            bool intoGroup = above != null && (above.IsGroup || above.Grouped);
            foreach (var p in moved) if (!p.IsGroup && !(p.Grouped && moved.Contains(GroupRowOf(moved, p)))) p.Grouped = intoGroup;
            pts.Clear(); pts.AddRange(rest);
            SeqModel.Normalize(pts);
            RebuildPoints();
            var idx = moved.Select(x => pts.IndexOf(x)).ToList();
            if (list != null && idx.Count > 1) list.SetSelection(idx);
            pointList.ScrollTo(idx[0]);
            CollectSettings();
            cfg.Save();
        }

        /// <summary>The group row of a point inside a list of rows (null if none there).</summary>
        static ClickPoint GroupRowOf(List<ClickPoint> rows, ClickPoint p)
        {
            int i = rows.IndexOf(p);
            for (int k = i - 1; k >= 0; k--) { if (rows[k].IsGroup) return rows[k]; if (!rows[k].Grouped) return null; }
            return null;
        }

        void DeletePoints(List<int> which)
        {
            if (ClickEngine.IsRunning || which.Count == 0) return;
            var pts = cfg.Points;
            // a deleted group lets its points go (they stay, out of any group)
            foreach (int k in which) if (k >= 0 && k < pts.Count && pts[k].IsGroup) foreach (int mbr in SeqModel.Members(pts, k)) pts[mbr].Grouped = false;
            int groups = which.Count(k => k >= 0 && k < pts.Count && pts[k].IsGroup);
            var keep = pts.Where((x, k) => !which.Contains(k)).ToList();
            pts.Clear();
            pts.AddRange(keep);
            SeqModel.Normalize(pts);
            RebuildPoints();
            CollectSettings();
            cfg.Save();
            int n = which.Count - groups;
            Flash((n > 0 ? (n == 1 ? "Removed 1 point" : "Removed " + n + " points") : "Removed the group") + (groups > 0 && n > 0 ? " and " + groups + (groups == 1 ? " group" : " groups") : "") + ". Ctrl+Z brings it back.");
        }

        void AddPoints()
        {
            if (ClickEngine.IsRunning) return;
            var pics = new List<string>();
            var added = WithWindowHidden(() =>
            {
                var l = PickOverlay.PickMany(PointsOnScreen());
                if (l.Count > 0 && cfg.PointPictures) { System.Threading.Thread.Sleep(120); foreach (var p in l) pics.Add(PointPics.Capture(p)); }
                return l;
            });
            if (added.Count == 0) return;
            for (int k = 0; k < added.Count; k++) cfg.Points.Add(new ClickPoint { X = added[k].X, Y = added[k].Y, Button = 0, Pic = k < pics.Count ? pics[k] : "" });
            segMode.SelectedIndex = 2;
            RebuildPoints();
            pointList.ScrollToEnd();
            Flash(added.Count == 1 ? "Added 1 point" : "Added " + added.Count + " points");
            CollectSettings();
            cfg.Save();
        }

        void AddPointAt(Point p)
        {
            cfg.Points.Add(new ClickPoint { X = p.X, Y = p.Y, Button = 0, Pic = cfg.PointPictures ? PointPics.Capture(p) : "" });
            segMode.SelectedIndex = 2;
            RebuildPoints();
            pointList.ScrollToEnd();
            int num = SeqModel.PointCount(cfg.Points);
            Marker.Ping(p, num.ToString());
            Flash("Added point " + num);
            CollectSettings();
            cfg.Save();
        }

        int[] showRows = new int[0];

        void StartShowAll()
        {
            showRows = Enumerable.Range(0, cfg.Points.Count).Where(i => cfg.Points[i].HasSpot).ToArray();
            if (showRows.Length == 0) return;
            showIdx = 0;
            showTimer.Start();
            ShowNextPoint();
        }

        void ShowNextPoint()
        {
            if (showIdx >= showRows.Length || showRows[showIdx] >= cfg.Points.Count) { showTimer.Stop(); return; }
            int row = showRows[showIdx];
            var p = cfg.Points[row];
            Marker.Ping(new Point(p.X, p.Y), SeqModel.Numbers(cfg.Points)[row].ToString());
            showIdx++;
        }

        void ClearPoints()
        {
            if (ClickEngine.IsRunning || cfg.Points.Count == 0) return;
            cfg.Points.Clear();
            RebuildPoints();
            Flash("Sequence cleared. Ctrl+Z brings it back.");
            CollectSettings();
            cfg.Save();
        }

        void DisarmClear() { clearTimer.Stop(); clearArmed = false; }

        // ---------------- Macro tab (keyboard macro) ----------------

        void BuildKeysPage(Control pg)
        {
            // the macro and its steps fill the tab; the playback options fold away below
            var card = At(pg, new Card { Title = "MACRO" }, 0, 0, 472, 408, Theme.Bg);

            // tools, in one row of square buttons
            btnUndo = card.Add(new PillButton { Icon = "undo" }, 92, 4, 34, 26);
            btnUndo.Pressed += (s, e) => UndoSteps();
            tips.SetToolTip(btnUndo, "Undo (Ctrl+Z)");
            btnRedo = card.Add(new PillButton { Icon = "redo" }, 126, 4, 34, 26);
            btnRedo.Pressed += (s, e) => RedoSteps();
            tips.SetToolTip(btnRedo, "Redo (Ctrl+Y)");
            btnFind = card.Add(new PillButton { Icon = "search" }, 160, 4, 34, 26);
            btnFind.Pressed += (s, e) => OpenFind();
            tips.SetToolTip(btnFind, "Find steps by key, note, picture or kind (Ctrl+F)");
            btnTextView = card.Add(new PillButton { Icon = "pencil" }, 194, 4, 34, 26);
            btnTextView.Pressed += (s, e) => ShowTextView();
            tips.SetToolTip(btnTextView, "Edit the macro as text, one step per line (Ctrl+T)");
            btnDebug = card.Add(new PillButton { Icon = "eye" }, 228, 4, 34, 26);
            btnDebug.Pressed += (s, e) => StartDebug();
            tips.SetToolTip(btnDebug, "Debug: play it step by step. Next runs one step and shows what it did and your variables");
            btnTiming = card.Add(new PillButton { Icon = "chart" }, 262, 4, 34, 26);
            btnTiming.Pressed += (s, e) => ShowHealth();
            tips.SetToolTip(btnTiming, "Health: how often its runs go clean, the steps that fail most, waits that can be shorter, and step timing");
            btnPlaces = card.Add(new PillButton { Text = "Map", Icon = "map" }, 296, 4, 58, 26);
            btnPlaces.Pressed += (s, e) => ShowPlaces();
            tips.SetToolTip(btnPlaces, "Places: a map of your game's screens. The macro sees where it is and finds its own way.");
            btnVars = card.Add(new PillButton { Text = "Vars" }, 354, 4, 42, 26);
            btnVars.Pressed += (s, e) => ShowVars();
            tips.SetToolTip(btnVars, "Variables: start values, live values while it plays, built-in values and the last decisions");
            btnShare = card.Add(new PillButton { Text = "Share", Icon = "share" }, 396, 4, 60, 26);
            btnShare.Pressed += (s, e) => ShowShareMenu();
            tips.SetToolTip(btnShare, "Copy this macro as a code, or paste one from a friend");
            foreach (var b in new[] { btnUndo, btnRedo, btnFind, btnTextView, btnDebug, btnTiming, btnPlaces, btnVars, btnShare }) b.FontPx = 11f;

            slotPicker = card.Add(new MacroPicker(), 16, 34, 298, 42);
            slotPicker.Pressed += (s, e) => ShowSlotPicker();
            tips.SetToolTip(slotPicker, "Pick which macro to edit and play. You have " + Settings.SlotCount + ".");
            btnNewSlot = card.Add(new PillButton { Text = "New", Icon = "plus" }, 320, 34, 90, 42);
            btnNewSlot.Pressed += (s, e) => NewSlot();
            tips.SetToolTip(btnNewSlot, "Start a new macro in the next empty slot");
            btnSlotMenu = card.Add(new PillButton { Icon = "more" }, 416, 34, 40, 42);
            btnSlotMenu.Pressed += (s, e) => ShowSlotMenu();
            tips.SetToolTip(btnSlotMenu, "Rename this macro, give it a hotkey, copy or clear it");

            // what Start will do with it, then Record and Add step
            keysInfo = card.Add(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, Align = StringAlignment.Near }, 16, 82, 206, 34);
            btnRecord = card.Add(new PillButton { Text = "Record", Icon = "record" }, 226, 82, 104, 34);
            btnAddStep = card.Add(new PillButton { Text = "Add step", Icon = "plus", Primary = true }, 336, 82, 120, 34);
            tips.SetToolTip(btnRecord, "Records your keys (and mouse clicks, if that's on) with their real timing. Esc or your Start key stops.");
            tips.SetToolTip(btnAddStep, "Adds a step, then press the key for it");

            // the steps, with arrows for loops and jumps on their left
            flowGutter = card.Add(new FlowGutter { Steps = () => cfg.Steps }, 12, 124, 20, 276);
            tips.SetToolTip(flowGutter, "Arrows show where Repeat (solid) and If, Counter or Find any (dashed) go");
            stepList = card.Add(new ScrollList
            {
                RowH = Theme.S(42),
                Gap = Theme.S(4),
                EmptyText = "No steps yet.\nPress Record and play in your game, or Add step.",
                Reorderable = true
            }, 32, 124, 424, 276);
            flowGutter.List = stepList;
            stepList.Laid += (s, e) => flowGutter.Invalidate();
            stepList.Reordered += MoveSteps;
            tips.SetToolTip(stepList, "Click a step to pick it, Ctrl or Shift click to pick several. Drag a step's number to move it (or Alt+Up and Alt+Down).");
            BuildStepBar(card);
            BuildFind(card);
            BuildMacroExtras(card);

            var opt = cardPlay = At(pg, new Card { Title = "PLAYBACK", Foldable = true, OpenHeight = 358 }, 0, 416, 472, 358, Theme.Bg);
            opt.Add(new TextLabel { Text = "Step gap (ms)" }, 16, 42, 104, 28);
            stepGap = opt.Add(new Stepper(), 118, 42, 112, 28);
            opt.Add(new TextLabel { Text = "Speed (\u00d7)" }, 248, 42, 82, 28);
            stepSpeedM = opt.Add(new Stepper(), 330, 42, 126, 28);
            opt.Add(new TextLabel { Text = "Record mouse too" }, 16, 74, 160, 30);
            tglRecMouse = opt.Add(new ToggleSwitch(), 186, 77, 44, 24);
            opt.Add(new TextLabel { Text = "Play with Start" }, 248, 74, 150, 30);
            tglUseMacro = opt.Add(new ToggleSwitch(), 412, 77, 44, 24);
            opt.Add(new TextLabel { Text = "Pause when another app is in front" }, 16, 104, 330, 30);
            tglAwayK = opt.Add(new ToggleSwitch(), 412, 107, 44, 24);
            // this macro's own limits: they travel with the macro, whatever the Click tab says (first one reached wins)
            lblOwnLimits = opt.Add(new TextLabel { Text = "THIS MACRO STOPS AFTER", TextFont = Theme.F(10.5f, true), Color = Theme.Faint }, 16, 142, 300, 22);
            var limitRows = new[] { "Rounds", "Minutes", "Pictures found" };
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var lbl = opt.Add(new TextLabel { Text = limitRows[i], IsLink = true }, 16, 168 + 36 * i, 210, 32);
                stepOwn[i] = opt.Add(new Stepper(), 236, 168 + 36 * i, 164, 32);
                tglOwn[i] = opt.Add(new ToggleSwitch(), 412, 172 + 36 * i, 44, 24);
                stepOwn[i].Decimals = 0;
                stepOwn[i].SetRange(1, k == 1 ? 10080 : 10000000);
                stepOwn[i].StepFn = v => v < 10 ? 1 : v < 100 ? 5 : v < 1000 ? 50 : 500;
                lbl.Pressed += (s, e) => { if (!tglOwn[k].Locked) tglOwn[k].Checked = !tglOwn[k].Checked; };
                tglOwn[k].Changed += (s, e) => SaveOwnLimits();
                stepOwn[k].ValueChanged += (s, e) => SaveOwnLimits();
            }
            tips.SetToolTip(tglOwn[0], "This macro stops after this many rounds. It goes with the macro, also when a hotkey plays it.");
            tips.SetToolTip(tglOwn[1], "This macro stops after running this many minutes");
            tips.SetToolTip(tglOwn[2], "This macro stops once its steps have found pictures this many times");
            BuildTriggerRow(opt, 276);
            cardPlay.Folded = (cfg.ClickFolds & 16) == 0;   // folded unless you opened it
            cardPlay.FoldChanged += (s, e) =>
            {
                cfg.ClickFolds = cardPlay.Folded ? cfg.ClickFolds & ~16 : cfg.ClickFolds | 16;
                cfg.Save();
                LayoutKeysPage();
            };
            stepSpeedM.Decimals = 2;
            stepSpeedM.SetRange(0.25, 4);
            stepSpeedM.StepFn = v => 0.25;
            tips.SetToolTip(stepSpeedM, "2 = twice as fast, 0.5 = half speed. Changes every wait and hold; key taps stay the same.");
            tips.SetToolTip(tglAwayK, "On: if you switch to another app, the run waits until your game is in front again. Off: it works everywhere, the desktop too.");
            tglAwayK.Changed += (s, e) => SetPauseAway(tglAwayK.Checked);
            tglRecMouse.Changed += (s, e) => { cfg.RecordMouse = tglRecMouse.Checked; cfg.Save(); };
            tips.SetToolTip(tglRecMouse, "Off: Record only records keys");
            stepGap.Decimals = 0;
            stepGap.SetRange(0, 60000);
            stepGap.StepFn = v => v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 5000;
            tips.SetToolTip(stepGap, "Extra pause between all steps. 0 = only the Wait steps you added.");
            tips.SetToolTip(tglUseMacro, "Start plays this macro. Opening the Macro tab turns it on; turn it off to go back to what you used before.");
            tglUseMacro.Changed += (s, e) =>
            {
                if (tglUseMacro.Checked && segMode.SelectedIndex != 4) segMode.SelectedIndex = 4;
                else if (!tglUseMacro.Checked && segMode.SelectedIndex == 4) segMode.SelectedIndex = lastNonMacro;
            };

            stepGap.ValueChanged += (s, e) => RefreshMacroSummary();
            stepSpeedM.ValueChanged += (s, e) => RefreshMacroSummary();
            tglRecMouse.Changed += (s, e) => RefreshMacroSummary();
            tglUseMacro.Changed += (s, e) => RefreshMacroSummary();

            btnRecord.Pressed += (s, e) => ToggleRecord();
            btnAddStep.Pressed += (s, e) => AddStep();
        }

        /// <summary>Shows the current macro's own limits in the Playback card.</summary>
        void ShowOwnLimits()
        {
            if (stepOwn[0] == null) return;
            var l = cfg.SlotLimits[cfg.CurSlot];
            showingOwn = true;
            double[] vals = { l.Rounds, l.Minutes, l.Finds }, dflt = { 10, 30, 5 };
            for (int i = 0; i < 3; i++)
            {
                tglOwn[i].Checked = vals[i] > 0;
                stepOwn[i].Value = vals[i] > 0 ? vals[i] : Math.Max(stepOwn[i].Value, dflt[i]);
                stepOwn[i].Locked = ClickEngine.IsRunning || !tglOwn[i].Checked;
            }
            showingOwn = false;
        }

        void SaveOwnLimits()
        {
            if (showingOwn || stepOwn[2] == null) return;
            var l = cfg.SlotLimits[cfg.CurSlot];
            l.Rounds = tglOwn[0].Checked ? (int)stepOwn[0].Value : 0;
            l.Minutes = tglOwn[1].Checked ? stepOwn[1].Value : 0;
            l.Finds = tglOwn[2].Checked ? (int)stepOwn[2].Value : 0;
            for (int i = 0; i < 3; i++) stepOwn[i].Locked = ClickEngine.IsRunning || !tglOwn[i].Checked;
            cfg.Save();
            RefreshMacroSummary();
            RefreshClickSummary();
        }

        /// <summary>Places the Playback card under the macro and sizes the page to them.</summary>
        void LayoutKeysPage()
        {
            if (cardPlay == null || keysScroll == null) return;
            var b = new Rectangle(cardPlay.Left, Theme.S(416), cardPlay.Width, Theme.S(cardPlay.WantHeight));
            if (cardPlay.Bounds != b) cardPlay.Bounds = b;
            keysScroll.ContentHeight = (int)(416 + cardPlay.WantHeight);
        }

        /// <summary>"13 steps, about 6.4 s a round, until you press F6", and the Playback card's summary.</summary>
        void RefreshMacroSummary()
        {
            if (keysInfo == null || stepGap == null) return;
            int n = cfg.Steps.Count, on = cfg.Steps.Count(x => !x.Off);
            string t;
            if (n == 0) t = "No steps yet. Record, or Add step.";
            else
            {
                bool unsure;
                double ms = MacroEstimate.RoundMs(cfg.Steps, stepGap.Value, stepSpeedM.Value, out unsure);
                t = n + (n == 1 ? " step" : " steps") + (on < n ? " (" + (n - on) + " off)" : "")
                  + ", " + (unsure ? "at least " : "about ") + MacroEstimate.Text(ms) + " a round";
                if (segMode.SelectedIndex == 4)
                {
                    var stops = StopRules(true);
                    t += stops.Count == 0 ? ", until you press " + Settings.KeyName(cfg.HkStart) : ", stops " + string.Join(" or ", stops);
                }
                else t += ". Turn on Play with Start to use it.";
            }
            if (keysInfo.Text != t) { keysInfo.Text = t; keysInfo.Invalidate(); }
            if (cardPlay != null && tglRecMouse != null)
            {
                var parts = new List<string>();
                parts.Add(stepGap.Value > 0 ? Num(stepGap.Value, "#,##0") + " ms gap" : "No gap");
                parts.Add(Num(stepSpeedM.Value, "0.##") + "\u00d7 speed");
                if (tglRecMouse.Checked) parts.Add("records mouse");
                if (tglUseMacro.Checked) parts.Add("plays with Start");
                string ownL = cfg.SlotLimits[cfg.CurSlot].Text();
                if (ownL.Length > 0) parts.Add(ownL);
                string ps = string.Join("  \u00b7  ", parts);
                if (cardPlay.Summary != ps) { cardPlay.Summary = ps; cardPlay.Invalidate(); }
            }
        }

        void RebuildSteps()
        {
            CancelStepCapture();
            int n = cfg.Steps.Count;
            var rows = new List<Control>();
            MacroStep.ResolveJumps(cfg.Steps);   // jumps that name a step follow it to its new number
            MacroStep.BindJumps(cfg.Steps);
            bool band = false;   // one-line rows: notes are tags inside the row
            for (int i = 0; i < n; i++)
            {
                var row = new StepRow(i, cfg.Steps[i], n, band);
                row.Act += OnStepAction;
                row.Locked = ClickEngine.IsRunning || recording;
                rows.Add(row);
            }
            DecorateLogic(rows);
            stepList.SetRows(rows);
            lastActiveStep = -1;
            RefreshMacroSummary();
            SyncTextView();
            UpdateSlotBar();
            UpdateUndoButton();
            UpdatePositionUi();
            UpdateLocks();
            RefreshVarsWindow();
            FlowStepsChanged();
        }

        static bool IsKeyStep(StepKind k) { return k == StepKind.Press || k == StepKind.Hold || k == StepKind.Down || k == StepKind.Up; }

        void OnStepAction(StepRow row, string what)
        {
            int i = row.Index;
            var st = cfg.Steps;
            if (i < 0 || i >= st.Count) return;
            if (LogicAction(row, what)) return;
            switch (what)
            {
                case "key":
                    if (ClickEngine.IsRunning || recording) { row.Kc.Capturing = false; return; }
                    if (capturing != null) { capturing.Capturing = false; capturing = null; }
                    if (stepCap != null && stepCap != row) stepCap.Kc.Capturing = false;
                    stepCap = row;
                    capMods = 0;
                    return;
                case "changed":
                    if (st[i].IsJump) { MacroStep.BindJumps(st); row.Invalidate(); }
                    { string bad = MathProblem(st[i]); if (bad != null) Flash("Step " + (i + 1) + ": " + bad); }
                    cfg.Save();
                    StepsCommitted(true, i);
                    return;
                case "range":
                    EditHoldRange(i);
                    return;
                case "slot":
                    ShowRunMacroMenu(row);
                    return;
                case "cond":
                    EditCondition(i);
                    return;
                case "toggle":
                    SetStepsOff(new List<int> { i }, st[i].Off);   // the row already flipped it
                    return;
                case "note":
                    EditStepNote(i);
                    return;
                case "spot":
                    PickStepSpot(i);
                    return;
                case "image":
                    ShowImageMenu(row);
                    return;
                case "menu":
                    ShowStepMenu(row);
                    return;
                case "kind":
                    ShowKindPalette(row);
                    return;
                case "insert":
                    ShowInsertPalette(row);
                    return;
                case "up":
                    StepUpDown(i, true);
                    return;
                case "down":
                    StepUpDown(i, false);
                    return;
                case "delete":
                    DeleteSteps(stepList.SelectedCount > 1 && stepList.Selected.Contains(i) ? stepList.Selected.ToList() : new List<int> { i });
                    return;
                default: return;
            }
        }

        static readonly string[] KindMenuText =
        {
            "Press:  tap a key or a combo (Ctrl + C)",
            "Hold:  keep a key pressed for some time",
            "Key down:  press a key and keep holding it",
            "Key up:  let go of a held key",
            "Type:  write some text",
            "Wait:  pause for some time",
            "Click:  mouse click (where the mouse is, or a spot)",
            "Move:  move the mouse to a spot",
            "Scroll:  turn the mouse wheel",
            "Drag:  hold a button and drag from one spot to another",
            "Repeat:  go back and repeat earlier steps",
            "Wait for color:  wait until a pixel becomes or stops being a color",
            "Wait for image:  wait until a picture appears (and click it) or disappears",
            "If:  check a picture or a pixel, and jump to another step if it's true",
            "Counter:  count how often it's reached, then stop or jump (stop after 50 sells)",
            "Find any:  wait for one of several pictures, then go where that one says",
            "Run macro:  play another of your macros once, then carry on here",
            "Set:  math with variables (gold = gold + 10, count++)",
            "Read number:  read a number on screen into a variable (HP, gold...)",
            "Window:  wait for a window by its name, or bring it to the front"
        };

        void ShowKindMenu(StepRow row)
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            int[][] groups = { new[] { 0, 1, 2, 3, 4 }, new[] { 6, 7, 8, 9 }, new[] { 5, 11, 12, 15, 19 }, new[] { 13, 10, 14, 16 }, new[] { 17, 18 } };
            foreach (var grp in groups)
            {
                if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
                foreach (int k in grp)
                {
                    int kk = k;
                    var it = new ToolStripMenuItem(KindMenuText[k]);
                    if (k == (int)row.S.Kind) it.Font = Theme.F(12.5f, true);
                    it.Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5));
                    it.Click += (s, e) => SetStepKind(row.Index, (StepKind)kk);
                    m.Items.Add(it);
                }
            }
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(row, new Point(Theme.S(38), row.Height - Theme.S(4)));
        }

        void SetStepKind(int i, StepKind k)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning) return;
            var s = cfg.Steps[i];
            if (s.Kind == k) return;
            s.Kind = k;
            s.Goto = "";
            if (k == StepKind.Hold) { if (s.Ms < 50) s.Ms = 1000; s.Ms2 = 0; }
            if (k == StepKind.Wait && s.Ms <= 0) s.Ms = 500;
            if (k == StepKind.Click || k == StepKind.Move || k == StepKind.Drag || k == StepKind.WaitColor) { if (k != StepKind.Click) s.At = false; s.Ms = 0; }
            if (k == StepKind.Click) s.Text = "";   // a Click's text is the button it looks for
            if (k == StepKind.Scroll) { s.Count = Math.Max(1, s.Count == 0 ? 3 : s.Count); s.Button = 0; }
            if (k == StepKind.WaitColor) s.Button = 0;
            if (k == StepKind.Repeat) { s.Target = Math.Max(1, Math.Min(i, s.Target == 0 ? 1 : s.Target)); s.Count = Math.Max(2, s.Count); }
            if (k == StepKind.Wait) s.Ms2 = Math.Max(s.Ms, s.Ms2);
            if (k == StepKind.WaitImage) { s.Button = 0; s.Count = 0; s.Ms = 0; }
            if (k == StepKind.If) { s.Button = 0; s.Target = Math.Max(1, Math.Min(cfg.Steps.Count, s.Target == 0 ? 1 : s.Target)); }
            if (k == StepKind.Counter) { s.Button = 0; s.Count = Math.Max(1, s.Count <= 1 ? 50 : s.Count); s.Target = Math.Max(1, Math.Min(cfg.Steps.Count, s.Target == 0 ? 1 : s.Target)); }
            if (k == StepKind.FindAny) { s.Text = ""; s.Count = 0; s.Ms = 0; s.Button = 0; }
            if (k == StepKind.SetVar) s.Text = "";
            if (k == StepKind.ReadNumber) { s.Text = "hp"; s.Button = 0; s.At = false; }
            if (k == StepKind.WaitWindow) { s.Text = ""; s.Button = 1; s.Ms = 0; }
            if (k == StepKind.Screenshot) { s.Text = ""; s.Button = 0; }
            if (k == StepKind.If && s.Button == 4) s.Text = "";
            if (k == StepKind.RunMacro)
            {
                // the first other macro that has steps, or the next one
                int other = Enumerable.Range(1, Settings.SlotCount - 1).Select(d => (cfg.CurSlot + d) % Settings.SlotCount).FirstOrDefault(j => cfg.Slots[j].Count > 0);
                s.Count = cfg.Slots[other].Count > 0 && other != cfg.CurSlot ? other : (cfg.CurSlot + 1) % Settings.SlotCount;
                s.Button = 0;
            }
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            if (IsKeyStep(k) && s.Vk <= 0) BeginStepCapture(i);
            else if (k == StepKind.Type) Flash("Type the text in step " + (i + 1));
            else if (k == StepKind.SetVar) Flash("Step " + (i + 1) + ": write the math, like  gold = gold + 10  or  count++");
            else if (k == StepKind.WaitWindow) BeginInvoke(new Action(() => { if (i < stepList.Rows.Count) ShowWindowMenu((StepRow)stepList.Rows[i]); }));
            else if (s.NeedsSpot && !s.At) BeginInvoke(new Action(() => PickStepSpot(i)));
            else if (s.UsesPictures && string.IsNullOrEmpty(s.Text)) BeginInvoke(new Action(() => { if (i < stepList.Rows.Count) ShowImageMenu((StepRow)stepList.Rows[i]); }));
            else if (k == StepKind.RunMacro) Flash("Step " + (i + 1) + " plays " + cfg.SlotNames[s.Count] + " once, then carries on. Click its name to pick another.");
            else if (k == StepKind.If) Flash("Step " + (i + 1) + ": if it's true, go to step " + s.Target + ". If not, carry on.");
            else if (k == StepKind.Counter) Flash("Step " + (i + 1) + ": the run stops the " + s.Count + "th time it gets here");
            else if (k == StepKind.Repeat) Flash(i == 0 ? "Repeat goes back to earlier steps. Move it down first." : "Step " + (i + 1) + " repeats from step " + s.Target + ", " + s.Count + " times in total");
        }

        void BeginStepCapture(int i)
        {
            if (i < 0 || i >= stepList.Rows.Count) return;
            var row = (StepRow)stepList.Rows[i];
            if (row.Kc == null) return;
            stepList.ScrollTo(i);
            row.Kc.Capturing = true;
            if (capturing != null) { capturing.Capturing = false; capturing = null; }
            stepCap = row;
            capMods = 0;
        }

        void CancelStepCapture()
        {
            if (stepCap != null && stepCap.Kc != null) stepCap.Kc.Capturing = false;
            stepCap = null;
            capMods = 0;
        }

        void StepCapKey(int vk, bool down)
        {
            var row = stepCap;
            if (row == null || row.Kc == null) return;
            int bit = MacroRecorder.ModBit(vk);
            if (down)
            {
                if (bit != 0) { capMods |= bit; return; }   // wait for the main key (Ctrl + ...)
                FinishStepKey(row, vk, capMods);
            }
            else if (bit != 0 && (capMods & bit) != 0)
            {
                FinishStepKey(row, vk, capMods & ~bit);      // a modifier on its own (e.g. just Shift)
            }
        }

        void FinishStepKey(StepRow row, int vk, int mods)
        {
            stepCap = null;
            capMods = 0;
            row.S.Vk = vk;
            row.S.Mods = mods;
            row.Kc.Capturing = false;
            row.Kc.Key = vk;
            cfg.Save();
            Flash("Step " + (row.Index + 1) + ": " + MacroStep.KeyText(vk, mods));
            StepsCommitted();
            FlowStepsChanged();
        }

        void ClearSteps()
        {
            if (btnClearSteps != null && !clearStepsArmed)
            {
                clearStepsArmed = true;
                btnClearSteps.Text = "Sure?";
                btnClearSteps.Danger = true;
                btnClearSteps.Invalidate();
                clearStepsTimer.Start();
                return;
            }
            DisarmClearSteps();
            KeepVersions(cfg.CurSlot);
            cfg.Steps.Clear();
            RebuildSteps();
            Flash("Macro cleared. Undo brings it back.");
            StepsCommitted();
            cfg.Save();
        }

        void DisarmClearSteps()
        {
            clearStepsTimer.Stop();
            clearStepsArmed = false;
            if (btnClearSteps == null) return;
            btnClearSteps.Text = "Clear";
            btnClearSteps.Danger = false;
            btnClearSteps.Invalidate();
        }

        // ----- undo / redo

        static List<MacroStep> CloneSteps(List<MacroStep> l) { return l.Select(x => x.Clone()).ToList(); }

        void ResetUndo()
        {
            undoStack.Clear();
            redoStack.Clear();
            stepSnap = CloneSteps(cfg.Steps);
            lastEditRow = -1;
            UpdateUndoButton();
        }

        /// <summary>Call after every change to the steps. Quick edits to the same row's numbers count as one undo.</summary>
        void StepsCommitted(bool typing = false, int row = -1)
        {
            bool merge = typing && row == lastEditRow && Environment.TickCount - lastEditTick < 1500 && undoStack.Count > 0;
            if (!merge)
            {
                undoStack.Add(stepSnap);
                if (undoStack.Count > 60) undoStack.RemoveAt(0);
            }
            redoStack.Clear();
            stepSnap = CloneSteps(cfg.Steps);
            lastEditTick = Environment.TickCount;
            lastEditRow = typing ? row : -1;
            UpdateUndoButton();
        }

        void UpdateUndoButton()
        {
            if (btnUndo == null) return;
            btnUndo.Locked = undoStack.Count == 0 || ClickEngine.IsRunning || recording;
            if (btnRedo != null) btnRedo.Locked = redoStack.Count == 0 || ClickEngine.IsRunning || recording;
        }

        void UndoSteps() { MoveHistory(undoStack, redoStack, "Undone"); }
        void RedoSteps() { MoveHistory(redoStack, undoStack, "Redone"); }

        void MoveHistory(List<List<MacroStep>> from, List<List<MacroStep>> to, string msg)
        {
            if (from.Count == 0 || ClickEngine.IsRunning || recording) return;
            to.Add(CloneSteps(cfg.Steps));
            var prev = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            var before = cfg.Steps;
            cfg.Steps = CloneSteps(prev);
            FlowCarryMarks(before, cfg.Steps);
            stepSnap = CloneSteps(prev);
            lastEditRow = -1;
            RebuildSteps();
            cfg.Save();
            Flash(msg + (from.Count > 0 ? "" : ". Nothing more to " + (msg == "Undone" ? "undo" : "redo")));
        }

        /// <summary>Tab and Shift+Tab: after the focus moves, scroll the page so the focused control is in view.</summary>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            bool r = base.ProcessDialogKey(keyData);
            if ((keyData & Keys.KeyCode) == Keys.Tab) RevealFocus();
            return r;
        }

        void RevealFocus()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            if (c == null) return;
            for (var p = c.Parent; p != null; p = p.Parent)
            {
                var sp = p as ScrollPanel;
                if (sp == null) continue;
                sp.ScrollIntoView(c);
                break;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Ctrl+1..8 switch tabs, Ctrl+S saves the session, F1 opens the tutorial
            if ((keyData & Keys.Modifiers) == Keys.Control)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.K && capturing == null && stepCap == null && !recording) { ShowQuickSearch(); return true; }
                int t = k >= Keys.D1 && k <= Keys.D8 ? k - Keys.D1 : k >= Keys.NumPad1 && k <= Keys.NumPad8 ? k - Keys.NumPad1 : -1;
                if (t >= 0 && capturing == null && stepCap == null) { SelectTab(t); FollowTab(t); FlowTakeKeys(); return true; }
                if (capturing == null && stepCap == null)
                {
                    // Ctrl + plus / minus / 0: app size, like in a browser
                    if (k == Keys.Oemplus || k == Keys.Add) { SetZoom(SnapZoom(cfg.UiZoom) + ZoomStep); return true; }
                    if (k == Keys.OemMinus || k == Keys.Subtract) { SetZoom(SnapZoom(cfg.UiZoom) - ZoomStep); return true; }
                    if (k == Keys.D0 || k == Keys.NumPad0) { SetZoom(100); return true; }
                }
                if (k == Keys.S && !ClickEngine.IsRunning) { QuickSave(); return true; }
                if (k == Keys.T && pages[TabKeys].Visible && capturing == null && stepCap == null) { ShowTextView(); return true; }
                if (k == Keys.F && pages[TabKeys].Visible && capturing == null && stepCap == null) { OpenFind(); return true; }
                if (k == Keys.F && pages[TabFlow].Visible && capturing == null && stepCap == null) { OpenFlowFind(); return true; }
                if (k == Keys.V && pages[TabImage].Visible && capturing == null && stepCap == null && !(ActiveControl is TextBoxBase)) { PastePicture(); return true; }
                if (k == Keys.F && capturing == null && stepCap == null) { SelectTab(TabSettings); setSearch.Focus(); setSearch.SelectAll(); return true; }
            }
            if (keyData == Keys.F1 && capturing == null && stepCap == null && !recording) { ShowTutorial(); return true; }
            if (keyData == Keys.Escape && detScroll != null && detScroll.Visible && picKeyCap == null && !(ActiveControl is TextBoxBase)) { ClosePictureDetails(); return true; }
            if (keyData == Keys.Escape && sdScroll != null && sdScroll.Visible && !TypingInTextBox()) { CloseSessionDetails(); return true; }
            if (keyData == Keys.Escape && plCard != null && plCard.Visible && !TypingInTextBox()) { ClosePlaylist(); return true; }
            if (keyData == Keys.Escape && binCard != null && binCard.Visible && !TypingInTextBox()) { CloseBin(); return true; }
            bool listKeys = !TypingInTextBox() && !ClickEngine.IsRunning && !recording && capturing == null && stepCap == null;
            if (pages[TabSequence].Visible && listKeys)
            {
                if (keyData == (Keys.Control | Keys.A)) { pointList.SelectAll(); return true; }
                if (keyData == Keys.Delete && pointList.SelectedCount > 0) { DeletePoints(pointList.Selected.ToList()); return true; }
                if (keyData == Keys.Escape && pointList.SelectedCount > 0) { pointList.ClearSelection(); return true; }
                if (SeqKey(keyData, pointList)) return true;
            }
            if (pages[TabKeys].Visible && listKeys)
            {
                if (keyData == (Keys.Control | Keys.A)) { stepList.SelectAll(); return true; }
                if (keyData == Keys.Delete && stepList.SelectedCount > 0) { DeleteSteps(stepList.Selected.ToList()); return true; }
                if (keyData == Keys.Escape && stepList.SelectedCount > 0) { stepList.ClearSelection(); return true; }
                if (keyData == (Keys.Control | Keys.C) && stepList.SelectedCount > 0) { CopySteps(stepList.Selected.Select(k => cfg.Steps[k]).ToList()); return true; }
                if (keyData == (Keys.Control | Keys.D) && stepList.SelectedCount > 0) { DuplicateSelected(); return true; }
                if ((keyData == (Keys.Alt | Keys.Up) || keyData == (Keys.Alt | Keys.Down)) && stepList.SelectedCount > 0)
                {
                    var pick = stepList.Selected.OrderBy(x => x).ToList();
                    bool up = (keyData & Keys.KeyCode) == Keys.Up;
                    int from = up ? pick[0] : pick[pick.Count - 1];
                    StepUpDown(from, up);
                    return true;
                }
            }
            if (pages[TabFlow].Visible && !TypingInTextBox() && !ClickEngine.IsRunning && !recording)
            {
                if (keyData == (Keys.Control | Keys.Z)) { UndoSteps(); return true; }
                if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { RedoSteps(); return true; }
            }
            if (pages[TabKeys].Visible && !TypingInTextBox() && !ClickEngine.IsRunning && !recording)
            {
                if (keyData == (Keys.Control | Keys.Z)) { UndoSteps(); return true; }
                if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { RedoSteps(); return true; }
                if (keyData == (Keys.Control | Keys.V)) { PasteSteps(stepList.SelectedCount > 0 ? stepList.Selected.Last() + 1 : cfg.Steps.Count, false); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool TypingInTextBox()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            return c is TextBoxBase;
        }

        // ----- step menu, pictures, sharing

        void OpenScreenshots()
        {
            try { Directory.CreateDirectory(ClickEngine.ShotDir); System.Diagnostics.Process.Start("explorer.exe", "\"" + ClickEngine.ShotDir + "\""); }
            catch (Exception ex) { Flash("Couldn't open the folder: " + ex.Message); }
        }

        void ShowStepMenu(StepRow row)
        {
            if (ClickEngine.IsRunning || recording) return;
            int i = row.Index;
            if (Logic.IsLogic(row.S.Kind) && !(stepList.SelectedCount > 1 && stepList.Selected.Contains(i))) { ShowLogicMenu(row); return; }
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            Action<string, Action, bool> add = (text, act, on) =>
            {
                var it = new ToolStripMenuItem(text) { Enabled = on, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(act);
                m.Items.Add(it);
            };
            var pick = stepList.Selected.ToList();
            if (pick.Count > 1 && pick.Contains(i))
            {
                add("Copy " + pick.Count + " steps", () => CopySteps(pick.Select(k => cfg.Steps[k]).ToList()), true);
                add("Duplicate " + pick.Count + " steps", DuplicateSelected, cfg.Steps.Count + pick.Count <= 500);
                add("Paste below", () => PasteSteps(pick.Last() + 1, false), HasCodeOnClipboard());
                bool allOff = pick.Where(k => cfg.Steps[k].HasSwitch).All(k => cfg.Steps[k].Off);
                add((allOff ? "Turn on " : "Turn off (skip) ") + pick.Count + " steps", () => SetStepsOff(pick, !allOff), true);
                add("Put them in a block...", () => ShowWrapMenu(row, MenuPoint(row), pick), true);
                m.Items.Add(new ToolStripSeparator());
                add("Delete " + pick.Count + " steps", () => DeleteSteps(pick), true);
                m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
                m.Show(row, MenuPoint(row));
                return;
            }
            bool flow = row.S.Kind == StepKind.Repeat || row.S.Kind == StepKind.If || row.S.Kind == StepKind.Counter;
            add("Play from here", () => PlayFromStep(i), true);
            add("Step by step from here", () => StartDebug(i), true);
            add("Test this step", () => TestStep(i), !flow);
            m.Items.Add(new ToolStripSeparator());
            add(string.IsNullOrEmpty(row.S.Note) ? "Add a note..." : "Edit note...", () => EditStepNote(i), true);
            if (row.S.Kind == StepKind.Hold)
                add(row.S.Ms2 > row.S.Ms ? "Random length (change)..." : "Random length...", () => EditHoldRange(i), true);
            if (row.S.Kind == StepKind.SetVar) add("Build it with dropdowns...", () => BuildSetStep(i), true);
            if (row.S.Kind == StepKind.WaitWindow)
            {
                add("Pick an open window...", () => ShowWindowMenu(row), true);
                add(row.S.Ms > 0 ? "Give up after " + (row.S.Ms / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) + " s (change)..." : "Give up after some time...", () => EditWindowLimit(i), row.S.Button != 2);
            }
            if (row.S.Kind == StepKind.Screenshot) add("Open the Screenshots folder", OpenScreenshots, true);
            if (row.S.IsJump && (row.S.Kind != StepKind.Counter || row.S.Button == 1))
            {
                var go = new ToolStripMenuItem("Go to a step by its note") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                for (int k = 0; k < cfg.Steps.Count; k++)
                {
                    var note = cfg.Steps[k].Note;
                    if (string.IsNullOrEmpty(note) || k == i || (row.S.Kind == StepKind.Repeat && k >= i)) continue;
                    if (MacroStep.FindNote(cfg.Steps, note) != k) continue;   // same note twice: the first one
                    int kk = k;
                    var it = new ToolStripMenuItem("Step " + (k + 1) + ":  " + note) { Font = string.Equals(row.S.Goto, note, StringComparison.OrdinalIgnoreCase) ? Theme.F(12.5f, true) : m.Font };
                    it.Click += (s, e) => BeginInvoke(new Action(() => SetJumpTarget(i, kk)));
                    go.DropDownItems.Add(it);
                }
                if (go.DropDownItems.Count == 0) { go.Enabled = false; go.Text = "Go to a step by its note (give a step a note first)"; }
                m.Items.Add(go);
            }
            add(row.S.Off ? "Turn on" : "Turn off (skip it)", () => SetStepsOff(new List<int> { i }, !row.S.Off), true);
            add("Put it in a block...", () => ShowWrapMenu(row, MenuPoint(row), new List<int> { i }), true);
            m.Items.Add(new ToolStripSeparator());
            add("Move up   (Alt+Up)", () => StepUpDown(i, true), i > 0);
            add("Move down   (Alt+Down)", () => StepUpDown(i, false), i < cfg.Steps.Count - 1);
            add("Duplicate", () => DuplicateStep(i), cfg.Steps.Count < 500);
            add("Copy", () => CopySteps(new List<MacroStep> { cfg.Steps[i] }), true);
            add("Paste below", () => PasteSteps(i + 1, false), HasCodeOnClipboard());
            m.Items.Add(new ToolStripSeparator());
            add("Delete", () => OnStepAction(row, "delete"), true);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(row, MenuPoint(row));
        }

        /// <summary>Turns steps off (the run skips them, they stay in the list) or back on.</summary>
        void SetStepsOff(List<int> which, bool off)
        {
            if (ClickEngine.IsRunning || recording || which.Count == 0) return;
            var sel = stepList.Selected.ToList();
            which = which.Where(k => k >= 0 && k < cfg.Steps.Count && cfg.Steps[k].HasSwitch).ToList();   // Else / End rows go with their block
            if (which.Count == 0) return;
            foreach (int k in which) cfg.Steps[k].Off = off;
            RebuildSteps();
            if (sel.Count > 1) stepList.SetSelection(sel);
            cfg.Save();
            StepsCommitted();
            Flash(which.Count == 1 ? "Step " + (which[0] + 1) + (off ? " is off. The run skips it." : " is on again")
                                   : which.Count + " steps " + (off ? "turned off" : "turned on"));
        }

        /// <summary>What's wrong with a Set, If "Math" or Read number step (null if nothing).</summary>
        static string MathProblem(MacroStep st)
        {
            string err = null, name;
            Func<Func<string, double>, double> v;
            Func<Func<string, double>, bool> t;
            if (st.Kind == StepKind.SetVar) Vars.TryParseSet(st.Text, out name, out v, out err);
            else if (st.IsMathIf) Vars.TryParseCondition(st.Text, out t, out err);
            else if (st.Kind == StepKind.ReadNumber && !Vars.IsName((st.Text ?? "").Trim()))
                err = "give the number a name (letters, digits and _), like hp";
            return err;
        }

        /// <summary>If "Math": edit its check, like "hp &lt; 30".</summary>
        void EditCondition(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            string t = PromptForm.Ask(this, "Check for step " + (i + 1),
                "Compare variables and numbers: hp < 30,  gold >= 1000,  count = 10,  a != b. Then it goes to step " + st.Target + ".", st.Text ?? "");
            if (t == null) return;
            Func<Func<string, double>, bool> test; string err;
            if (!Vars.TryParseCondition(t, out test, out err)) { Flash(err); return; }
            st.Text = t.Trim();
            if (i < stepList.Rows.Count) stepList.Rows[i].Invalidate();
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + ": if " + st.Text + ", go to step " + st.Target);
        }

        /// <summary>Points a Repeat / If / Counter at step <paramref name="to"/> (by its note, so it follows the step).</summary>
        void SetJumpTarget(int i, int to)
        {
            if (i < 0 || i >= cfg.Steps.Count || to < 0 || to >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            st.Target = to + 1;
            MacroStep.BindJumps(cfg.Steps);
            RebuildSteps();
            stepList.ScrollTo(i);
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + " goes to \"" + cfg.Steps[to].Note + "\", even when steps move");
        }

        /// <summary>Hold step: hold a random time between its length and a longest length (like Wait).</summary>
        void EditHoldRange(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            if (st.Kind != StepKind.Hold) return;
            var cc = CultureInfo.CurrentCulture;
            string cur = st.Ms2 > st.Ms ? (st.Ms2 / 1000.0).ToString("0.##", cc) : "";
            string t = PromptForm.Ask(this, "Random hold for step " + (i + 1),
                "Holds a random time between " + (st.Ms / 1000.0).ToString("0.##", cc) + " s and this many seconds. Empty = always the same.", cur, true);
            if (t == null) return;
            double sec = 0;
            t = t.Trim().Replace("s", "").Trim();
            if (t.Length > 0 && !double.TryParse(t, NumberStyles.Float, cc, out sec) && !double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec))
            {
                Flash("Type a number of seconds, like 1.5");
                return;
            }
            int ms = (int)Math.Round(Math.Min(600, Math.Max(0, sec)) * 1000);
            st.Ms2 = ms > st.Ms ? ms : 0;
            RebuildSteps();
            stepList.ScrollTo(i);
            cfg.Save();
            StepsCommitted();
            Flash(st.Ms2 > 0 ? "Step " + (i + 1) + " holds " + (st.Ms / 1000.0).ToString("0.##", cc) + " to " + (st.Ms2 / 1000.0).ToString("0.##", cc) + " s"
                             : "Step " + (i + 1) + " holds the same time every round");
        }

        /// <summary>A short note on a step, shown above it (like "sell loop" or "open shop").</summary>
        void EditStepNote(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            string t = PromptForm.Ask(this, "Note for step " + (i + 1), "A short label, like Sell loop or Open shop. Empty removes it.", st.Note ?? "", true);
            if (t == null) return;
            t = t.Replace("\r", " ").Replace("\n", " ").Trim();
            if (t.Length > Settings.NoteMax) t = t.Substring(0, Settings.NoteMax);
            if (t == (st.Note ?? "")) return;
            if (t.Length > 0 && cfg.Steps.Where((x, k) => k != i).Any(x => string.Equals(x.Note, t, StringComparison.OrdinalIgnoreCase)))
            {
                Flash("Another step already has the note \"" + t + "\". Jumps go to the first one.");
            }
            MacroStep.RenameNote(cfg.Steps, st.Note, t);
            st.Note = t;
            RebuildSteps();
            stepList.ScrollTo(i);
            cfg.Save();
            StepsCommitted();
            Flash(t.Length == 0 ? "Note removed" : "Step " + (i + 1) + ": \"" + t + "\"");
        }

        void PlayFromStep(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            if (segMode.SelectedIndex != 4) segMode.SelectedIndex = 4;
            startStepOverride = i;
            startedFromButton = true;
            Flash("Playing from step " + (i + 1));
            StartClicking(1000);
        }

        void TestStep(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            testStepOverride = cfg.Steps[i].Clone();
            testStepOverride.Off = false;   // testing a turned-off step still runs it once
            startedFromButton = true;
            Flash("Testing step " + (i + 1) + " once");
            StartClicking(1000);
        }

        /// <summary>
        /// Puts the steps in a new order. Repeat / If / Counter keep pointing at the same step
        /// even when it moved (by step, not by number). Then saves, records undo and re-selects.
        /// </summary>
        void ApplyStepOrder(List<MacroStep> order, IEnumerable<MacroStep> select = null)
        {
            var old = cfg.Steps.ToList();
            for (int k = 0; k < order.Count; k++)
            {
                var st = order[k];
                if (st.Kind == StepKind.FindAny && old.Contains(st))
                {
                    var bs = st.Branches();
                    foreach (var b in bs)
                    {
                        if (b.Target < 1 || b.Target > old.Count) continue;
                        int ni = order.IndexOf(old[b.Target - 1]);
                        b.Target = ni >= 0 ? ni + 1 : Math.Max(1, Math.Min(order.Count, b.Target));
                    }
                    st.SetBranches(bs);
                    continue;
                }
                if (st.Kind != StepKind.Repeat && st.Kind != StepKind.If && st.Kind != StepKind.Counter) continue;
                if (!old.Contains(st)) continue;                     // new copies keep their numbers
                if (st.Target >= 1 && st.Target <= old.Count)
                {
                    int ni = order.IndexOf(old[st.Target - 1]);
                    st.Target = ni >= 0 ? ni + 1 : Math.Max(1, Math.Min(order.Count, st.Target));
                }
                if (st.Kind == StepKind.Repeat && st.Target > k) st.Target = Math.Max(1, k);   // Repeat only goes back
            }
            cfg.Steps.Clear();
            cfg.Steps.AddRange(order);
            RebuildSteps();
            CollectSettings();
            cfg.Save();
            StepsCommitted();
            if (select != null)
            {
                var idx = select.Select(x => order.IndexOf(x)).Where(x => x >= 0).ToList();
                if (idx.Count > 1) stepList.SetSelection(idx);
                if (idx.Count > 0) stepList.ScrollTo(idx[0]);
            }
        }

        /// <summary>Drag (or up / down): moves a step, or the whole picked group if it's part of one.</summary>
        void MoveSteps(int from, int to)
        {
            if (ClickEngine.IsRunning || recording) return;
            var list = cfg.Steps.ToList();
            if (from < 0 || from >= list.Count) return;
            var pick = stepList.Selected.ToList();
            if (pick.Count > 1 && pick.Contains(from))
            {
                var block = pick.Select(k => list[k]).ToList();
                var rest = list.Where((x, k) => !pick.Contains(k)).ToList();
                int at = Math.Max(0, Math.Min(rest.Count, to - pick.IndexOf(from)));
                rest.InsertRange(at, block);
                ApplyStepOrder(rest, block);
                Flash("Moved " + block.Count + " steps");
                return;
            }
            if (MoveBlock(from, to)) return;
            var item = list[from];
            list.RemoveAt(from);
            list.Insert(Math.Max(0, Math.Min(list.Count, to)), item);
            ApplyStepOrder(list, new[] { item });
            KeepPicked(item);
        }

        /// <summary>Up / down by one place (menu, Alt+Up / Alt+Down): a block header hops over the step after its End.</summary>
        void StepUpDown(int i, bool up)
        {
            int n = cfg.Steps.Count;
            if (i < 0 || i >= n) return;
            if (up) { if (i > 0) MoveSteps(i, i - 1); return; }
            var sh = Logic.Build(cfg.Steps);
            int last = sh.IsOpener(i) ? Math.Min(sh.N - 1, sh.End[i]) : i;
            if (last < n - 1) MoveSteps(i, last + 1);
        }

        /// <summary>After moving one step, keep it picked, so Alt+Up / Alt+Down can keep moving it.</summary>
        void KeepPicked(MacroStep s)
        {
            int at = cfg.Steps.IndexOf(s);
            if (at >= 0) stepList.SetSelection(new[] { at });
        }

        void DeleteSteps(List<int> which)
        {
            if (ClickEngine.IsRunning || recording || which.Count == 0) return;
            which = ExpandBlockRows(which);
            var list = cfg.Steps.ToList();
            var keep = list.Where((x, k) => !which.Contains(k)).ToList();
            ApplyStepOrder(keep);
            Flash(which.Count == 1 ? "Step " + (which[0] + 1) + " deleted" : which.Count + " steps deleted. Ctrl+Z brings them back.");
        }

        void DuplicateSelected()
        {
            var pick = stepList.Selected.ToList();
            if (pick.Count == 0 || ClickEngine.IsRunning || recording) return;
            var list = cfg.Steps.ToList();
            if (list.Count + pick.Count > 500) { Flash("A macro can have up to 500 steps"); return; }
            var copies = pick.Select(k => list[k].Clone()).ToList();
            list.InsertRange(pick.Last() + 1, copies);
            ApplyStepOrder(list, copies);
            Flash(copies.Count + " steps duplicated");
        }

        void DuplicateStep(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count || cfg.Steps.Count >= 500) return;
            cfg.Steps.Insert(i + 1, cfg.Steps[i].Clone());
            RebuildSteps();
            stepList.ScrollTo(i + 1);
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + " duplicated");
        }

        static bool HasCodeOnClipboard()
        {
            try { return Clipboard.ContainsText() && Clipboard.GetText().Contains("AUTOCLICKER-MACRO-"); } catch { return false; }
        }

        void CopySteps(List<MacroStep> steps, bool whole = false)
        {
            try
            {
                Clipboard.SetText(Settings.MacroCode(steps, whole ? cfg.MacroGapMs : 0, whole ? cfg.MacroSpeed : 1));
                int imgs = steps.Count(st => st.UsesPictures);
                Flash((whole ? "Macro code copied (" + steps.Count + " steps)" : steps.Count == 1 ? "Step copied" : steps.Count + " steps copied") + (imgs > 0 ? ". Pictures aren't in the code: share those files too." : ". Paste it anywhere."));
            }
            catch (Exception ex) { Flash("Couldn't copy: " + ex.Message); }
        }

        /// <summary>Pastes a macro code: inserts its steps at <paramref name="at"/>, or replaces the whole macro.</summary>
        void PasteSteps(int at, bool replace)
        {
            if (ClickEngine.IsRunning || recording) return;
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            List<MacroStep> steps; double gap, speed;
            if (!Settings.TryMacroCode(text, out steps, out gap, out speed))
            {
                Flash("No macro code on the clipboard. Copy one first (Share > Copy macro code).");
                return;
            }
            if (replace)
            {
                cfg.Steps = steps;
                cfg.MacroGapMs = gap; cfg.MacroSpeed = speed;
                stepGap.Value = gap; stepSpeedM.Value = speed;
            }
            else
            {
                int room = 500 - cfg.Steps.Count;
                if (room <= 0) { Flash("That's the limit (500 steps)"); return; }
                if (steps.Count > room) steps = steps.Take(room).ToList();
                cfg.Steps.InsertRange(Math.Max(0, Math.Min(cfg.Steps.Count, at)), steps);
            }
            RebuildSteps();
            if (!replace) stepList.ScrollTo(Math.Min(cfg.Steps.Count - 1, at));
            cfg.Save();
            StepsCommitted();
            RefreshTargets();
            int missing = steps.Count(st => st.Pictures().Any(p => !targets.Any(t => t.Name == p)));
            Flash("Pasted " + steps.Count + (steps.Count == 1 ? " step" : " steps") + ". Ctrl+Z undoes it."
                  + (missing > 0 ? " " + missing + " use pictures you don't have yet." : ""));
        }

        void ShowShareMenu()
        {
            if (ClickEngine.IsRunning || recording) return;
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            Action<string, Action, bool> add = (text, act, on) =>
            {
                var it = new ToolStripMenuItem(text) { Enabled = on, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(act);
                m.Items.Add(it);
            };
            bool code = HasCodeOnClipboard();
            add("Copy macro code", () => { CollectSettings(); CopySteps(cfg.Steps, true); }, cfg.Steps.Count > 0);
            add("Paste code: add to the end", () => PasteSteps(cfg.Steps.Count, false), code);
            add("Paste code: replace this macro", () => PasteSteps(0, true), code);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(btnShare, new Point(0, btnShare.Height));
        }

        // ----- pause while you use the mouse

        TouchWatch touchHook;

        void StartTouchWatch(bool on)
        {
            if (on && touchHook == null)
            {
                touchHook = new TouchWatch(ClickEngine.UserTouched);   // its own thread: a busy window never holds up the mouse
                if (!touchHook.Active) { touchHook.Dispose(); touchHook = null; }
            }
            else if (!on && touchHook != null) { touchHook.Dispose(); touchHook = null; }
        }

        // ----- spots follow the game window

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECTW r);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        struct RECTW { public int L, T, R, B; }

        /// <summary>The inside of a window (no title bar or borders), in screen pixels.</summary>
        static Rectangle ClientArea(IntPtr h)
        {
            try
            {
                RECTW r;
                if (h == IntPtr.Zero || IsIconic(h) || !GetClientRect(h, out r)) return Rectangle.Empty;
                var p = Point.Empty;
                if (!ClientToScreen(h, ref p)) return Rectangle.Empty;
                return new Rectangle(p.X, p.Y, r.R - r.L, r.B - r.T);
            }
            catch { return Rectangle.Empty; }
        }

        /// <summary>The linked game's window: the one in front if it's the game, otherwise its main window.</summary>
        IntPtr FindGameWindow()
        {
            if (string.IsNullOrEmpty(cfg.WinApp)) return IntPtr.Zero;
            try
            {
                foreach (IntPtr cand in new[] { GetForegroundWindow(), lastOtherFg })
                {
                    if (cand == IntPtr.Zero) continue;
                    IntPtr root = GetAncestor(cand, 2);
                    if (root == IntPtr.Zero) root = cand;
                    if (string.Equals(ProcessNameOf(root), cfg.WinApp, StringComparison.OrdinalIgnoreCase)) return root;
                }
                foreach (var pr in System.Diagnostics.Process.GetProcessesByName(cfg.WinApp))
                    using (pr) if (pr.MainWindowHandle != IntPtr.Zero) return pr.MainWindowHandle;
            }
            catch { }
            return IntPtr.Zero;
        }

        void LinkGameWindow()
        {
            if (ClickEngine.IsRunning) return;
            Rectangle area = Rectangle.Empty;
            string app = WithWindowHidden(() =>
            {
                var p = PickOverlay.Pick("Click your game window. Its spots will follow it when it moves.     Esc to cancel");
                if (!p.HasValue) return null;
                IntPtr w = WindowFromPoint(p.Value);
                IntPtr root = w == IntPtr.Zero ? IntPtr.Zero : GetAncestor(w, 2);
                if (root == IntPtr.Zero) root = w;
                area = ClientArea(root);
                return ProcessNameOf(root);
            });
            if (string.IsNullOrEmpty(app) || area.Width <= 0)
            {
                if (app != null) Flash("That window can't be linked. Click the game itself.");
                applying = true; tglFollowWin.Checked = cfg.FollowWin; applying = false;
                return;
            }
            cfg.WinApp = app;
            cfg.WinRect = area;
            cfg.FollowWin = true;
            applying = true; tglFollowWin.Checked = true; applying = false;
            cfg.Save();
            UpdateWinInfo();
            Flash("Linked to " + app + ". Your spots now follow its window.");
        }

        /// <summary>Checks if the linked game can be seen while covered, and says what to expect.</summary>
        void TestBackgroundClicks()
        {
            if (ClickEngine.IsRunning) return;
            if (string.IsNullOrEmpty(cfg.WinApp)) { LinkGameWindow(); if (string.IsNullOrEmpty(cfg.WinApp)) return; }
            IntPtr h = FindGameWindow();
            if (h == IntPtr.Zero) { Flash(cfg.WinApp + " isn't open. Open the game, then press Test again.", 4500); return; }
            int k = ImageFinder.CheckWindow(h);
            string seen = k == 0
                ? "Autoclicker can see " + cfg.WinApp + " even when other windows cover it, so pictures and colors work in the background."
                : k == 1
                ? cfg.WinApp + " is minimized. Restore it (it can stay behind other windows), then press Test again. A minimized game can't be seen or clicked."
                : cfg.WinApp + " looks black when Autoclicker reads it in the background. Clicks may still work, but steps that look for pictures or colors will need the game in front.";
            if (k == 0)
            {
                var ask = MessageBox.Show(this, seen + "\n\n"
                    + "Try one real click now? You pick a spot in the game where a click is safe and shows something (a button, a menu, a tab). "
                    + "Autoclicker clicks it in the background and watches if the game changes.",
                    "Click without moving my mouse", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ask != DialogResult.Yes) return;
                Point? at = WithWindowHidden(() => PickOverlay.Pick("Click a spot in " + cfg.WinApp + " where a click is safe and shows something.     Esc to cancel"));
                if (at == null) return;
                btnTestBg.Locked = true;
                Flash("Testing a background click...", 3000);
                var spot = at.Value;
                new System.Threading.Thread(() =>
                {
                    int r = ClickEngine.BgTestClick(h, spot);
                    try { BeginInvoke(new Action(() => { btnTestBg.Locked = ClickEngine.IsRunning; ShowBgTestResult(r); })); } catch { }
                }) { IsBackground = true, Name = "Background click test" }.Start();
                return;
            }
            MessageBox.Show(this, seen + "\n\n"
                + "Clicks: some games (often Roblox and full screen games) only listen to the real mouse and ignore clicks sent this way. "
                + "To check, turn the switch on, start a short macro, and watch the game while you use your mouse somewhere else.\n\n"
                + "While it runs in the background, keys go to the game too, and pausing when you move the mouse is off.",
                "Click without moving my mouse", MessageBoxButtons.OK, k == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void ShowBgTestResult(int r)
        {
            string app = cfg.WinApp;
            string text = r == 0 ? "Works here: " + app + " changed after the background click. Your mouse stayed where it was."
                        : r == 1 ? "No change: " + app + " didn't react to the background click. It probably only listens to the real mouse, so keep this switch off for it."
                                   + "\n\n(If that spot really does nothing when clicked, press Test again and pick a button.)"
                        : r == 2 ? "Can't tell: " + app + " keeps changing around that spot by itself. Press Test again and pick a calmer spot, or start a short macro and watch the game."
                        : "Autoclicker couldn't see " + app + " in the background. Make sure it isn't minimized, then try again.";
            MessageBox.Show(this, text + "\n\nWhile it runs in the background, keys go to the game too, and pausing when you move the mouse is off.",
                "Click without moving my mouse", MessageBoxButtons.OK, r == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void UpdateWinInfo()
        {
            if (winInfo == null) return;
            winInfo.Sub = string.IsNullOrEmpty(cfg.WinApp) ? "Not linked yet. Press Link and click your game."
                        : (cfg.FollowWin ? "Following " : "Linked to ") + cfg.WinApp + " (" + cfg.WinRect.Width + " \u00d7 " + cfg.WinRect.Height + ")";
            winInfo.Invalidate();
            btnLinkWin.Text = string.IsNullOrEmpty(cfg.WinApp) ? "Link" : "Relink";
            btnLinkWin.Invalidate();
            RefreshClickSummary();
        }

        /// <summary>
        /// If the linked game window moved or changed size since the spots were set, moves every spot with it
        /// (fixed spot, sequence points, all macros, search area). Returns false if the run should not start.
        /// </summary>
        bool RebaseSpots(bool starting)
        {
            RescaleForScreens();
            if (!cfg.FollowWin || string.IsNullOrEmpty(cfg.WinApp) || cfg.WinRect.Width <= 0) return true;
            var now = ClientArea(FindGameWindow());
            if (now.Width <= 0)
            {
                if (starting) Flash("Open " + cfg.WinApp + " first (your spots follow its window). Or turn that off in Click > Options.");
                return !starting;
            }
            var o = cfg.WinRect;
            if (now == o) return true;
            double sx = now.Width / (double)o.Width, sy = now.Height / (double)o.Height;
            MapAllSpots(p => new Point(now.X + (int)Math.Round((p.X - o.X) * sx), now.Y + (int)Math.Round((p.Y - o.Y) * sy)));
            cfg.WinRect = now;
            cfg.Save();
            Log.Info("Spots moved with " + cfg.WinApp + ": " + o + " -> " + now);
            if (!starting) { RebuildPoints(); RebuildSteps(); }
            UpdatePositionUi();
            UpdateWinInfo();
            return true;
        }

        /// <summary>The size the game is drawn at now: "w720" (the linked window is 720 pixels high) or "s1080" (the main screen).</summary>
        string PictureRef(IntPtr gameWindow)
        {
            if (gameWindow != IntPtr.Zero)
            {
                var a = ClientArea(gameWindow);
                if (a.Height > 0) return "w" + a.Height.ToString(CultureInfo.InvariantCulture);
            }
            if (!string.IsNullOrEmpty(cfg.WinApp) && cfg.FollowWin) return "";   // its window isn't open: don't guess
            return "s" + Screen.PrimaryScreen.Bounds.Height.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Gallery macros fit any screen: each picture the run uses is resized by how much bigger or smaller the game is
        /// drawn now than when the picture was captured (pictures without a size yet get today's). Spots already follow.
        /// </summary>
        void FitPictures(ClickJob job, IntPtr gameWindow)
        {
            try
            {
                string now = PictureRef(gameWindow);
                if (now.Length < 2) return;
                int nowH = int.Parse(now.Substring(1), CultureInfo.InvariantCulture);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in job.Targets) used.Add(t.Name);
                if (job.StopImage != null) used.Add(job.StopImage.Name);
                foreach (var st in (job.Steps ?? new MacroStep[0]).Concat((job.SlotSteps ?? new MacroStep[0][]).Where(sl => sl != null).SelectMany(sl => sl)))
                    foreach (var n in st.Pictures()) used.Add(n);
                // each picture's file, to tell when it was captured again (then it's at today's size)
                var files = new Dictionary<string, Template>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in job.Targets.Concat(job.StepImages.Values).Concat(new[] { job.StopImage }))
                    if (t != null && !files.ContainsKey(t.Name)) files[t.Name] = t;
                bool stamped = false;
                var scale = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
                foreach (var n in used)
                {
                    Template file;
                    if (!files.TryGetValue(n, out file) || file.IsColor) continue;
                    string fileTime = file.Stamp.Ticks.ToString(CultureInfo.InvariantCulture);
                    string v, r;
                    cfg.PicRefs.TryGetValue(n, out v);
                    int semi = (v ?? "").IndexOf(';');
                    r = semi >= 0 ? v.Substring(0, semi) : v ?? "";
                    // no size yet, or the picture was captured again since: it's at today's size
                    if (r.Length < 2 || (semi >= 0 && v.Substring(semi + 1) != fileTime))
                    {
                        cfg.PicRefs[n] = now + ";" + fileTime;
                        stamped = true;
                        continue;
                    }
                    if (semi < 0) { cfg.PicRefs[n] = r + ";" + fileTime; stamped = true; }   // just imported: remember this file
                    int h;
                    if (r[0] != now[0] || !int.TryParse(r.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out h) || h <= 0) continue;
                    float k = nowH / (float)h;
                    if (Math.Abs(k - 1) >= 0.04f && k >= 0.4f && k <= 2.5f) scale[n] = k;
                }
                if (stamped) cfg.Save();
                if (scale.Count == 0) return;
                var made = new Dictionary<Template, Template>();
                Func<Template, Template> fit = t =>
                {
                    float k;
                    if (t == null || t.IsColor || !scale.TryGetValue(t.Name, out k)) return t;
                    Template s;
                    if (!made.TryGetValue(t, out s)) made[t] = s = t.Scaled(k) ?? t;
                    return s;
                };
                job.Targets = job.Targets.Select(fit).ToList();
                job.StopImage = fit(job.StopImage);
                foreach (var n in job.StepImages.Keys.ToList()) if (used.Contains(n)) job.StepImages[n] = fit(job.StepImages[n]);
                var opts = new Dictionary<Template, PicOpt>();
                foreach (var kv in job.Opts)
                {
                    var t = fit(kv.Key);
                    var o = kv.Value;
                    if (t != kv.Key && o.SpotX >= 0) { o.SpotX = (int)Math.Round(o.SpotX * t.RunScale); o.SpotY = (int)Math.Round(o.SpotY * t.RunScale); }
                    opts[t] = o;
                }
                job.Opts = opts;
                string pct = string.Join(", ", scale.Values.Select(k => (int)Math.Round(k * 100)).Distinct().Select(p => p + "%"));
                Log.Info("Pictures fit this screen: " + scale.Count + " resized (" + pct + "), game drawn at " + now);
                Flash(scale.Count + (scale.Count == 1 ? " picture was" : " pictures were") + " made on another screen size, so they're resized to " + pct + " for this run", 4500);
            }
            catch (Exception ex) { Log.Error(ex, "fit pictures"); }
        }

        /// <summary>
        /// Moves every saved spot through <paramref name="f"/>: fixed spot, sequence points, every macro's spots and
        /// areas, the Find image box and each picture's own box. Gives how many spots it moved.
        /// </summary>
        int MapAllSpots(Func<Point, Point> f)
        {
            int moved = 0;
            Func<int, int, Point> m = (x, y) => { var q = f(new Point(x, y)); if (q.X != x || q.Y != y) moved++; return q; };
            Func<Rectangle, Rectangle> mr = r =>
            {
                if (r.IsEmpty) return r;
                var a = f(new Point(r.Left, r.Top)); var b = f(new Point(r.Right, r.Bottom));
                return Rectangle.FromLTRB(a.X, a.Y, Math.Max(a.X + 1, b.X), Math.Max(a.Y + 1, b.Y));
            };
            if (cfg.X != -1 || cfg.Y != -1) { var q = m(cfg.X, cfg.Y); cfg.X = q.X; cfg.Y = q.Y; }   // -1, -1 = no fixed spot yet
            cfg.Click.Area = mr(cfg.Click.Area);
            if (cfg.Click.Watch > 0) { var q = m(cfg.Click.WatchX, cfg.Click.WatchY); cfg.Click.WatchX = q.X; cfg.Click.WatchY = q.Y; }
            foreach (var p in cfg.Points.Concat(cfg.SeqLib.SelectMany(l => l.Points)))   // the other sequences too: one can play another
            {
                Point q;
                if (p.EyeOn || (p.IsGroup && p.ColorMode > 0)) { q = m(p.EyeX, p.EyeY); p.EyeX = q.X; p.EyeY = q.Y; }
                if (p.IsGroup) continue;
                q = m(p.X, p.Y); p.X = q.X; p.Y = q.Y;
                if (p.Kind == 2) { q = m(p.X2, p.Y2); p.X2 = q.X; p.Y2 = q.Y; }
            }
            foreach (var slot in cfg.Slots)
                foreach (var st in slot)
                {
                    if (Logic.HasCond(st)) st.Text = Logic.MoveSpots(st.Text, m);   // the spots its check looks at
                    if (Places.HasLook(st)) st.Goto = Logic.MoveSpots(st.Goto, m);
                    if (!st.At) continue;
                    var q = m(st.X, st.Y); st.X = q.X; st.Y = q.Y;
                    if (st.Kind == StepKind.Drag || st.Kind == StepKind.ReadNumber) { q = m(st.X2, st.Y2); st.X2 = q.X; st.Y2 = q.Y; }
                }
            cfg.ImgArea = mr(cfg.ImgArea);
            foreach (var o in cfg.ImgOpts.Values) o.Area = mr(o.Area);
            return moved;
        }

        /// <summary>The screens as text, main screen first then left to right: "0,0,1920,1080|1920,0,2560,1440".</summary>
        static string ScreenLayout()
        {
            return string.Join("|", Screen.AllScreens.OrderBy(sc => sc.Primary ? 0 : 1).ThenBy(sc => sc.Bounds.X).ThenBy(sc => sc.Bounds.Y)
                .Select(sc => sc.Bounds.X + "," + sc.Bounds.Y + "," + sc.Bounds.Width + "," + sc.Bounds.Height));
        }

        static List<Rectangle> ParseLayout(string v)
        {
            var list = new List<Rectangle>();
            foreach (var part in (v ?? "").Split('|'))
            {
                var f = part.Split(',');
                int x, y, w, h;
                if (f.Length == 4 && int.TryParse(f[0], out x) && int.TryParse(f[1], out y) && int.TryParse(f[2], out w) && int.TryParse(f[3], out h) && w > 0 && h > 0)
                    list.Add(new Rectangle(x, y, w, h));
            }
            return list;
        }

        /// <summary>
        /// Your screens changed size (a new resolution, a different monitor, or moved to another PC): every spot keeps
        /// its place on its screen, scaled to the new size. Spots on a screen that's gone move to the main screen.
        /// Not needed when the spots follow a game window (that already moves them).
        /// </summary>
        void RescaleForScreens()
        {
            string now = ScreenLayout();
            if (cfg.ScrLayout == now) return;
            var old = ParseLayout(cfg.ScrLayout);
            var cur = ParseLayout(now);
            cfg.ScrLayout = now;
            bool follows = cfg.FollowWin && !string.IsNullOrEmpty(cfg.WinApp) && cfg.WinRect.Width > 0;
            if (old.Count == 0 || cur.Count == 0 || follows) { cfg.Save(); return; }   // first time here: just remember them
            int moved = MapAllSpots(p =>
            {
                int i = old.FindIndex(r => r.Contains(p));
                if (i < 0) i = Enumerable.Range(0, old.Count).OrderBy(k => Dist(old[k], p)).First();   // just off a screen's edge
                var o = old[i];
                var n = cur[i < cur.Count ? i : 0];
                if (o == n) return p;
                return new Point(n.X + (int)Math.Round((p.X - o.X) * (double)n.Width / o.Width), n.Y + (int)Math.Round((p.Y - o.Y) * (double)n.Height / o.Height));
            });
            cfg.Save();
            if (moved == 0) return;
            Log.Info("Screens changed: " + string.Join(" | ", old) + " -> " + now + ", moved " + moved + " spots");
            if (!ClickEngine.IsRunning) { RebuildPoints(); RebuildSteps(); UpdatePositionUi(); }
            Flash("Your screen size changed, so " + moved + (moved == 1 ? " spot was" : " spots were") + " moved to fit it");
        }

        static double Dist(Rectangle r, Point p)
        {
            double dx = Math.Max(0, Math.Max(r.Left - p.X, p.X - r.Right)), dy = Math.Max(0, Math.Max(r.Top - p.Y, p.Y - r.Bottom));
            return dx * dx + dy * dy;
        }

        // ----- show my spots, dry run

        static readonly Color SpotFixed = Color.FromArgb(255, 150, 60), SpotMacro = Color.FromArgb(40, 180, 120);

        /// <summary>Every spot the current setup uses: fixed spot, sequence points, macro spots (this macro).</summary>
        List<Spot> CurrentSpots()
        {
            var list = new List<Spot>();
            int mode = segMode.SelectedIndex;
            if (AreaMode)
            {
                var spots = AreaSpots(60);
                return spots.Select((p, i) => new Spot(p, cfg.Click.AreaPath == 0 ? "" : (i + 1).ToString(), SpotFixed)).ToList();
            }
            if (mode == 1) list.Add(new Spot(new Point(cfg.X, cfg.Y), "F", SpotFixed));
            if (mode == 2 || mode == 1 || pages[TabSequence].Visible)
            {
                var nums = SeqModel.Numbers(cfg.Points);
                for (int i = 0; i < cfg.Points.Count; i++)
                    if (cfg.Points[i].HasSpot) list.Add(new Spot(new Point(cfg.Points[i].X, cfg.Points[i].Y), nums[i].ToString(), Theme.Accent1));
            }
            if (mode == 4 || pages[TabKeys].Visible)
                for (int i = 0; i < cfg.Steps.Count; i++)
                {
                    var st = cfg.Steps[i];
                    if (!st.At) continue;
                    if (st.Kind == StepKind.Click || st.Kind == StepKind.Move || st.Kind == StepKind.WaitColor || (st.Kind == StepKind.If && st.Button >= 2))
                        list.Add(new Spot(new Point(st.X, st.Y), "K" + (i + 1), SpotMacro));
                    else if (st.Kind == StepKind.Drag)
                    {
                        list.Add(new Spot(new Point(st.X, st.Y), "K" + (i + 1), SpotMacro));
                        list.Add(new Spot(new Point(st.X2, st.Y2), (i + 1) + "\u2192", SpotMacro));
                    }
                }
            if (mode == 1 && list.Count > 1) list = list.Where(x => x.Label == "F").ToList();
            return list;
        }

        /// <summary>Pins follow your edits; they hide while a run, a pick or a dry run is going, or when the window is hidden.</summary>
        void UpdateSpotPins()
        {
            spotsTick = Environment.TickCount;
            bool on = showSpots && Visible && WindowState != FormWindowState.Minimized && !ClickEngine.IsRunning && !recording && (dry == null || !dry.Running) && !picking;
            if (shapeSpots != null) SpotPins.Show(shapeSpots);
            else if (on) SpotPins.Show(CurrentSpots()); else SpotPins.Hide();
        }

        void ToggleDryRun()
        {
            if (dry != null && dry.Running) { dry.Stop(); return; }
            if (ClickEngine.IsRunning || recording) return;
            CollectSettings();
            var items = DryRunItems();
            if (items == null) return;
            if (items.Count == 0) { Flash("Nothing to show yet"); return; }
            var scr = Screen.FromPoint(items.Where(x => x.At.HasValue).Select(x => x.At.Value).DefaultIfEmpty(Cursor.Position).First()).Bounds;
            dry = new DryRun(items, scr, cfg.OverlayPos);
            dry.Finished += () =>
            {
                btnDryRun.Text = "Dry run"; btnDryRun.Primary = false; btnDryRun.Invalidate();
                Flash("Dry run done. Nothing was clicked.");
                UpdateSpotPins();
            };
            btnDryRun.Text = "Stop"; btnDryRun.Primary = true; btnDryRun.Invalidate();
            SpotPins.Hide();
            dry.Start();
        }

        List<DryRun.Item> DryRunItems()
        {
            var items = new List<DryRun.Item>();
            int mode = segMode.SelectedIndex;
            int gap = (int)Math.Max(350, Math.Min(1200, IntervalMs()));
            Func<Point?, string, string, int, DryRun.Item> I = (at, label, text, ms) => new DryRun.Item { At = at, Label = label, Text = text, Ms = ms };
            string btn = new[] { "Left", "Right", "Middle" }[Math.Max(0, Math.Min(2, cfg.Button))];
            switch (mode)
            {
                case 0:
                    Flash("Follow mouse clicks wherever your mouse is, so there's nothing to show");
                    return null;
                case 1:
                    if (AreaMode)
                    {
                        int ak = 0;
                        foreach (var p in AreaSpots(30)) { ak++; items.Add(I(p, ak.ToString(), "Click " + ak + " in the area, at " + p.X + ", " + p.Y, 350)); }
                        if (ak == 0) { Flash("Draw the area first (Pick area)"); return null; }
                        break;
                    }
                    for (int k = 0; k < 3; k++) items.Add(I(new Point(cfg.X, cfg.Y), "F", btn + " click at " + cfg.X + ", " + cfg.Y, gap));
                    break;
                case 2:
                {
                    var nums = SeqModel.Numbers(cfg.Points);
                    for (int i = 0; i < cfg.Points.Count; i++)
                    {
                        var p = cfg.Points[i];
                        if (!p.HasSpot || !SeqModel.Plays(cfg.Points, i)) continue;
                        string what = "Point " + nums[i] + (string.IsNullOrEmpty(p.Name) ? "" : " (" + p.Name + ")") + ": " + PointRow.ClickText(p) + (p.Times > 1 ? " \u00d7" + p.Times : "");
                        items.Add(I(new Point(p.X, p.Y), nums[i].ToString(), what, gap * Math.Max(1, p.Times) + p.ExtraMs));
                    }
                }
                    break;
                case 3:
                    Flash("Find image: use the test button on each picture (Image tab) to see where it's found");
                    return null;
                default:
                    var steps = cfg.Steps;
                    for (int i = 0; i < steps.Count; i++)
                    {
                        var st = steps[i];
                        if (st.Off) continue;
                        string n = "Step " + (i + 1) + (string.IsNullOrEmpty(st.Note) ? "" : " (" + st.Note + ")") + ": ";
                        Point? at = st.At ? new Point(st.X, st.Y) : (Point?)null;
                        int ms = 700;
                        string what = StepText.Describe(st, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]);
                        if (st.Kind == StepKind.Wait) ms = Math.Min(1500, Math.Max(400, st.Ms));
                        if (st.Kind == StepKind.WaitImage || st.Kind == StepKind.FindAny || st.Kind == StepKind.SetVar || st.Kind == StepKind.WaitWindow || (st.Kind == StepKind.If && st.Button < 2)) at = null;
                        items.Add(I(at, "K" + (i + 1), n + what, ms));
                        if (st.Kind == StepKind.Drag && st.At) items.Add(I(new Point(st.X2, st.Y2), (i + 1) + "\u2192", n + "drag to here", 700));
                    }
                    if (steps.Count == 0) { Flash("This macro has no steps yet"); return null; }
                    break;
            }
            return items;
        }


        // ----- macro slots

        void UpdateSlotBar()
        {
            if (slotPicker == null) return;
            int cur = cfg.CurSlot;
            slotPicker.Set(cur + 1, cfg.SlotNames[cur], SlotSummary(cur));
            if (clickSlotPicker != null) clickSlotPicker.Set(cur + 1, cfg.SlotNames[cur], SlotSummary(cur));
            string note = cfg.SlotNotes[cur];
            tips.SetToolTip(slotPicker, note.Length > 0 ? note : "Pick which macro to edit and play. You have " + Settings.SlotCount + ".");
            if (clickSlotPicker != null) tips.SetToolTip(clickSlotPicker, note.Length > 0 ? note : "Which macro Start plays");
            foreach (var fv in FlowViews()) fv.Picker.Set(cur + 1, cfg.SlotNames[cur], SlotSummary(cur));
            RefreshClickSummary();
            ShowOwnLimits();
            ShowTrigger();
            if (stepList != null) foreach (Control r in stepList.Rows) r.Invalidate();   // "Run macro" steps show macro names
        }

        /// <summary>"4 steps · F2 plays it" for the picker.</summary>
        string SlotSummary(int k)
        {
            int n = cfg.Slots[k].Count;
            string s = n == 0 ? "Empty. Record or add steps" : n + (n == 1 ? " step" : " steps");
            if (cfg.SlotTags[k].Length > 0) s = "#" + cfg.SlotTags[k] + "  ·  " + s;
            if (cfg.SlotKeys[k] != 0) s += "  ·  " + Settings.KeyName(cfg.SlotKeys[k]) + " plays it";
            return s;
        }

        void ShowSlotPicker() { ShowSlotPicker(slotPicker); }

        void ShowSlotPicker(MacroPicker anchor)
        {
            if (recording || DropGuard.JustClosed(anchor)) return;
            var items = new SlotList.Item[Settings.SlotCount];
            for (int k = 0; k < items.Length; k++)
                items[k] = new SlotList.Item
                {
                    Name = cfg.SlotNames[k], Steps = cfg.Slots[k].Count, Key = cfg.SlotKeys[k] != 0 ? Settings.KeyName(cfg.SlotKeys[k]) : null,
                    Note = cfg.SlotNotes[k], Tag = cfg.SlotTags[k], Fav = cfg.SlotFavs[k]
                };
            var list = new SlotList(items, cfg.CurSlot, Math.Max(anchor.Width, Theme.S(340)));
            list.Picked += k => BeginInvoke(new Action(() => SelectSlot(k)));
            list.Rename += k => BeginInvoke(new Action(() => RenameSlot(k)));
            list.Star += k => { cfg.SlotFavs[k] = !cfg.SlotFavs[k]; cfg.Save(); Flash(cfg.SlotFavs[k] ? "Starred \"" + cfg.SlotNames[k] + "\": it's at the top of your macros" : "Unstarred \"" + cfg.SlotNames[k] + "\""); };
            anchor.Open = true;
            var dd = SlotList.ShowUnder(anchor, list);
            dd.Closed += (s, e) => anchor.Open = false;
        }

        /// <summary>New: the next empty macro, with a name you type.</summary>
        void NewSlot()
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then start a new macro"); return; }
            int k = -1;
            for (int d = 0; d < Settings.SlotCount && k < 0; d++)
            {
                int j = (cfg.CurSlot + d) % Settings.SlotCount;
                if (cfg.Slots[j].Count == 0) k = j;
            }
            if (k < 0) { Flash("All " + Settings.SlotCount + " macros have steps. Clear one first (the ... button)."); return; }
            string name = PromptForm.Ask(this, "New macro", "A short name, like Farm, Rebirth or Sell", "Macro " + (k + 1));
            if (name == null) return;
            name = name.Trim();
            if (name.Length == 0) name = "Macro " + (k + 1);
            if (name.Length > 24) name = name.Substring(0, 24);
            cfg.SlotNames[k] = name;
            if (k != cfg.CurSlot) SelectSlot(k);
            cfg.Save();
            UpdateHotkeyLabels();
            UpdateSlotBar();
            newSlotCount++;
            Flash("\"" + name + "\" is ready. Press Record or Add step.");
        }

        void SelectSlot(int k)
        {
            if (k < 0 || k >= Settings.SlotCount || k == cfg.CurSlot) return;
            if (ClickEngine.IsRunning || recording) { UpdateSlotBar(); Flash("Stop the run first, then switch macros"); return; }
            CancelStepCapture();
            KeepVersions(cfg.CurSlot);
            cfg.CurSlot = k;
            bool droppedText = textForm != null && textForm.Visible && textForm.Dirty;
            cfg.Save();
            RebuildSteps();
            ResetUndo();
            UpdateSlotBar();
            int n = cfg.Steps.Count;
            Flash(cfg.SlotNames[k] + (n == 0 ? " is empty. Record or add steps." : ": " + n + (n == 1 ? " step" : " steps")));
            SyncTextView(true);
            if (droppedText) Flash("The text view now shows " + cfg.SlotNames[k] + ". Changes you didn't apply there were dropped.");
        }

        void ShowSlotMenu()
        {
            if (ClickEngine.IsRunning || recording) return;
            int k = cfg.CurSlot;
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            Action<ToolStripItemCollection, string, Action, bool> add = (items, text, act, on) =>
            {
                var it = new ToolStripMenuItem(text) { Enabled = on, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(act);
                items.Add(it);
            };
            add(m.Items, "Edit as text...   (Ctrl+T)", ShowTextView, true);
            add(m.Items, "Rename \"" + cfg.SlotNames[k] + "\"...", () => RenameSlot(k), true);
            add(m.Items, cfg.SlotNotes[k].Length > 0 || cfg.SlotTags[k].Length > 0 ? "Edit note and tag..." : "Add a note and tag...", () => EditSlotNote(k), true);
            add(m.Items, cfg.SlotFavs[k] ? "Unstar" : "Star (pin to the top of the list)", () => { cfg.SlotFavs[k] = !cfg.SlotFavs[k]; cfg.Save(); UpdateSlotBar(); }, true);
            add(m.Items, cfg.SlotKeys[k] != 0 ? "Hotkey: " + Settings.KeyName(cfg.SlotKeys[k]) + " (change)" : "Give it a hotkey...", () => CaptureSlotKey(k), true);
            var copy = new ToolStripMenuItem("Copy steps to") { Enabled = cfg.Steps.Count > 0, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            ((ToolStripDropDownMenu)copy.DropDown).ShowImageMargin = false;
            copy.DropDown.Renderer = new Tray.DarkRenderer();
            for (int j = 0; j < Settings.SlotCount; j++)
            {
                if (j == k) continue;
                int jj = j;
                add(copy.DropDownItems, cfg.SlotNames[j] + (cfg.Slots[j].Count > 0 ? "  (replaces " + cfg.Slots[j].Count + " steps)" : ""), () => CopySlot(k, jj), true);
            }
            m.Items.Add(copy);
            m.Items.Add(VersionMenu(k));
            m.Items.Add(new ToolStripSeparator());
            add(m.Items, "Check for problems...", ShowProblems, cfg.Steps.Count > 0);
            add(m.Items, "Find a repeat and loop it", LoopTheRepeat, cfg.Steps.Count > 3);
            add(m.Items, "Places: the map of your game...", ShowPlaces, true);
            add(m.Items, "Turn old jumps into blocks", TurnJumpsIntoBlocks, cfg.Steps.Any(x => x.Kind == StepKind.Repeat || (x.Kind == StepKind.If && x.Target > 0)));
            add(m.Items, "Variables...", ShowVars, true);
            m.Items.Add(new ToolStripSeparator());
            add(m.Items, "Clear this macro", () => ClearSteps(), cfg.Steps.Count > 0);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(btnSlotMenu, new Point(0, btnSlotMenu.Height));
        }

        void RenameSlot(int k)
        {
            string name = PromptForm.Ask(this, "Rename macro", "A short name, like Farm, Rebirth or Sell", cfg.SlotNames[k]);
            if (name == null) return;
            name = name.Trim();
            if (name.Length == 0) name = "Macro " + (k + 1);
            if (name.Length > 24) name = name.Substring(0, 24);
            cfg.SlotNames[k] = name;
            cfg.Save();
            UpdateHotkeyLabels();
            Flash("Renamed to \"" + name + "\"");
        }

        /// <summary>A macro's note (what it does, shown on hover and under its name) and tag (a word to find it by).</summary>
        void EditSlotNote(int k)
        {
            var r = PromptForm.Ask2(this, "Note and tag for \"" + cfg.SlotNames[k] + "\"", "What it does, like: Farms coins at the lake until full",
                                    cfg.SlotNotes[k], "A tag to find it by, like Farming (optional)", cfg.SlotTags[k]);
            if (r == null) return;
            string note = r[0].Replace("\r", " ").Replace("\n", " ").Trim(), tag = r[1].Trim().TrimStart('#').Trim();
            if (note.Length > Settings.SlotNoteMax) note = note.Substring(0, Settings.SlotNoteMax);
            if (tag.Length > Settings.SlotTagMax) tag = tag.Substring(0, Settings.SlotTagMax);
            cfg.SlotNotes[k] = note;
            cfg.SlotTags[k] = tag;
            cfg.Save();
            UpdateSlotBar();
            Flash(note.Length == 0 && tag.Length == 0 ? "Note and tag removed" : "Saved. Hover the macro to see its note.");
        }

        void CaptureSlotKey(int k)
        {
            SelectTab(TabSettings);
            var kc = kcSlot[k];
            if (kc == null) return;
            forceSlotRow = k;
            LayoutSlotKeyRows();
            if (capturing != null && capturing != kc) capturing.Capturing = false;
            capturing = kc;
            kc.Capturing = true;
            var sp = kc.Parent;
            while (sp != null && !(sp is ScrollPanel)) sp = sp.Parent;
            if (sp != null) ((ScrollPanel)sp).ScrollIntoView(kc);
            Flash("Press the key that plays \"" + cfg.SlotNames[k] + "\" (Esc cancels)");
        }

        void CopySlot(int from, int to)
        {
            cfg.Slots[to] = cfg.Slots[from].Select(x => x.Clone()).ToList();
            cfg.Save();
            UpdateSlotBar();
            Flash("Copied " + cfg.Slots[to].Count + " steps to " + cfg.SlotNames[to]);
        }

        // ----- stop when a picture appears

        void UpdateStopImg()
        {
            if (btnStopImg == null) return;
            btnStopImg.Text = string.IsNullOrEmpty(cfg.StopImg) ? "Pick a picture" : cfg.StopImg;
            btnStopImg.Invalidate();
            RefreshClickSummary();
        }

        void ShowStopImageMenu()
        {
            if (ClickEngine.IsRunning || recording) return;
            RefreshTargets();
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = true, Font = Theme.F(12.5f) };
            m.ImageScalingSize = new Size(Theme.S(24), Theme.S(24));
            foreach (var t in targets.Where(t => !t.IsColor).Take(40))
            {
                var tt = t;
                var it = new ToolStripMenuItem(t.Name, t.Thumb) { Padding = new Padding(Theme.S(2)) };
                if (cfg.StopImg == t.Name) it.Font = Theme.F(12.5f, true);
                it.Click += (s, e) => BeginInvoke(new Action(() => SetStopImage(tt.Name)));
                m.Items.Add(it);
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            var cap = new ToolStripMenuItem("Capture a new picture...");
            cap.Click += (s, e) => BeginInvoke(new Action(() =>
            {
                string name = CaptureTarget(true);
                if (name != null) SetStopImage(name);
            }));
            m.Items.Add(cap);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(btnStopImg, new Point(0, btnStopImg.Height));
        }

        void SetStopImage(string name)
        {
            cfg.StopImg = name;
            cfg.StopImgOn = true;
            applying = true; tglStopImg.Checked = true; applying = false;
            cfg.Save();
            UpdateStopImg();
            Flash("Runs stop when \"" + name + "\" shows up");
        }

        void ShowImageMenu(StepRow row)
        {
            if (ClickEngine.IsRunning || recording) return;
            if (row.S.Kind == StepKind.FindAny) { ShowFindAnyMenu(row); return; }
            RefreshTargets();
            int i = row.Index;
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = true, Font = Theme.F(12.5f) };
            m.ImageScalingSize = new Size(Theme.S(24), Theme.S(24));
            foreach (var t in targets.Where(t => !t.IsColor).Take(40))
            {
                var tt = t;
                var it = new ToolStripMenuItem(t.Name, t.Thumb) { Padding = new Padding(Theme.S(2)) };
                if (row.S.Text == t.Name) it.Font = Theme.F(12.5f, true);
                it.Click += (s, e) => BeginInvoke(new Action(() => SetStepImage(i, tt.Name)));
                m.Items.Add(it);
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            var cap = new ToolStripMenuItem("Capture a new picture...");
            cap.Click += (s, e) => BeginInvoke(new Action(() =>
            {
                string name = CaptureTarget(true);
                if (name != null) SetStepImage(i, name);
            }));
            m.Items.Add(cap);
            var folder = new ToolStripMenuItem("Open the Images folder");
            folder.Click += (s, e) => { try { Directory.CreateDirectory(Template.Folder); System.Diagnostics.Process.Start("explorer.exe", "\"" + Template.Folder + "\""); } catch { } };
            m.Items.Add(folder);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(row, new Point(Theme.S(116), row.Height - Theme.S(4)));
        }

        /// <summary>Find any: add or remove pictures, and pick the step each picture goes to.</summary>
        void ShowFindAnyMenu(StepRow row)
        {
            RefreshTargets();
            int i = row.Index;
            var st = row.S;
            var branches = st.Branches();
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = true, Font = Theme.F(12.5f) };
            m.ImageScalingSize = new Size(Theme.S(24), Theme.S(24));
            Func<string, Image> thumb = n => { var t = targets.FirstOrDefault(x => x.Name == n); return t != null ? t.Thumb : null; };
            for (int b = 0; b < branches.Count; b++)
            {
                int bb = b;
                var br = branches[b];
                string where = br.Target <= 0 ? "next step" : "step " + br.Target + (string.IsNullOrEmpty(br.Goto) ? "" : " (" + br.Goto + ")");
                var it = new ToolStripMenuItem(br.Name + "  \u2192  " + where, thumb(br.Name)) { Padding = new Padding(Theme.S(2)) };
                var nx = new ToolStripMenuItem("Go on with the next step") { Font = br.Target <= 0 ? Theme.F(12.5f, true) : m.Font };
                nx.Click += (s, e) => BeginInvoke(new Action(() => SetBranchTarget(i, bb, 0)));
                it.DropDownItems.Add(nx);
                for (int k = 0; k < cfg.Steps.Count; k++)
                {
                    var note = cfg.Steps[k].Note;
                    if (string.IsNullOrEmpty(note) || MacroStep.FindNote(cfg.Steps, note) != k) continue;
                    int kk = k;
                    var g = new ToolStripMenuItem("Go to step " + (k + 1) + ":  " + note) { Font = br.Target == k + 1 ? Theme.F(12.5f, true) : m.Font };
                    g.Click += (s, e) => BeginInvoke(new Action(() => SetBranchTarget(i, bb, kk + 1)));
                    it.DropDownItems.Add(g);
                }
                var num = new ToolStripMenuItem("Go to step number...");
                num.Click += (s, e) => BeginInvoke(new Action(() =>
                {
                    string t = PromptForm.Ask(this, "Where \"" + br.Name + "\" goes", "Step number, 1 to " + cfg.Steps.Count, br.Target > 0 ? br.Target.ToString() : "");
                    int n;
                    if (t != null && int.TryParse(t.Trim(), out n) && n >= 1 && n <= cfg.Steps.Count) SetBranchTarget(i, bb, n);
                    else if (t != null) Flash("Type a step number from 1 to " + cfg.Steps.Count);
                }));
                it.DropDownItems.Add(num);
                it.DropDownItems.Add(new ToolStripSeparator());
                var rm = new ToolStripMenuItem("Remove this picture");
                rm.Click += (s, e) => BeginInvoke(new Action(() => { var l = cfg.Steps[i].Branches(); if (bb < l.Count) { l.RemoveAt(bb); SetBranches(i, l, "Picture removed"); } }));
                it.DropDownItems.Add(rm);
                m.Items.Add(it);
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            var add = new ToolStripMenuItem(branches.Count == 0 ? "Add a picture" : "Add another picture");
            foreach (var t in targets.Where(t => !t.IsColor && !branches.Any(b => b.Name == t.Name)).Take(40))
            {
                var tt = t;
                var it = new ToolStripMenuItem(t.Name, t.Thumb) { Padding = new Padding(Theme.S(2)) };
                it.Click += (s, e) => BeginInvoke(new Action(() => AddBranch(i, tt.Name)));
                add.DropDownItems.Add(it);
            }
            if (add.DropDownItems.Count > 0) add.DropDownItems.Add(new ToolStripSeparator());
            var cap = new ToolStripMenuItem("Capture a new picture...");
            cap.Click += (s, e) => BeginInvoke(new Action(() => { string name = CaptureTarget(true); if (name != null) AddBranch(i, name); }));
            add.DropDownItems.Add(cap);
            m.Items.Add(add);
            var lim = new ToolStripMenuItem(st.Ms > 0 ? "Give up after " + (st.Ms / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) + " s (change)..." : "Give up after some time...");
            lim.Click += (s, e) => BeginInvoke(new Action(() =>
            {
                string t = PromptForm.Ask(this, "Give up after", "Seconds to wait for any of the pictures, then go on with the next step. Empty = wait forever.",
                    st.Ms > 0 ? (st.Ms / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) : "", true);
                if (t == null) return;
                double sec = 0;
                if (t.Trim().Length > 0 && !double.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out sec) && !double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) { Flash("Type a number of seconds"); return; }
                if (i >= cfg.Steps.Count) return;
                cfg.Steps[i].Ms = (int)Math.Round(Math.Max(0, Math.Min(86400, sec)) * 1000);
                cfg.Save(); StepsCommitted();
                Flash(cfg.Steps[i].Ms > 0 ? "Step " + (i + 1) + " gives up after " + sec.ToString("0.#", CultureInfo.CurrentCulture) + " s" : "Step " + (i + 1) + " waits until a picture shows up");
            }));
            m.Items.Add(lim);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(row, new Point(Theme.S(116), row.Height - Theme.S(4)));
        }

        void AddBranch(int i, string name)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            var l = cfg.Steps[i].Branches();
            if (l.Any(b => b.Name == name)) return;
            if (l.Count >= 12) { Flash("Up to 12 pictures per step"); return; }
            l.Add(new Branch { Name = name });
            SetBranches(i, l, "\"" + name + "\" added. Click the pictures to pick where it goes.");
        }

        void SetBranchTarget(int i, int b, int target)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            var l = cfg.Steps[i].Branches();
            if (b < 0 || b >= l.Count) return;
            l[b].Target = Math.Max(0, Math.Min(cfg.Steps.Count, target));
            SetBranches(i, l, l[b].Name + " \u2192 " + (target <= 0 ? "next step" : "step " + target));
        }

        void SetBranches(int i, List<Branch> list, string msg)
        {
            if (ClickEngine.IsRunning || recording) return;
            cfg.Steps[i].SetBranches(list);
            MacroStep.BindJumps(cfg.Steps);
            RebuildSteps();
            stepList.ScrollTo(i);
            cfg.Save();
            StepsCommitted();
            Flash(msg);
        }

        /// <summary>Run macro: pick which macro the step plays.</summary>
        void ShowRunMacroMenu(StepRow row)
        {
            if (ClickEngine.IsRunning || recording) return;
            int i = row.Index;
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                int kk = k, n = cfg.Slots[k].Count;
                string t = cfg.SlotNames[k] + "  (" + (n == 0 ? "empty" : n + (n == 1 ? " step" : " steps")) + ")" + (k == cfg.CurSlot ? "  this one" : "");
                var it = new ToolStripMenuItem(t) { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)), Enabled = k != cfg.CurSlot };
                if (k == row.S.Count) it.Font = Theme.F(12.5f, true);
                it.Click += (s, e) => BeginInvoke(new Action(() =>
                {
                    if (i >= cfg.Steps.Count) return;
                    cfg.Steps[i].Count = kk;
                    RebuildSteps();
                    stepList.ScrollTo(i);
                    cfg.Save();
                    StepsCommitted();
                    Flash("Step " + (i + 1) + " plays " + cfg.SlotNames[kk] + (cfg.Slots[kk].Count == 0 ? ". It's empty for now." : ""));
                }));
                m.Items.Add(it);
            }
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(row, new Point(Theme.S(116), row.Height - Theme.S(4)));
        }

        void SetStepImage(int i, string name)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            cfg.Steps[i].Text = name;
            if (i < stepList.Rows.Count) stepList.Rows[i].Invalidate();
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + " uses \"" + name + "\"");
        }

        // ----- auto-pause, overlay, theme, what's new, bug report

        void SetPauseAway(bool on)
        {
            if (cfg.PauseAway == on && tglAway.Checked == on && tglAwayK.Checked == on) return;
            cfg.PauseAway = on;
            if (tglAway.Checked != on) tglAway.Checked = on;
            if (tglAwayK.Checked != on) tglAwayK.Checked = on;
            cfg.Save();
        }

        /// <summary>" · 12m 30s left", " · 37 clicks left" or " · counter 12/50" for the badge.</summary>
        string LeftText()
        {
            int ms = ClickEngine.MsLeft;
            if (ms >= 0) return " \u00b7 " + Dur(ms + 999) + " left";
            int cn, cg;
            ClickEngine.CounterProgress(out cn, out cg);
            if (runMacro && cg > 0) return " \u00b7 " + cn + "/" + cg;
            if (cfg.LimitOn && cfg.Limit > 0)
            {
                long done = runMacro || cfg.Mode == 2 ? ClickEngine.Rounds : ClickEngine.Clicks;
                long left = Math.Max(0, (long)cfg.Limit - done);
                return " \u00b7 " + left.ToString("N0", CultureInfo.CurrentCulture) + (runMacro || cfg.Mode == 2 ? " rounds" : " clicks") + " left";
            }
            return "";
        }

        void UpdateOverlay(bool running, int wait, string count, string cap, bool seq)
        {
            bool note = !running && badgeText != null && Environment.TickCount - badgeUntil < 0;
            bool show = (running || note) && cfg.Overlay && !(Visible && Form.ActiveForm == this);
            if (!show) { if (overlay != null) overlay.HideBadge(); return; }
            if (overlay == null) overlay = new OverlayForm();
            string text;
            Color dot = Theme.Good;
            if (note) { text = badgeText; dot = Theme.Accent2; }
            else if (wait > 0) { text = "Starting in " + Dur(wait + 999); dot = Theme.Accent2; }
            else if (ClickEngine.AwayPaused) { text = "Paused \u00b7 your game isn't in front"; dot = Color.FromArgb(255, 196, 77); }
            else if (ClickEngine.Paused) { text = "Paused \u00b7 " + Settings.KeyName(cfg.HkPause) + " resumes"; dot = Color.FromArgb(255, 196, 77); }
            else if (ClickEngine.BreakMsLeft >= 0) { text = "Short break \u00b7 back in " + Dur(ClickEngine.BreakMsLeft + 999); dot = Theme.Accent2; }
            else if (ClickEngine.TouchPaused) { text = "Paused \u00b7 you're using the mouse"; dot = Color.FromArgb(255, 196, 77); }
            else if (ClickEngine.DebugWaiting) { text = "Step by step \u00b7 " + Settings.KeyName(cfg.HkPause) + " runs step " + (ClickEngine.DebugIndex + 1); dot = Theme.Accent2; }
            else if (MacroUi) text = RunLabel() + "Step " + (Math.Max(0, ClickEngine.CurrentPoint) + 1) + "/" + runStepCount + RunNote(ClickEngine.CurrentPoint) + " \u00b7 round " + (ClickEngine.Rounds + 1);
            else if (seq) text = "Point " + SeqPointNo(ClickEngine.CurrentPoint) + "/" + SeqModel.PointCount(cfg.Points) + " \u00b7 " + count + " " + cap;
            else if (segMode.SelectedIndex == 3) text = "Finding images \u00b7 " + ClickEngine.Finds + " found";
            else text = "Clicking \u00b7 " + count + " " + cap;
            if (!note && wait <= 0 && !ClickEngine.Paused && !ClickEngine.AwayPaused && ClickEngine.BreakMsLeft < 0 && !ClickEngine.TouchPaused) text += LeftText();
            Rectangle screen;
            try
            {
                IntPtr fg = GetForegroundWindow();
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                screen = fg != IntPtr.Zero && pid != ownPid ? Screen.FromHandle(fg).Bounds : Screen.FromPoint(Cursor.Position).Bounds;
            }
            catch { screen = Screen.PrimaryScreen.Bounds; }
            overlay.Set(text, dot, screen, cfg.OverlayPos);
        }

        void ApplyAccent(int i)
        {
            var before = new[] { Theme.Accent1, Theme.Accent2 };
            cfg.Accent = i;
            Theme.UseAccent(i);
            Recolor(before, new[] { Theme.Accent1, Theme.Accent2 });
            cfg.Save();
            RefreshAppIcon();
        }

        /// <summary>Switches the whole app to another theme, live.</summary>
        void ApplyTheme(int i)
        {
            cfg.ThemeIdx = i;
            int acc = Theme.Get(i).Accent;
            if (segAccent.SelectedIndex != acc) segAccent.SelectedIndex = acc;   // each theme comes with its accent (you can change it after)
            int eff = cfg.EffectiveTheme();
            if (eff != Theme.ThemeIndex) SwitchTheme(eff);
            else if (cfg.ThemeAuto != 0 && i != eff) Flash(cfg.ThemeAuto == 1 ? "Saved. It shows when Windows is in dark mode." : "Saved. It shows at night (Light by day is on).");
            cfg.Save();
            Log.Info("Theme: " + Theme.Get(i).Name);
        }

        /// <summary>Shows a theme without changing your pick (used by "Like Windows" and "Light by day").</summary>
        void SwitchTheme(int i)
        {
            var before = Theme.Palette();
            Theme.UseTheme(i);
            Theme.UseAccent(cfg.Accent);
            BackColor = Theme.Bg;
            Recolor(before, Theme.Palette());
            RefreshAppIcon();
        }

        int themeCheckTick;

        /// <summary>Light mode follows Windows or the time of day: checked every few seconds.</summary>
        void RefreshTheme()
        {
            themeCheckTick = Environment.TickCount;
            int eff = cfg.EffectiveTheme();
            if (eff != Theme.ThemeIndex) SwitchTheme(eff);
        }

        /// <summary>Replaces old theme colors with new ones on every control (back/fore colors and color settings), then repaints.</summary>
        void Recolor(Color[] from, Color[] to)
        {
            var map = new Dictionary<int, Color>();
            for (int k = 0; k < from.Length && k < to.Length; k++)
                if (!map.ContainsKey(from[k].ToArgb())) map[from[k].ToArgb()] = to[k];
            Func<Color, Color> m = c => { Color n; return c.A == 255 && map.TryGetValue(c.ToArgb(), out n) ? n : c; };
            Action<Control> walk = null;
            walk = c =>
            {
                c.BackColor = m(c.BackColor);
                c.ForeColor = m(c.ForeColor);
                foreach (var f in c.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                    if (f.FieldType == typeof(Color)) f.SetValue(c, m((Color)f.GetValue(c)));
                foreach (Control ch in c.Controls) walk(ch);
            };
            walk(this);
            if (mini != null) { walk(mini); mini.Invalidate(true); }
            Invalidate(true);
        }

        struct SpeedPreset { public string Label; public double Cps; }
        static readonly SpeedPreset[] SpeedPresets =
        {
            new SpeedPreset { Label = "Roblox: clicker simulators", Cps = 10 },
            new SpeedPreset { Label = "Roblox: hatching and collecting", Cps = 3 },
            new SpeedPreset { Label = "Roblox: fastest that's still safe online", Cps = 20 },
            new SpeedPreset { Label = "Idle games, single-player", Cps = 50 },
            new SpeedPreset { Label = "Menus and everyday tasks", Cps = 2 },
        };

        void ShowSpeedPresets()
        {
            if (ClickEngine.IsRunning) return;
            var m = DarkMenu();
            foreach (var p in SpeedPresets)
            {
                var pp = p;
                AddItem(m, p.Label + "   \u00b7   " + Num(p.Cps, "0") + " per second", () =>
                {
                    if (segUnit.SelectedIndex != 0) segUnit.SelectedIndex = 0;
                    stepSpeed.Value = pp.Cps;
                    UpdateSpeedHint();
                    CollectSettings();
                    cfg.Save();
                    Flash("Speed set to " + Num(pp.Cps, "0") + " per second (" + pp.Label + ")");
                });
            }
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Online games can ban autoclickers. Check each game's rules.", null, false);
            m.Closed += (s, e) => DropGuard.Later(this, m.Dispose);
            m.Show(btnPresets, new Point(0, btnPresets.Height));
        }

        /// <summary>Top-left of the main screen if it's a real corner (no screen beyond it), else the desktop's top-left.</summary>
        static Point FailsafeCornerPoint()
        {
            try
            {
                var c = Screen.PrimaryScreen.Bounds.Location;
                bool blocked = Screen.AllScreens.Any(sc => sc.Bounds.Contains(c.X - 1, c.Y) || sc.Bounds.Contains(c.X, c.Y - 1) || sc.Bounds.Contains(c.X - 1, c.Y - 1));
                return blocked ? SystemInformation.VirtualScreen.Location : c;
            }
            catch { return Point.Empty; }
        }

        void ShowTutorial()
        {
            tutorialPending = false;
            if (updateOpen || Tour.Current != null) return;
            cfg.Save();
            updateOpen = true;
            int pick = -1;
            try
            {
                using (var f = new HelpForm(cfg.Tours, pages[TabImage].Visible ? TourImage : TourMacro))
                {
                    f.ShowDialog(this);
                    pick = f.Picked;
                }
            }
            finally { updateOpen = false; }
            if (pick >= 0) BeginInvoke(new Action(() => StartTour(pick)));
        }

        void ShowWhatsNew()
        {
            whatsNewPending = false;
            cfg.Save();
            string notes = null;
            try
            {
                using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("notes.md"))
                    if (st != null) using (var sr = new StreamReader(st)) notes = sr.ReadToEnd();
            }
            catch { }
            if (string.IsNullOrWhiteSpace(notes)) return;
            int cut = notes.IndexOf("### ", StringComparison.Ordinal);   // skip the download line at the top
            if (cut > 0) notes = notes.Substring(cut);
            updateOpen = true;
            try { using (var f = new UpdateForm(AppInfo.Version, notes)) f.ShowDialog(this); }
            finally { updateOpen = false; }
        }

        /// <summary>All release notes built into the app, newest first.</summary>
        void ShowChangelog()
        {
            var asm = typeof(MainForm).Assembly;
            var list = new List<KeyValuePair<Version, string>>();
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.StartsWith("changelog-v", StringComparison.Ordinal) || !name.EndsWith(".md", StringComparison.Ordinal)) continue;
                var ver = Updater.Parse(name.Substring(10, name.Length - 13));
                if (ver == null) continue;
                try
                {
                    using (var st = asm.GetManifestResourceStream(name))
                    using (var sr = new StreamReader(st))
                    {
                        string t = sr.ReadToEnd();
                        int cut = t.IndexOf("### ", StringComparison.Ordinal);   // skip the download line at the top
                        if (cut > 0) t = t.Substring(cut);
                        list.Add(new KeyValuePair<Version, string>(ver, t.Trim()));
                    }
                }
                catch { }
            }
            if (list.Count == 0) { try { System.Diagnostics.Process.Start(AppInfo.RepoUrl + "/releases"); } catch { } return; }
            var sb = new System.Text.StringBuilder();
            foreach (var kv in list.OrderByDescending(x => x.Key))
                sb.Append("VERSION ").Append(kv.Key).Append("\n").Append(kv.Value).Append("\n\n");
            updateOpen = true;
            try
            {
                using (var f = new UpdateForm(AppInfo.Version, sb.ToString()))
                {
                    f.AsChangelog();
                    f.ShowDialog(this);
                }
            }
            finally { updateOpen = false; }
        }

        // ---------------- restart, backup ----------------

        bool restartingApp, restoring;

        /// <summary>Opens a fresh copy of the app (it waits for this one to close), then closes this one.</summary>
        void RestartApp()
        {
            if (ClickEngine.IsRunning) ClickEngine.Stop();
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "--restart") { UseShellExecute = false });
            }
            catch (Exception ex) { Log.Error(ex, "restart"); Flash("Couldn't restart. Close and open " + AppInfo.Name + " yourself."); return; }
            restartingApp = true;
            ExitApp();
        }

        static readonly string BackupStamp = "yyyy-MM-dd HH-mm";

        /// <summary>Writes settings, sessions, pictures and blueprints into one zip.</summary>
        static void WriteBackup(string zipPath)
        {
            string tmp = zipPath + ".part";
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var zip = System.IO.Compression.ZipFile.Open(tmp, System.IO.Compression.ZipArchiveMode.Create))
            {
                Action<string, string> addDir = null;
                addDir = (dir, prefix) =>
                {
                    if (!Directory.Exists(dir)) return;
                    foreach (var f in Directory.GetFiles(dir))
                        System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, f, prefix + Path.GetFileName(f));
                    foreach (var d in Directory.GetDirectories(dir)) addDir(d, prefix + Path.GetFileName(d) + "/");
                };
                string ini = Path.Combine(Settings.Folder, "settings.ini");
                if (File.Exists(ini)) System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, ini, "settings.ini");
                addDir(Settings.SessionsDir, "Sessions/");
                addDir(AppInfo.ImagesDir, "Images/");
                addDir(FlowBlueprints.Folder, "Blueprints/");
                var info = zip.CreateEntry("backup.txt");
                using (var w = new StreamWriter(info.Open()))
                    w.Write(AppInfo.Name + " backup\r\nVersion " + AppInfo.Version + "\r\nMade " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\r\n");
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
        }

        /// <summary>Unpacks a backup into the data, Sessions and Images folders. Never writes outside them.</summary>
        static int ExtractBackup(string zipPath)
        {
            int files = 0;
            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
            {
                string dataDir = Path.GetFullPath(Settings.Folder), sesDir = Path.GetFullPath(Settings.SessionsDir), imgDir = Path.GetFullPath(AppInfo.ImagesDir);
                foreach (var e in zip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue;           // folder entry
                    string name = e.FullName.Replace('\\', '/');
                    string baseDir, rel;
                    if (name == "settings.ini") { baseDir = dataDir; rel = "settings.ini"; }
                    else if (name.StartsWith("Sessions/", StringComparison.Ordinal)) { baseDir = sesDir; rel = name.Substring(9); }
                    else if (name.StartsWith("Images/", StringComparison.Ordinal)) { baseDir = imgDir; rel = name.Substring(7); }
                    else if (name.StartsWith("Blueprints/", StringComparison.Ordinal)) { baseDir = Path.GetFullPath(FlowBlueprints.Folder); rel = name.Substring(11); }
                    else continue;
                    string target = Path.GetFullPath(Path.Combine(baseDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    // never write outside our folders (a bad zip could try "../")
                    if (!target.StartsWith(baseDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    if (e.Length > 100L * 1024 * 1024) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    System.IO.Compression.ZipFileExtensions.ExtractToFile(e, target, true);
                    files++;
                }
            }
            return files;
        }

        void BackupAll()
        {
            CollectSettings();
            cfg.Save();
            string path;
            using (var d = new SaveFileDialog
            {
                Title = "Save a backup",
                Filter = AppInfo.Name + " backup (*.zip)|*.zip",
                FileName = AppInfo.Name + " backup " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".zip",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                path = d.FileName;
            }
            try
            {
                WriteBackup(path);
                Log.Info("Backup saved");
                Flash("Backup saved: " + Path.GetFileName(path));
            }
            catch (Exception ex) { Log.Error(ex, "backup"); Flash("Couldn't save the backup: " + ex.Message); }
        }

        void RestoreAll(string path = null)
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then restore"); return; }
            if (path == null)
            using (var d = new OpenFileDialog
            {
                Title = "Restore a backup",
                Filter = AppInfo.Name + " backup (*.zip)|*.zip",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                path = d.FileName;
            }
            try
            {
                int files = 0;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
                {
                    if (!zip.Entries.Any(e => e.FullName == "settings.ini" || e.FullName.StartsWith("Sessions/", StringComparison.Ordinal)))
                    {
                        Flash("That file isn't an " + AppInfo.Name + " backup");
                        return;
                    }
                    var ok = MessageBox.Show(this, "Restore this backup?\n\nSessions and pictures with the same name are replaced, and your settings are restored. "
                        + "Your current data is saved first (Backups folder), so you can undo it.\n\n" + AppInfo.Name + " restarts afterwards.",
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (ok != DialogResult.Yes) return;

                    CollectSettings();
                    cfg.Save();
                    string safety = Path.Combine(Settings.Folder, "Backups");
                    Directory.CreateDirectory(safety);
                    WriteBackup(Path.Combine(safety, "Before restore " + DateTime.Now.ToString(BackupStamp, CultureInfo.InvariantCulture) + ".zip"));

                }
                files = ExtractBackup(path);
                Log.Info("Backup restored (" + files + " files)");
                restoring = true;            // don't save the old settings over the restored ones on the way out
                Settings.Frozen = true;
                RestartApp();
            }
            catch (Exception ex) { Log.Error(ex, "restore"); Flash("Couldn't restore: " + ex.Message); }
        }

        void ReportBug()
        {
            var r = MessageBox.Show(this,
                "This opens a new bug report on GitHub in your browser.\n\n"
                + "It's filled in with your " + AppInfo.Name + " and Windows version, and the last lines of today's log "
                + "(errors and what " + AppInfo.Name + " was doing, not what you typed).\n\n"
                + "You can read and change everything before you post it. You need to be signed in to GitHub.\n\nContinue?",
                "Report a bug", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            string log = "";
            try
            {
                var file = Directory.Exists(Log.Dir) ? new DirectoryInfo(Log.Dir).GetFiles("autoclicker-*.log").OrderByDescending(x => x.Name).FirstOrDefault() : null;
                if (file != null)
                    using (var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) log = sr.ReadToEnd();
            }
            catch { }
            var lines = log.Replace("\r", "").Split('\n').Where(l => l.Length > 0).ToList();
            string head = "**What happened?**\n\n\n**What were you doing when it happened?**\n\n\n---\n"
                + AppInfo.Name + " " + AppInfo.Version + "  \u00b7  " + Environment.OSVersion + "  \u00b7  mode " + cfg.Mode + "\n\n";
            string url = null;
            for (int take = Math.Min(60, lines.Count); take >= 0; take -= 5)
            {
                string body = head + (take > 0 ? "<details><summary>Log (last " + take + " lines)</summary>\n\n```\n" + string.Join("\n", lines.Skip(lines.Count - take)) + "\n```\n</details>\n" : "");
                url = AppInfo.RepoUrl + "/issues/new?title=" + Uri.EscapeDataString("Bug: ") + "&body=" + Uri.EscapeDataString(body);
                if (url.Length < 7000) break;
            }
            try { System.Diagnostics.Process.Start(url); Log.Info("Opened a bug report"); }
            catch (Exception ex) { Flash("Couldn't open the browser: " + ex.Message); }
        }

        // ----- picking spots for mouse steps

        void PickStepSpot(int i)
        {
            if (ClickEngine.IsRunning || recording || i < 0 || i >= cfg.Steps.Count) return;
            var st = cfg.Steps[i];
            string n = (i + 1).ToString();
            if (st.Kind == StepKind.ReadNumber)
            {
                Bitmap crop = null;
                Rectangle? r = WithWindowHidden(() => PickOverlay.PickRegion("Step " + n + ": drag a box around the number (a little room around it helps).     Esc to cancel", false, out crop));
                if (!r.HasValue) { if (crop != null) crop.Dispose(); return; }
                st.X = r.Value.Left; st.Y = r.Value.Top; st.X2 = r.Value.Right; st.Y2 = r.Value.Bottom;
                st.At = true;
                string seen = null;
                if (crop != null) using (crop) seen = Ocr.ReadImage(crop);
                double v;
                if (i < stepList.Rows.Count) stepList.Rows[i].Invalidate();
                cfg.Save();
                StepsCommitted();
                if (seen == null) Flash("Area set. " + (Ocr.Problem.Length > 0 ? Ocr.Problem : "Windows couldn't read it"));
                else if (Ocr.ParseNumber(seen, st.Button == 1, out v)) Flash("Area set. It reads " + Vars.Show(v) + (seen.Trim().Length < 30 ? " (\"" + seen.Trim() + "\")" : ""));
                else Flash("Area set, but no number in it right now" + (seen.Trim().Length > 0 ? " (reads \"" + (seen.Trim().Length > 30 ? seen.Trim().Substring(0, 30) : seen.Trim()) + "\")" : ""));
                return;
            }
            if (st.Kind == StepKind.Drag)
            {
                Point? a = WithWindowHidden(() => PickOverlay.Pick("Step " + n + ": click where the drag STARTS.     Esc to cancel"));
                if (!a.HasValue) return;
                Point? b = WithWindowHidden(() => PickOverlay.Pick("Step " + n + ": now click where the drag ENDS.     Esc to cancel", new[] { a.Value }));
                if (!b.HasValue) return;
                st.X = a.Value.X; st.Y = a.Value.Y; st.X2 = b.Value.X; st.Y2 = b.Value.Y;
                st.At = true;
                Marker.Ping(b.Value, n);
            }
            else
            {
                bool color = st.Kind == StepKind.WaitColor || st.Kind == StepKind.If;
                int col = -1;
                Point? p = WithWindowHidden(() =>
                {
                    var r = PickOverlay.Pick(color ? "Step " + n + ": click the pixel to watch. Its color right now is the one it compares with.     Esc to cancel"
                                                   : "Step " + n + ": click the spot.     Esc to cancel");
                    if (r.HasValue && color) { Thread.Sleep(80); col = ScreenColor(r.Value); }
                    return r;
                });
                if (!p.HasValue) return;
                st.X = p.Value.X; st.Y = p.Value.Y;
                st.At = true;
                if (st.Kind == StepKind.Click) st.Text = "";   // a new spot: it no longer looks for the button it was recorded on
                if (color) st.Color = Math.Max(0, col);
                Marker.Ping(p.Value, n);
            }
            if (i < stepList.Rows.Count) stepList.Rows[i].Invalidate();
            cfg.Save();
            Flash("Step " + n + " updated");
            StepsCommitted();
        }

        static int ScreenColor(Point p)
        {
            try { int c = ClickEngine.ReadPixel(p.X, p.Y); if (c >= 0) return c; } catch { }
            try
            {
                using (var bmp = new Bitmap(1, 1))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(p, Point.Empty, new Size(1, 1));
                    return bmp.GetPixel(0, 0).ToArgb() & 0xFFFFFF;
                }
            }
            catch { return 0; }
        }

        // ----- pause

        void TogglePause()
        {
            if (!ClickEngine.IsRunning) return;
            ClickEngine.Paused = !ClickEngine.Paused;
            Log.Info(ClickEngine.Paused ? "Paused" : "Resumed");
            Tick();
        }

        // ----- mini mode

        void EnsureMini()
        {
            if (mini != null) return;
            mini = new MiniForm();
            mini.ToggleRequested += () =>
            {
                if (ClickEngine.IsRunning && ClickEngine.Paused) TogglePause();
                else ToggleFromButton();
            };
            mini.ExpandRequested += ExitMini;
            mini.Moved += () => { cfg.MiniX = mini.Left; cfg.MiniY = mini.Top; cfg.Save(); };
            var r = new Rectangle(cfg.MiniX, cfg.MiniY, mini.Width, mini.Height);
            bool ok = cfg.MiniX != int.MinValue && Screen.AllScreens.Any(sc => Rectangle.Intersect(sc.WorkingArea, r).Width > Theme.S(80));
            var wa = Screen.PrimaryScreen.WorkingArea;
            mini.Location = ok ? r.Location : new Point(wa.Right - mini.Width - Theme.S(24), wa.Bottom - mini.Height - Theme.S(24));
        }

        void EnterMini()
        {
            EnsureMini();
            CancelStepCapture();
            if (capturing != null) { capturing.Capturing = false; capturing = null; }
            CollectSettings();
            cfg.Mini = true;
            cfg.Save();
            Hide();
            mini.Show();
            Tick();
        }

        void ExitMini()
        {
            cfg.Mini = false;
            cfg.Save();
            if (mini != null) mini.Hide();
            ShowFromTray();
        }

        bool InMini { get { return mini != null && mini.Visible; } }

        // ----- recording

        /// <summary>The record hotkey: records into this macro if it's empty, else into the first empty one.</summary>
        void QuickRecord()
        {
            if (recording) { StopRecording(); return; }
            if (ClickEngine.IsRunning) { Flash("Stop the run first, then record"); return; }
            int k = cfg.Steps.Count == 0 ? cfg.CurSlot : Array.FindIndex(cfg.Slots, x => x.Count == 0);
            if (k < 0) k = cfg.CurSlot;   // all 4 have steps: add to this one (Ctrl+Z undoes it)
            if (k != cfg.CurSlot) SelectSlot(k);
            ToggleRecord();
            if (!recording) return;
            string key = Settings.KeyName(cfg.HkRecord);
            if (!Visible || Form.ActiveForm != this) TrayNote("Recording " + cfg.SlotNames[k], "Play in your game. Press " + key + " or Esc to stop.");
            else Flash("Recording into " + cfg.SlotNames[k] + ". " + key + " or Esc stops.");
        }

        void ToggleRecord() { ToggleRecord(false); }

        /// <summary>Records a macro, or (points) your clicks for the sequence.</summary>
        void ToggleRecord(bool points)
        {
            if (stage != null) stage.Close();
            if (recording) { StopRecording(); return; }
            if (ClickEngine.IsRunning) return;
            CancelStepCapture();
            if (capturing != null) { capturing.Capturing = false; capturing = null; }
            RebaseSpots(false);
            recording = true;
            recPoints = points;
            rec = new List<MacroRecorder.Ev>();
            ClearRecLooks();
            if (cfg.RecordMouse || points || teach != null)
            {
                mhook = new MouseHook();
                mhook.Button += (b, down, x, y) =>
                {
                    int t = Environment.TickCount;
                    bool ours = OwnWindowAt(new Point(x, y));
                    // record by meaning: what's under the mouse, taken before the press shows on screen
                    Bitmap look = down && b <= 1 && !ours && !recPoints ? GrabLook(x, y) : null;
                    BeginInvoke(new Action(() => RecMouse(b, down, 0, x, y, t, ours, look)));
                };
                mhook.Wheel += (d, x, y) =>
                {
                    int t = Environment.TickCount;
                    bool ours = OwnWindowAt(new Point(x, y));
                    BeginInvoke(new Action(() => RecMouse(0, false, d, x, y, t, ours)));
                };
            }
            var rb = points ? btnRecPts : btnRecord;
            rb.Text = "Stop";
            rb.Icon = "stop";
            rb.Danger = true;
            rb.Invalidate();
            UpdateLocks();
            foreach (var r in stepList.Rows) ((SkControl)r).Locked = true;
            if (points) foreach (var r in pointList.Rows) ((SkControl)r).Locked = true;
            if (!points) RecordingStarted();
            Tick();
        }

        void RecKey(int vk, bool down, int t, bool ours)
        {
            if (!recording) return;
            if (TeachKeyDown(vk, down, t)) return;
            if ((vk == 0x1B && teach == null) || vk == cfg.HkStart || (vk == cfg.HkRecord && cfg.HkRecord != 0))
            {
                if (down) StopRecording();
                return;
            }
            if (ours) return;   // keys typed into Autoclicker itself aren't part of the macro
            if ((vk == 0x05 || vk == 0x06) && !cfg.RecordMouse && teach == null) return;   // mouse side buttons count as mouse
            if (rec.Count >= 4000) { StopRecording(); return; }
            rec.Add(new MacroRecorder.Ev { Vk = vk, Down = down, T = t });
        }

        void RecMouse(int b, bool down, int wheel, int x, int y, int t, bool ours, Bitmap look = null)
        {
            if (!recording || ours || rec == null) { if (look != null) look.Dispose(); return; }   // clicks on Autoclicker itself (like its Stop button) aren't recorded
            if (rec.Count >= 4000) { if (look != null) look.Dispose(); StopRecording(); return; }
            int li = 0;
            if (look != null) { recLooks.Add(look); li = recLooks.Count; }
            rec.Add(new MacroRecorder.Ev { Mouse = true, Vk = b, Down = down, Wheel = wheel, X = x, Y = y, T = t, Look = li });
        }

        static bool OwnWindowAt(Point p)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(WindowFromPoint(p), out pid);
                return pid == ownPid;
            }
            catch { return false; }
        }

        void StopRecording()
        {
            if (!recording) return;
            recording = false;
            if (mhook != null) { mhook.Dispose(); mhook = null; }
            if (recPoints) { recPoints = false; FinishPointRecording(); return; }
            if (teach != null) { FinishTeach(); return; }
            btnRecord.Text = "Record";
            btnRecord.Icon = "record";
            btnRecord.Danger = false;
            btnRecord.Invalidate();
            var steps = MacroRecorder.Compile(rec);
            rec = null;
            int room = 500 - cfg.Steps.Count;
            if (steps.Count > room) steps = steps.Take(Math.Max(0, room)).ToList();
            int buttons = SaveRecordedButtons(steps);
            int recFrom = cfg.Steps.Count;
            if (steps.Count > 0 && cfg.Steps.Count > 0)
            {
                // keep a short pause between what was there and the new recording
                var last = cfg.Steps[cfg.Steps.Count - 1];
                if (last.Kind != StepKind.Wait && steps[0].Kind != StepKind.Wait && steps.Count < room)
                    steps.Insert(0, new MacroStep { Kind = StepKind.Wait, Ms = 200 });
            }
            cfg.Steps.AddRange(steps);
            if (steps.Count > 0) StepsCommitted();
            RebuildSteps();
            if (steps.Count > 0) stepList.ScrollToEnd();
            cfg.Save();
            Flash(steps.Count == 0 ? "Nothing recorded. Switch to your game window, then play."
                                   : "Recorded " + steps.Count + (steps.Count == 1 ? " step" : " steps")
                                     + (buttons > 0 ? ". " + buttons + (buttons == 1 ? " click finds its button" : " clicks find their button") + ", so they still work if it moves" : ""));
            Log.Info("Recorded " + steps.Count + " macro steps");
            AfterRecording(recFrom, cfg.Steps.Count - recFrom);
            if (!Visible) { ShowFromTray(); UpdateMacroOverlays(); }
        }

        // ----- which window is in front

        static readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        static bool OursInFront()
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                return pid == ownPid;
            }
            catch { return false; }
        }

        int lastFgTrack;
        void TrackOtherWindow()
        {
            if (Environment.TickCount - lastFgTrack < 250) return;
            lastFgTrack = Environment.TickCount;
            try
            {
                IntPtr w = GetForegroundWindow();
                if (w == IntPtr.Zero || w == lastOtherFg) return;
                uint pid;
                GetWindowThreadProcessId(w, out pid);
                if (pid == ownPid || !IsWindowVisible(w)) return;
                var sb = new System.Text.StringBuilder(64);
                GetClassName(w, sb, 64);
                string cls = sb.ToString();
                if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW"
                    || cls == "NotifyIconOverflowWindow" || cls == "TopLevelWindowForOverflowXamlIsland" || cls == "MultitaskingViewFrame"
                    || cls == "XamlExplorerHostIslandWindow" || cls == "Windows.UI.Core.CoreWindow") return;
                lastOtherFg = w;
            }
            catch { }
        }

        // ---------------- Updates ----------------

        void TrayNote(string title, string text)
        {
            balloonIsUpdate = balloonIsWhatsNew = false;
            tray.Balloon(title, text);
        }

        void UpdateVersionLabel()
        {
            if (lblVersion == null) return;
            string t = "Version " + AppInfo.Version;
            if (checkingUpdate) t += "  \u00b7  checking...";
            else if (pendingUpdate != null) t += "  \u00b7  " + pendingUpdate.Ver + " is out";
            lblVersion.Text = t;
            lblVersion.Color = pendingUpdate != null ? Theme.Accent2 : Theme.Muted;
            lblVersion.Invalidate();
            btnCheckNow.Text = pendingUpdate != null ? "Update" : StoreApp.IsStore ? "Store updates" : "Check now";
            btnCheckNow.Primary = pendingUpdate != null;
            btnCheckNow.Invalidate();
        }

        /// <summary>Time for an automatic check? (every 30 min / hour / day, or never)</summary>
        bool UpdateDue() { return BgCheck.Due(cfg.UpdateEvery, cfg.LastUpdateCheck); }

        /// <summary>Opened from the background check's notification: check now and show the update prompt.</summary>
        public bool OpenUpdateOnStart;

        /// <summary>The background check (a Windows task) runs while "Check for updates" isn't Never and its switch is on.</summary>
        void SyncBgCheck() { BgCheck.Sync(cfg.BgCheck && cfg.UpdateEvery != 3); }

        void CheckForUpdate(bool manual)
        {
            if (checkingUpdate || updateOpen) return;
            if (StoreApp.IsStore)   // the Microsoft Store updates this copy by itself
            {
                if (manual) StoreApp.OpenUpdates();
                return;
            }
            checkingUpdate = true;
            cfg.LastUpdateCheck = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            cfg.Save();
            UpdateVersionLabel();
            var t = new Thread(() =>
            {
                Updater.Release r = null;
                string problem = null;
                try { r = Updater.Latest(); }
                catch (Exception ex) { problem = ex.Message; }
                try { BeginInvoke(new Action(() => OnUpdateChecked(r, problem, manual))); } catch { }
            }) { IsBackground = true };
            t.Start();
        }

        void OnUpdateChecked(Updater.Release r, string problem, bool manual)
        {
            checkingUpdate = false;
            if (problem != null)
            {
                UpdateVersionLabel();
                if (manual) Flash("Couldn't reach GitHub. Are you online?");
                return;
            }
            if (!Updater.IsNewer(r))
            {
                pendingUpdate = null;
                btnUpdateBadge.Visible = false;
                UpdateVersionLabel();
                if (manual) Flash("You have the latest version (" + AppInfo.Version + ")");
                return;
            }
            pendingUpdate = r;
            btnUpdateBadge.Visible = true;
            tips.SetToolTip(btnUpdateBadge, "Version " + r.Ver + " is available");
            UpdateVersionLabel();
            if (manual) { ShowUpdate(); return; }
            if (updatePrompted || string.Equals(cfg.SkipVersion, r.Tag, StringComparison.OrdinalIgnoreCase)) return;
            updateWaiting = true;    // shown when you're in Autoclicker and it isn't busy (Tick)
            // not looking at the app (tray, minimized or playing): a Windows notification instead of waiting for you to click in
            if (NotInFront)
            {
                tray.Balloon(AppInfo.Name + " " + r.Ver + " is out", "Click here to see what's new and update.");
                balloonIsUpdate = true;
                balloonIsWhatsNew = false;
            }
        }

        void ShowUpdate()
        {
            var r = pendingUpdate;
            if (r == null) return;
            if (updateOpen) { updateWaiting = true; return; }   // another box (What's new) is open: show it right after
            bool running = ClickEngine.IsRunning;
            if (deferredSetup != null)
            {
                if (!running) { InstallDeferred(); return; }
                Flash(deferredOnClose ? "The update is ready. It installs when you close " + AppInfo.Name + "."
                                      : "The update is ready. It installs when this run ends.");
                return;
            }
            updateWaiting = false;
            updatePrompted = true;
            balloonIsUpdate = false;
            updateOpen = true;
            UpdateForm.Choice result;
            try
            {
                using (var f = new UpdateForm(r, running))
                {
                    if (Visible) f.ShowDialog(this); else f.ShowDialog();
                    result = f.Result;
                    if (f.Downloaded != null) deferredSetup = f.Downloaded;
                }
            }
            finally { updateOpen = false; }
            if (result == UpdateForm.Choice.Skip)
            {
                cfg.SkipVersion = r.Tag;
                cfg.Save();
                Flash("Skipped version " + r.Ver + ". Settings > Updates can still install it.");
            }
            else if (result == UpdateForm.Choice.Installing)
            {
                ExitForUpdate();   // the installer replaces the app and opens the new version
            }
            else if (result == UpdateForm.Choice.AfterRun || result == UpdateForm.Choice.OnClose)
            {
                deferredOnClose = result == UpdateForm.Choice.OnClose;
                Log.Info("Update " + r.Ver + " downloaded, installs " + (deferredOnClose ? "when the app closes" : "after the run"));
                if (!deferredOnClose && !ClickEngine.IsRunning) InstallDeferred();   // the run already ended while it downloaded
                else Flash(deferredOnClose ? "Update ready. It installs when you close " + AppInfo.Name + "."
                                           : "Update ready. It installs when this run ends.");
            }
        }

        string deferredSetup;       // a downloaded update waiting for the run to end or the app to close
        bool deferredOnClose;

        /// <summary>Installs the downloaded update now (the run has ended). The installer reopens the app.</summary>
        void InstallDeferred()
        {
            string path = deferredSetup;
            if (path == null || ClickEngine.IsRunning) return;
            deferredSetup = null;
            try
            {
                if (!System.IO.File.Exists(path)) throw new Exception("the downloaded file is gone");
                Log.Info("Installing the downloaded update");
                Updater.RunInstaller(path);
                ExitForUpdate();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "deferred update");
                Flash("Couldn't start the update. Settings > Check now to try again.");
            }
        }

        // ---------------- Running ----------------

        void ToggleFromButton()
        {
            if (ClickEngine.IsRunning) { ClickEngine.Stop(); return; }
            // a short countdown so the first click doesn't land on this window
            startedFromButton = true;
            StartClicking(segMode.SelectedIndex == 0 ? 3000 : 1000);
        }

        bool startedFromButton;

        /// <summary>Set before StartClicking when the app starts a run by itself (a schedule, a playlist, a trigger, a rescue): nobody may be there to press Next.</summary>
        bool startAlone;
        /// <summary>The run going on was started like that: it never stops at pause points.</summary>
        bool runAlone;

        void StartClicking(int delayMs)
        {
            if (stage != null) stage.Close();   // it covers what would be clicked
            bool alone = startAlone;
            startAlone = false;
            bool fromButton = startedFromButton;
            startedFromButton = false;
            bool debug = debugPending;
            debugPending = false;
            int startStep = startStepOverride;
            var testStep = testStepOverride;
            string goTo = goOverride;   // the map's "Take me there"
            goOverride = null;
            var combo = comboNext;      // a sequence played once by its own key
            comboNext = null;
            int slot = testStep != null ? -1 : slotOverride;
            startStepOverride = -1;
            testStepOverride = null;
            slotOverride = -1;
            if (recording) StopRecording();
            CancelStepCapture();
            CollectSettings();
            if (!RebaseSpots(true)) return;
            bool macro = combo == null && (cfg.Mode == 4 || slot >= 0);
            if (macro && slot < 0) slot = cfg.CurSlot;
            var macroSteps = testStep != null ? new List<MacroStep> { testStep } : macro ? cfg.Slots[slot] : cfg.Steps;
            if (goTo != null && macro && testStep == null)
            {
                startStep = macroSteps.Count;   // after the macro, so its own steps keep their numbers
                macroSteps = macroSteps.Concat(new[] { goTo == TestTheMap ? new MacroStep { Kind = StepKind.Call, X = Places.TestCall } : new MacroStep { Kind = StepKind.Call, X = Places.GoCall, Text = goTo, Ms = Places.GoLimit }, new MacroStep { Kind = StepKind.Jump, Button = (int)JumpType.Stop } }).ToList();
            }
            if (macro || testStep != null)
            {
                RefreshTargets();
                int noImg = macroSteps.FindIndex(st => !st.Off && st.UsesPictures && string.IsNullOrEmpty(st.Text));
                int lost = macroSteps.FindIndex(st => !st.Off && !st.ClicksPicture && st.Pictures().Any(p => !targets.Any(t => t.Name == p)));   // a click whose button is gone clicks its spot
                string imgProblem = noImg >= 0 ? "Step " + (noImg + 1) + " needs a picture"
                                  : lost >= 0 ? "Step " + (lost + 1) + ": the picture \"" + macroSteps[lost].Pictures().First(p => !targets.Any(t => t.Name == p)) + "\" isn't in your Images folder" : null;
                if (imgProblem != null && testStep == null)
                {
                    Flash(imgProblem);
                    if (Visible) SelectTab(TabKeys);
                    else TrayNote("The macro isn't ready", imgProblem + ".");
                    return;
                }
            }
            if (macro && testStep == null)
            {
                string problem = null;
                int bad = macroSteps.FindIndex(st => !st.Off && (st.Kind == StepKind.Press || st.Kind == StepKind.Hold || st.Kind == StepKind.Down || st.Kind == StepKind.Up) && st.Vk <= 0);
                int noSpot = macroSteps.FindIndex(st => !st.Off && st.NeedsSpot && !st.At);
                int badMath = macroSteps.FindIndex(st => !st.Off && MathProblem(st) != null);
                if (badMath >= 0) problem = "Step " + (badMath + 1) + ": " + MathProblem(macroSteps[badMath]);
                else if (cfg.Slots.Any(sl => sl.Any(st => !st.Off && st.Kind == StepKind.ReadNumber)) && !Ocr.Available)
                    problem = "Read number can't work here: " + Ocr.Problem;
                int noWin = macroSteps.FindIndex(st => !st.Off && st.Kind == StepKind.WaitWindow && string.IsNullOrWhiteSpace(st.Text));
                if (noWin >= 0) problem = "Step " + (noWin + 1) + " needs a window name";
                int noSub = macroSteps.FindIndex(st => !st.Off && st.Kind == StepKind.RunMacro && (st.Count < 0 || st.Count >= Settings.SlotCount || cfg.Slots[st.Count].Count == 0));
                if (noSub >= 0) problem = "Step " + (noSub + 1) + " plays " + cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, macroSteps[noSub].Count))] + ", which has no steps";
                if (macroSteps.Count == 0) problem = cfg.SlotNames[slot] + " has no steps yet (Macro tab)";
                if (slot != cfg.CurSlot && (bad >= 0 || noSpot >= 0)) problem = cfg.SlotNames[slot] + ": " + (bad >= 0 ? "step " + (bad + 1) + " has no key yet" : "step " + (noSpot + 1) + " needs a spot");
                else if (bad >= 0) problem = "Step " + (bad + 1) + " has no key yet";
                else if (noSpot >= 0) problem = "Step " + (noSpot + 1) + " needs a spot. Click its \"Pick\" button";
                if (problem == null)
                {
                    // a broken block (no End, an Else outside an If) can't run the way it reads
                    var broken = Logic.Build(macroSteps).Problems.FirstOrDefault(p => p.Error);
                    if (broken != null) problem = (slot != cfg.CurSlot ? cfg.SlotNames[slot] + ": " : "") + broken.Text + ". The \u22ef menu > Check for problems helps";
                }
                if (problem != null)
                {
                    Flash(problem);
                    if (Visible) SelectTab(TabKeys);
                    else TrayNote("The macro isn't ready", problem + ". Open " + AppInfo.Name + " and check the Macro tab.");
                    return;
                }
            }
            if (!macro && combo == null && testStep == null && cfg.Mode < 2)
            {
                string wrong = ClickProblem();
                if (wrong != null)
                {
                    Flash(wrong);
                    if (Visible) SelectTab(TabClick);
                    else TrayNote("Not ready yet", wrong + ".");
                    return;
                }
            }
            int seqTest = seqTestOverride, seqStart = seqStartOverride;
            seqTestOverride = -1; seqStartOverride = -1;
            bool rehearse = rehearseNext && cfg.Mode == 2 && !macro;
            rehearseNext = false;
            bool seqRun = cfg.Mode == 2 && !macro && combo == null;
            if (seqRun && seqTest < 0 && OnBeat && !playIn && !Beats.Lanes(cfg.Points).Any(i => SeqModel.Plays(cfg.Points, i) && cfg.SeqMore.Song.Any(c => Beats.Any(cfg.Points[i].Beat, c - 'A', cfg.SeqMore.Steps))) && Beats.Lanes(cfg.Points).Any(i => SeqModel.Plays(cfg.Points, i)))
            {
                Flash("The beat grid is empty. Put your points on it: click its picture in the Sequence tab.", 5000);
                if (Visible) SelectTab(1);
                else TrayNote("The beat grid is empty", "Open " + AppInfo.Name + " and put your points on the grid in the Sequence tab.");
                return;
            }
            if (seqRun && seqTest < 0 && SeqModel.PointCount(cfg.Points) > 0 && SeqModel.Blocks(cfg.Points).All(b => b.Items.Count == 0))
            {
                Flash("Every point is turned off. Turn one on in the Sequence tab.");
                if (Visible) SelectTab(1);
                else TrayNote("Every point is off", "Open " + AppInfo.Name + " and turn a point on in the Sequence tab.");
                return;
            }
            if (seqRun && SeqModel.PointCount(cfg.Points) == 0)
            {
                Flash("Add some points first (Add points or F8)");
                if (Visible) SelectTab(1);
                else TrayNote("No points yet", "Open " + AppInfo.Name + " and add points in the Sequence tab, or press F8 over a spot.");
                return;
            }
            List<Template> active = null;
            if (cfg.Mode == 3 && !macro && combo == null)
            {
                RefreshTargets();
                active = targets.Where(ActiveForSearch).ToList();
                if (active.Count == 0)
                {
                    Flash("Add an image to find first (Image tab)");
                    if (Visible) SelectTab(TabImage);
                    else TrayNote("Nothing to find yet", "Open " + AppInfo.Name + " and add an image in the Image tab.");
                    return;
                }
            }
            bool hasStopAt = false;
            int stopAtTick = 0;
            if (cfg.StopAtOn)
            {
                TimeSpan at;
                if (!TryParseTime(cfg.StopAt, out at))
                {
                    Flash("Stop at: type a time like 18:00");
                    if (Visible) SelectTab(TabClick);
                    return;
                }
                var when = DateTime.Today + at;
                if (when <= DateTime.Now) when = when.AddDays(1);
                hasStopAt = true;
                stopAtTick = Environment.TickCount + (int)(when - DateTime.Now).TotalMilliseconds;
            }
            Template stopImg = null;
            if (cfg.StopImgOn && testStep == null)
            {
                RefreshTargets();
                stopImg = targets.FirstOrDefault(t => t.Name == cfg.StopImg);
                if (stopImg == null)
                {
                    Flash(string.IsNullOrEmpty(cfg.StopImg) ? "Pick your stop picture first (Click tab > Start & stop), or turn it off"
                                                            : "Your stop picture \"" + cfg.StopImg + "\" isn't in your Images folder");
                    if (Visible) SelectTab(TabClick);
                    return;
                }
            }
            cfg.Save();
            long limit = cfg.LimitOn ? (long)cfg.Limit : 0;
            // the macro's own limits (Macro tab > Playback) count too: whichever comes first ends the run
            var own = macro && slot >= 0 && testStep == null ? cfg.SlotLimits[slot] : new SlotLimit();
            Func<long, long, long> first = (a, b) => a <= 0 ? b : b <= 0 ? a : Math.Min(a, b);
            IntPtr followHwnd = cfg.FollowWin && !string.IsNullOrEmpty(cfg.WinApp) && cfg.WinRect.Width > 0 ? FindGameWindow() : IntPtr.Zero;
            IntPtr bgHwnd = cfg.BgClicks && !string.IsNullOrEmpty(cfg.WinApp) ? FindGameWindow() : IntPtr.Zero;
            var stepImages = new Dictionary<string, Template>();
            foreach (var t in targets) { t.AnySize = cfg.Opt(t.Name).AnySize; if (!stepImages.ContainsKey(t.Name)) stepImages[t.Name] = t; }
            var job = new ClickJob
            {
                Mode = combo != null ? 2 : testStep != null || macro ? 4 : cfg.Mode,
                X = cfg.X,
                Y = cfg.Y,
                Button = cfg.Button,
                Seq = SeqModel.Blocks(cfg.Points, seqTest),
                SeqOrder = cfg.SeqOrder,
                SeqSpeed = cfg.SeqSpeed,
                SeqMore = cfg.SeqMore.Clone(),
                SeqStart = seqStart,
                SeqTest = seqTest >= 0,
                SeqGapMs = cfg.SeqGapMs,
                Extras = cfg.Click.Clone(),
                Double = cfg.Double,
                IntervalMs = IntervalMs(),
                IntervalMaxMs = cfg.Mode == 4 ? 0 : IntervalMaxMs(),
                MaxClicks = cfg.Mode == 2 || macro || testStep != null ? 0 : limit,
                MaxRounds = testStep != null || rescueOnceNext || seqTest >= 0 ? 1 : cfg.Mode == 2 || macro ? first(limit, macro ? own.Rounds : 0) : 0,
                MaxFinds = own.Finds,
                Glide = cfg.Glide,
                KeepAwake = cfg.KeepAwake,
                FollowHwnd = followHwnd,
                BgHwnd = bgHwnd,
                FollowRect = cfg.WinRect,
                Steps = ResolvedCopy(macroSteps),
                SlotSteps = cfg.Slots.Select(ResolvedCopy).ToArray(),
                MacroGapMs = (int)cfg.MacroGapMs,
                MacroSpeed = cfg.MacroSpeed,
                StartStep = Math.Max(0, startStep),
                TimeSteps = testStep == null && goTo == null,
                Film = cfg.FlowFilm && macro && testStep == null && goTo == null,
                Debug = debug && macro && testStep == null,
                StepImages = stepImages,
                StartVars = macro && slot >= 0 ? Logic.ParseVars(cfg.SlotVars[slot]) : null,
                StepArea = SystemInformation.VirtualScreen,
                PauseAway = cfg.PauseAway,
                Failsafe = cfg.Failsafe,
                RapidGuard = cfg.RapidGuard,
                FailsafeCorner = FailsafeCornerPoint(),
                FocusHwnd = lastOtherFg,
                FocusAlways = fromButton && Visible,
                StartDelayMs = Math.Max(cfg.Mode == 3 ? Math.Min(delayMs, 500) : delayMs, (int)(cfg.StartDelaySec * 1000)),
                Targets = active ?? new List<Template>(),
                MatchLevel = cfg.ImgLevel,
                Once = cfg.ImgOnce,
                ReturnMouse = cfg.ImgReturn,
                Area = SearchArea(),
                AreaWindow = LookKey() == "window",
                ClickAll = cfg.ImgAll,
                MissShots = cfg.MissShots && testStep == null,
                ScanMs = Settings.ImgScanMs[Math.Max(0, Math.Min(2, cfg.ImgScan))],
                AfterClickMs = cfg.ImgAfterMs,
                Opts = (active ?? new List<Template>()).Distinct().ToDictionary(t => t, t => cfg.Opt(t.Name).Clone()),
                HoldClickMs = cfg.HoldOn ? (int)Math.Round(cfg.HoldSec * 1000) : 0,
                JitterPct = cfg.HumanOn ? (int)cfg.HumanPct : 0,
                JitterPx = cfg.HumanOn ? (int)cfg.HumanPx : 0,
                RunForMs = first(cfg.RunForOn ? (long)(cfg.RunForMin * 60000) : 0, (long)(own.Minutes * 60000)),
                HasStopAt = hasStopAt,
                StopAtTick = stopAtTick,
                StopImage = stopImg,
                StopGameClosed = cfg.StopGameClosed && testStep == null,
                BreakEveryMs = cfg.BreakOn && testStep == null ? (int)(cfg.BreakEveryMin * 60000) : 0,
                BreakForMs = cfg.BreakOn && testStep == null ? (int)(cfg.BreakForMin * 60000) : 0,
                PauseOnTouch = cfg.PauseOnTouch && testStep == null && !debug   // step by step: you use the mouse to press Next
            };
            comboRun = combo == null ? null : combo.Name;
            if (combo != null)
            {
                // the whole sequence as one point, once
                var one = new SeqBlock();
                one.Items.Add(SeqModel.Nested(combo));
                job.Seq = new List<SeqBlock> { one };
                job.SeqOrder = 0; job.SeqGapMs = 0; job.SeqStart = -1; job.SeqTest = false;
                job.SeqSpeed = combo.Speed;
                job.SeqMore = new SeqMore { Smart = combo.More.Smart };
                job.MaxRounds = 1; job.MaxClicks = 0; job.StartDelayMs = 0;
            }
            rehearsing = rehearse;
            if (rehearse)
            {
                // nothing is touched, so nothing that watches the game or the mouse counts
                job.Rehearse = true;
                job.StartDelayMs = 0;
                job.FollowHwnd = job.BgHwnd = IntPtr.Zero;
                job.StopImage = null;
                job.PauseAway = job.PauseOnTouch = job.StopGameClosed = false;
                job.BreakEveryMs = 0;
            }
            if (job.Mode == 2 && combo == null) { ranMore = cfg.SeqMore.Clone(); ranPoints = cfg.Points.Select(p => p.Clone()).ToList(); ranSeq = cfg.SeqName; ranRehearsed = rehearse; }
            runAlone = alone;
            var pausePoints = job.Mode == 4 && testStep == null && !alone ? FlowPausesFor(slot) : new List<int>();
            ClickEngine.SetPausePoints(pausePoints);
            if (pausePoints.Count > 0) job.PauseOnTouch = false;   // at a pause point you use the mouse to press Next
            if (job.Debug) { job.BreakEveryMs = 0; job.BreakForMs = 0; }
            FitPictures(job, followHwnd);
            StartTouchWatch((job.PauseOnTouch && job.Mode != 0) || job.UsesIdle);   // When idle blocks need to see you use the mouse
            runMacro = job.Mode == 4;
            runStarted = DateTime.Now;
            runIsTest = testStep != null || goTo != null;
            runWhat = combo != null ? "Combo " + combo.Name : testStep != null ? "Test step" : goTo == TestTheMap ? "Test the ways" : goTo != null ? "Go to " + goTo : macro ? cfg.SlotNames[slot] : AreaMode ? "Area"
                    : new[] { "Follow mouse", "Fixed spot", "Sequence", "Find image", "Macro" }[Math.Max(0, Math.Min(4, cfg.Mode))];
            runSlot = testStep != null ? cfg.CurSlot : macro ? slot : -1;
            if (macro && testStep == null) KeepVersions(slot);
            runStepCount = job.Steps.Length;
            runNotes = job.Steps.Select(x => x.Note ?? "").ToArray();
            lastFinds = 0;
            lastEnd = EndReason.User;
            everRan = true;
            Log.Info("Run started: mode " + job.Mode + (job.Mode == 4 ? ", " + job.Steps.Length + " steps" + (startStep > 0 ? " from step " + (startStep + 1) : "") + (testStep != null ? " (test)" : "") : ""));
            rescueOnceNext = false;
            ClickEngine.Start(job);
            if (cfg.HideWhileClicking && Visible && !rehearse && combo == null) HideToTray();
            Tick();
        }

        static MacroStep[] ResolvedCopy(List<MacroStep> steps)
        {
            var copy = steps.Select(st => st.Clone()).ToList();
            MacroStep.ResolveJumps(copy);
            return copy.ToArray();
        }

        static bool TryParseTime(string s, out TimeSpan t)
        {
            t = TimeSpan.Zero;
            s = (s ?? "").Trim().Replace('.', ':').Replace('h', ':').Replace('H', ':');
            if (s.EndsWith(":")) s += "00";
            if (s.Length == 4 && !s.Contains(":")) s = s.Substring(0, 2) + ":" + s.Substring(2);
            if (s.Length <= 2 && !s.Contains(":")) s += ":00";
            var parts = s.Split(':');
            int h, m;
            if (parts.Length != 2 || !int.TryParse(parts[0], out h) || !int.TryParse(parts[1], out m)) return false;
            if (h < 0 || h > 23 || m < 0 || m > 59) return false;
            t = new TimeSpan(h, m, 0);
            return true;
        }

        void UpdateLocks()
        {
            if (pointList == null || sessionList == null || tileGrid == null) return;
            bool run = ClickEngine.IsRunning;
            bool seq = segMode.SelectedIndex == 2;
            int n = cfg.Points.Count;
            bool mac = segMode.SelectedIndex == 4;
            segMode.Locked = run;
            segClick.Locked = run;
            actionBtn.Locked = run && !seq && !mac;
            stepSpeed.Locked = run || mac;
            segUnit.Locked = run || mac;
            tglSpeedRange.Locked = run || mac;
            stepSpeedTo.Locked = run || mac || !tglSpeedRange.Checked;
            segButton.Locked = run || seq || mac;
            LockClickExtras(run);
            if (speedChips != null) speedChips.Locked = run || mac;
            if (clickSlotPicker != null) clickSlotPicker.Locked = run;
            if (stepList != null)
            {
                int sn = cfg.Steps.Count;
                btnRecord.Locked = run || (recording && recPoints);
                btnAddStep.Locked = run || recording;
                if (btnClearSteps != null) btnClearSteps.Locked = run || recording || sn == 0;
                foreach (var r in stepList.Rows) ((SkControl)r).Locked = run || recording;
                UpdateStepBar();
                UpdateMacroOverlays();
                stepGap.Locked = run;
                stepSpeedM.Locked = run;
                tglUseMacro.Locked = run;
                btnShare.Locked = run || recording;
                UpdateUndoButton();
            }
            tglDouble.Locked = run;
            tglLimit.Locked = run;
            stepLimit.Locked = run || !tglLimit.Checked;
            btnAdd.Locked = run || recording;
            if (btnRecPts != null)
            {
                btnRecPts.Locked = run || (recording && !recPoints);
                tglRounds.Locked = run;
                for (int i = 0; i < 3; i++) if (tglOwn[i] != null) { tglOwn[i].Locked = run; stepOwn[i].Locked = run || !tglOwn[i].Checked; }
                if (segTrig != null) { segTrig.Locked = run; btnTrigValue.Locked = run || cfg.SlotTrigs[cfg.CurSlot].Kind == 0; }
                stepRounds.Locked = run || !tglRounds.Checked;
                stepSeqGap.Locked = run;
                segOrder.Locked = run;
                btnSeqSpeed.Locked = run;
                seqPicker.Locked = run || recording;
                UpdateSeqButtons();
            }
            btnShow.Locked = run || recording;
            btnSeqMore.Locked = run || recording;
            foreach (var r in pointList.Rows) ((SkControl)r).Locked = run;
            LockSessions(run);
            btnCapture.Locked = run;
            btnArea.Locked = run;
            segLevel.Locked = run;
            segOnce.Locked = run;
            tglImgAll.Locked = run;
            segLook.Locked = run;
            screenMap.Locked = run;
            folderBar.Locked = run;
            foreach (var b in new SkControl[] { btnPaste, btnImportPic, btnTestAll, btnShowArea, segScan, stepImgAfter }) b.Locked = run;
            tglReturn.Locked = run;
            tileGrid.Locked = run;
            if (run && detScroll != null && detScroll.Visible) BeginInvoke(new Action(ClosePictureDetails));
            if (tglHold == null) return;
            tglHold.Locked = run;
            stepHold.Locked = run || !tglHold.Checked;
            stepDelay.Locked = run;
            tglRunFor.Locked = run;
            stepRunFor.Locked = run || !tglRunFor.Checked;
            tglStopAt.Locked = run;
            stopAtBox.Locked = run;
            stopAtBox.Box.ReadOnly = run || !tglStopAt.Checked;
            stopAtBox.Box.ForeColor = run || !tglStopAt.Checked ? Theme.Faint : Theme.Text;
            tglHuman.Locked = run;
            segGlide.Locked = run;
            stepHumanPct.Locked = run || !tglHuman.Checked;
            stepHumanPx.Locked = run || !tglHuman.Checked;
            tglBreak.Locked = run;
            stepBreakEvery.Locked = run || !tglBreak.Checked;
            stepBreakFor.Locked = run || !tglBreak.Checked;
            tglFollowWin.Locked = run;
            tglBgClicks.Locked = run;
            btnTestBg.Locked = run;
            btnLinkWin.Locked = run;
            foreach (var k in AllKeyCaptures()) k.Locked = run;
        }

        void Flash(string text, int ms = 3000)
        {
            flashText = text;
            if (stage != null && !stage.IsDisposed) stage.Say(text);
            flashUntil = Environment.TickCount + ms;
            if (flowBig != null && !flowBig.IsDisposed) flowBig.Say(text, ms);   // it covers the place where this shows
            Tick();
        }

        void OnHotkey(int vk)
        {
            bool run = ClickEngine.IsRunning;
            if (vk == 0) return;
            if (run && vk == cfg.HkPause && ClickEngine.Debugging) { ClickEngine.DebugNext(); Tick(); return; }   // step by step: the Pause key runs the next step
            if (vk == cfg.HkStart)
            {
                if (run) { holdRun = false; ClickEngine.Stop(); }
                else if (cfg.Click.HoldKey) HoldKeyDown();
                else StartClicking(0);
            }
            else if (vk == cfg.HkPause)
            {
                if (run) TogglePause();
                else Flash(Settings.KeyName(cfg.HkPause) + " pauses a run. Start one first.");
            }
            else if (vk == cfg.HkFixed && !run)
            {
                RebaseSpots(false);
                var p = Cursor.Position;
                SetSpot(p);
                Marker.Ping(p);
                Flash("Fixed spot set to " + p.X + ", " + p.Y);
                CollectSettings(); cfg.Save();
            }
            else if (vk == cfg.HkAdd && !run)
            {
                RebaseSpots(false);
                AddPointAt(Cursor.Position);
            }
            else if (vk == cfg.HkRecord)
            {
                QuickRecord();
            }
            else if (vk == cfg.HkPicture && vk != 0)
            {
                QuickPicture();
            }
            else if (vk == cfg.HkSession)
            {
                if (run) Flash("Stop the run first, then switch sessions");
                else NextSession();
            }
            else
            {
                int si = Array.IndexOf(cfg.SlotKeys, vk);
                if (si >= 0)
                {
                    if (run) ClickEngine.Stop();
                    else { slotOverride = si; StartClicking(0); }
                }
                else ComboKey(vk);
            }
            Tick();
        }

        // ---- hotkey hook watchdog ----
        readonly bool[] hkPrev = new bool[2];
        int hkWatchKey, hkWatchAt;

        /// <summary>
        /// Windows can drop a keyboard hook without telling anyone. If Start/Stop or Pause is pressed and the hook
        /// doesn't report it, install the hook again and handle that press here.
        /// </summary>
        void CheckHookAlive()
        {
            if (!keys.Active || capturing != null || recording || stepCap != null) { hkWatchKey = 0; return; }
            int now = Environment.TickCount;
            int[] watch = { cfg.HkStart, cfg.HkPause };
            if (hkWatchKey != 0)
            {
                if (keys.LastEventTick - (hkWatchAt - 150) >= 0) hkWatchKey = 0;   // the hook saw it: all good
                else if (now - hkWatchAt > 300)
                {
                    int k = hkWatchKey;
                    hkWatchKey = 0;
                    Log.Info("The hotkey hook stopped responding. Installed it again.");
                    keys.Reinstall();
                    OnHotkey(k);
                }
            }
            for (int i = 0; i < watch.Length; i++)
            {
                bool d = watch[i] != 0 && Native.KeyDown(watch[i]);
                if (d && !hkPrev[i] && hkWatchKey == 0) { hkWatchKey = watch[i]; hkWatchAt = now; }
                hkPrev[i] = d;
            }
        }

        void Tick()
        {
            tray.Show();
            ClickEngine.UiBeat();   // crash guard: the window is alive
            CheckHookAlive();
            if (!keys.Active)
            {
                bool f6 = cfg.HkStart != 0 && Native.KeyDown(cfg.HkStart);
                bool f7 = cfg.HkFixed != 0 && Native.KeyDown(cfg.HkFixed);
                bool f8 = cfg.HkAdd != 0 && Native.KeyDown(cfg.HkAdd);
                if (capturing == null)
                {
                    if (f6 && !prevF6) OnHotkey(cfg.HkStart);
                    if (f7 && !prevF7) OnHotkey(cfg.HkFixed);
                    if (f8 && !prevF8) OnHotkey(cfg.HkAdd);
                }
                prevF6 = f6; prevF7 = f7; prevF8 = f8;
            }

            ClickEngine.Exclude = Visible && WindowState != FormWindowState.Minimized ? Bounds : InMini ? mini.Bounds : Rectangle.Empty;
            TrackOtherWindow();
            bool running = ClickEngine.IsRunning;
            int wait = ClickEngine.MsUntilStart;
            long n = ClickEngine.Clicks;
            BeatTick(running);
            bool seq = segMode.SelectedIndex == 2 && !(running && (runMacro || comboRun != null));

            // image found: ping
            long fnd = ClickEngine.Finds;
            if (running && fnd > lastFinds) { if (cfg.SoundFound) PlaySound(sndFound); }
            lastFinds = fnd;

            if (running) endHandled = false;
            if (wasRunning && !running && !endHandled)
            {
                endHandled = true;   // Flash runs Tick again: without this a message in here would never stop coming back
                StartTouchWatch(false);
                if (importAfterRun) { importAfterRun = false; BeginInvoke(new Action(ProcessImports)); }
                if (deferredSetup != null && !deferredOnClose) BeginInvoke(new Action(InstallDeferred));
                lastEnd = ClickEngine.LastEnd;
                if (!everRan) everRan = true;
                if (lastEnd != EndReason.User && lastEnd != EndReason.Failsafe && cfg.SoundDone) PlaySound(sndDone);
                if (lastEnd == EndReason.Failsafe) Log.Info("Stopped by the failsafe corner");
                if (lastEnd == EndReason.GameClosed) Log.Info("Stopped: the game window closed");
                if (lastEnd == EndReason.Picture) Log.Info("Stopped: the stop picture appeared");
                if (lastEnd == EndReason.Frozen) Log.Info("Stopped by the crash guard: the window stopped responding for 5 s while the run went on");
                PlacesRunEnded();
                Log.Info("Run ended: " + lastEnd + ", " + n + " actions, " + Dur((int)Math.Min(int.MaxValue, ClickEngine.RunMs)));
                if (rehearsing) { rehearsing = false; ShowRehearsing(); Flash("Rehearsal over. Nothing was clicked."); }
                if (runIsTest && ClickEngine.VarsText.Length > 0) Flash("Test: " + ClickEngine.VarsText);
                if (runMacro && !runIsTest && ClickEngine.LastTiming != null) { timingSlot = runSlot; timingName = runWhat; timingRounds = ClickEngine.Rounds; }
                if (!runIsTest && !rehearsing && (n > 0 || fnd > 0 || ClickEngine.RunMs > 1000))
                {
                    var rr = new RunRecord { When = runStarted, Session = currentSession ?? "", What = runWhat, Ms = ClickEngine.RunMs, Actions = n, Finds = fnd, Ended = EndText(lastEnd) };
                    if (runMacro) AddHealth(rr, ClickEngine.LastHealth);
                    History.Add(rr);
                    if (histAll != null) histAll.Add(rr);
                    RefreshHistory();
                }
                cfg.StatClicks += n;
                cfg.StatMs += ClickEngine.RunMs;
                cfg.StatFinds += fnd;
                if (n > 0 || fnd > 0) cfg.StatRuns++;
                cfg.Save();
                if (lastEnd != EndReason.User && !Visible)
                    TrayNote(lastEnd == EndReason.Error || lastEnd == EndReason.Failsafe || lastEnd == EndReason.Frozen ? AppInfo.Name + " stopped" : AppInfo.Name + " finished",
                        lastEnd == EndReason.Failsafe ? "The failsafe stopped it (mouse in the corner)."
                        : lastEnd == EndReason.Frozen ? "The crash guard stopped it: the app stopped responding."
                        : lastEnd == EndReason.Error ? "Something went wrong. Settings > Open logs has the details."
                        : lastEnd == EndReason.Timer ? "The timer ended the run."
                        : lastEnd == EndReason.GameClosed ? "The game closed, so it stopped."
                        : lastEnd == EndReason.Picture ? "Your stop picture appeared."
                        : lastEnd == EndReason.Counter ? "A counter step reached its number."
                        : lastEnd == EndReason.MacroStop ? "A Stop step ended the macro." : "It reached your limit.");
            }
            CheckAutoLoad(running);
            AutoTick(running);
            if (Environment.TickCount - scheduleTick > 5000) { scheduleTick = Environment.TickCount; CheckSchedules(); }
            if (cfg.ThemeAuto != 0 && Environment.TickCount - themeCheckTick > 3000) RefreshTheme();
            if ((showSpots || SpotPins.Visible) && Environment.TickCount - spotsTick > 250) UpdateSpotPins();
            if (running && dry != null) dry.Stop();
            if (tutorialPending && !running && !recording && !updateOpen && Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this)
                ShowTutorial();
            ShowInviteIfDue(running);
            // opened from the background check's notification: check now (the prompt comes first, What's new after)
            if (OpenUpdateOnStart && !updateOpen && !checkingUpdate) { OpenUpdateOnStart = false; CheckForUpdate(true); }
            if (whatsNewPending && !running && !recording && !updateOpen && !checkingUpdate && !updateWaiting && !OpenUpdateOnStart && Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this)
                ShowWhatsNew();
            else if (whatsNewPending && !whatsNewNoted && !updateOpen && NotInFront && Environment.TickCount - startedAt > 4000)
            {
                // updated while you were away or playing: say so once, the notes open when you click it or come back
                whatsNewNoted = true;
                tray.Balloon(AppInfo.Name + " was updated to " + AppInfo.Version, "Click here to see what's new.");
                balloonIsWhatsNew = true;
                balloonIsUpdate = false;
            }
            if (updateWaiting && !running && !recording && stepCap == null && capturing == null
                && Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this)
                ShowUpdate();
            UpdateStats(running);
            if (running != wasRunning) { UpdateLocks(); if (textForm != null && textForm.Visible) textForm.SetLocked(running || recording); }
            wasRunning = running;

            startBtn.SetState(!running ? StartButton.Mode.Idle : (wait > 0 ? StartButton.Mode.Countdown : StartButton.Mode.Running),
                (wait + 999) / 1000);

            string count = n.ToString("N0", CultureInfo.CurrentCulture);
            if (countLbl.Text != count) countLbl.Text = count;
            string cap = MacroUi ? (n == 1 ? "step" : "steps") : cfg.Click.KeyOn && PlainClicks ? (n == 1 ? "press" : "presses") : (n == 1 ? "click" : "clicks");
            countLbl.Tail = cap;

            bool flashing = flashText.Length > 0 && Environment.TickCount - flashUntil < 0;
            string status;
            Color sc = Theme.Muted;
            string startKey = Settings.KeyName(cfg.HkStart);
            if (running && wait > 3500)
                status = "Starting in " + Dur(wait + 999) + "...";
            else if (running && wait > 0)
                status = segMode.SelectedIndex == 0 ? "Move your mouse to where it should click" : "Starting...";
            else if (running && ClickEngine.AwayPaused)
            {
                status = "Paused: your game isn't in front. Settings can turn this off.";
                sc = Color.FromArgb(255, 196, 77);
            }
            else if (running && ClickEngine.BreakMsLeft >= 0)
            {
                status = "Taking a short break, back in " + Dur(ClickEngine.BreakMsLeft + 999) + ".";
                sc = Theme.Accent2;
            }
            else if (running && ClickEngine.TouchPaused)
            {
                status = "Paused while you use the mouse. Let go to continue.";
                sc = Color.FromArgb(255, 196, 77);
            }
            else if (running && ClickEngine.Paused)
            {
                status = "Paused. " + Settings.KeyName(cfg.HkPause) + " resumes, " + startKey + " stops.";
                sc = Color.FromArgb(255, 196, 77);
            }
            else if (running && ClickEngine.DebugWaiting)
            {
                status = "Step by step: Next or " + Settings.KeyName(cfg.HkPause) + " runs step " + (ClickEngine.DebugIndex + 1) + ".";
                sc = Theme.Accent2;
            }
            else if (running)
            {
                sc = Theme.Good;
                if (MacroUi)
                {
                    int cp = Math.Max(0, ClickEngine.CurrentPoint);
                    status = RunLabel() + "Step " + (cp + 1) + " of " + runStepCount + RunNote(cp) + "  ·  round " + (ClickEngine.Rounds + 1)
                           + (ClickEngine.VarsText.Length > 0 ? "  ·  " + ClickEngine.VarsText : "");
                }
                else if (comboRun != null) status = "Playing the combo \"" + comboRun + "\"";
                else if (seq && ClickEngine.ComboName != null) status = "Combo \"" + ClickEngine.ComboName + "\", then on with the sequence";
                else if (seq && ClickEngine.Beat != null)
                {
                    var bn = ClickEngine.Beat;
                    status = (playIn ? "Playing in: pattern " : rehearsing ? "Rehearsing, no clicks: pattern " : "On the beat: pattern ") + (char)('A' + bn.Pattern) + ", step " + (bn.Step + 1) + "  ·  round " + (ClickEngine.Rounds + 1) + (cfg.LimitOn ? " of " + Num(cfg.Limit, "#,##0") : "");
                }
                else if (seq)
                {
                    int cp = Math.Max(0, ClickEngine.CurrentPoint);
                    status = (rehearsing ? "Rehearsing, no clicks: point " : "Point ") + SeqPointNo(cp) + " of " + SeqModel.PointCount(cfg.Points) + "  ·  round " + (ClickEngine.Rounds + 1) + (cfg.LimitOn ? " of " + Num(cfg.Limit, "#,##0") : "");
                }
                else if (segMode.SelectedIndex == 3)
                {
                    string fn; Point fp; int fms;
                    ClickEngine.GetFindStatus(out fn, out fp, out fms);
                    if (fn != null) status = "Found \"" + fn + "\" at " + fp.X + ", " + fp.Y;
                    else { status = "Watching the screen...  (" + fms + " ms per look)"; sc = Theme.Accent2; }
                }
                else if (ClickEngine.ColorWaiting) { status = "Waiting for the color at " + cfg.Click.WatchX + ", " + cfg.Click.WatchY; sc = Theme.Accent2; }
                else if (AreaMode) status = "Clicking in the area" + (ClickEngine.Rounds > 0 ? "  \u00b7  pass " + (ClickEngine.Rounds + 1) : "");
                else status = cfg.Click.HasKey ? "Pressing " + ClickKeyText() + (segMode.SelectedIndex == 1 ? " at " + cfg.X + ", " + cfg.Y : "")
                            : segMode.SelectedIndex == 1 ? "Clicking at " + cfg.X + ", " + cfg.Y : "Clicking under your mouse";
            }
            else if (recording)
            {
                int kn = rec.Count(x => x.Down || x.Wheel != 0);
                status = "Recording" + (kn > 0 ? " (" + kn + (kn == 1 ? " input)" : " inputs)") : "") + ". Esc or " + startKey + " stops.";
                sc = Theme.Danger1;
            }
            else if (flashing) { status = flashText; sc = Theme.Accent2; }
            else if (!everRan) status = "Ready. Press Start or " + startKey + ".";
            else if (lastEnd == EndReason.Limit) status = "Done! Reached your limit.";
            else if (lastEnd == EndReason.Failsafe) { status = "Stopped: the mouse hit the failsafe corner."; sc = Color.FromArgb(255, 196, 77); }
            else if (lastEnd == EndReason.Timer) status = "Done! The timer ended the run.";
            else if (lastEnd == EndReason.GameClosed) { status = "Stopped: the game closed."; sc = Color.FromArgb(255, 196, 77); }
            else if (lastEnd == EndReason.Picture) status = "Stopped: your stop picture appeared.";
            else if (lastEnd == EndReason.Counter) status = "Done! The counter reached its number.";
            else if (lastEnd == EndReason.MacroStop) status = "Done! A Stop step ended the macro.";
            else if (lastEnd == EndReason.ColorMiss) { status = "Stopped: a point's color didn't show up in time."; sc = Color.FromArgb(255, 196, 77); }
            else if (lastEnd == EndReason.Error) { status = "Stopped by an error. Settings > Open logs"; sc = Theme.Danger1; }
            else if (lastEnd == EndReason.Frozen) { status = "Crash guard: the app froze, so the run stopped."; sc = Color.FromArgb(255, 196, 77); }
            else status = "Stopped. Press Start or " + startKey + " to go again.";
            if (running && wait == 0 && ClickEngine.GuardThrottling && !ClickEngine.Paused) status += "  ·  safe speed cap";
            if (statusLbl.Text != status || statusLbl.Color != sc)
            {
                statusLbl.Color = sc;
                statusLbl.Text = status;
                statusLbl.Invalidate();
            }

            // highlight the point being clicked
            int active = running && seq && wait == 0 ? ClickEngine.CurrentPoint : -1;
            var sidesNow = active < 0 ? new int[0] : ClickEngine.SideRows;
            if (active != lastActive || !sidesNow.SequenceEqual(litSides))
            {
                litSides = sidesNow;
                ShowActivePoint(active);
                lastActive = active;
            }
            UpdateSeqLive(running && seq, wait);
            UpdateClickLive(running, wait);
            CheckHoldKey(false);
            if (stage != null && !stage.Shows(cfg.Points)) stage.Close();   // another sequence or session was opened with a key
            TrackSeqUndo();
            int activeStep = running && runMacro && runSlot == cfg.CurSlot && wait == 0 ? ClickEngine.CurrentPoint : -1;
            if (activeStep != lastActiveStep)
            {
                var rows = stepList.Rows;
                for (int i = 0; i < rows.Count; i++) ((StepRow)rows[i]).Active = i == activeStep;
                if (activeStep >= 0 && pages[TabKeys].Visible) stepList.ScrollTo(activeStep);
                lastActiveStep = activeStep;
            }
            UpdateFlowLive(activeStep, running);
            UpdateMacroLive(running, wait);
            UpdateImageLive(running);
            UpdateSessionLive(running);

            UpdateOverlay(running, wait, count, cap, seq);
            UpdateDebug(running);
            if (InMini)
            {
                bool pz = running && (ClickEngine.Paused || ClickEngine.AwayPaused || ClickEngine.TouchPaused || ClickEngine.BreakMsLeft >= 0);
                string mStatus = status;
                if (running && wait == 0 && !pz)
                    mStatus = (MacroUi ? RunLabel() + "Step " + (Math.Max(0, ClickEngine.CurrentPoint) + 1) + " of " + runStepCount
                            : seq ? "Point " + SeqPointNo(ClickEngine.CurrentPoint) + " of " + SeqModel.PointCount(cfg.Points)
                            : "Running") + LeftText();
                else if (pz) mStatus = ClickEngine.AwayPaused ? "Paused  \u00b7  game not in front"
                                     : ClickEngine.BreakMsLeft >= 0 ? "Break  \u00b7  back in " + Dur(ClickEngine.BreakMsLeft + 999)
                                     : ClickEngine.TouchPaused ? "Paused  \u00b7  you're using the mouse"
                                     : "Paused  \u00b7  " + Settings.KeyName(cfg.HkPause) + " resumes";
                else if (running) mStatus = "Starting in " + Dur(wait + 999);
                else if (!flashing && !recording) mStatus = modeLbl.Text;
                mini.SetVars(running && runMacro ? ClickEngine.VarsText.Replace("  ", "  \u00b7  ") : "");
                mini.SetState(!running ? "Start" : pz && !ClickEngine.AwayPaused ? "Resume" : "Stop", running && !(pz && !ClickEngine.AwayPaused), count + " " + cap, mStatus, sc);
            }
            bool pausedNow = running && (ClickEngine.Paused || ClickEngine.AwayPaused);
            if (Environment.TickCount - lastTray > 1000 || running != wasRunning || pausedNow != wasPaused)
            {
                lastTray = Environment.TickCount;
                tray.SetState(running && wait == 0 && !pausedNow, pausedNow ? AppInfo.Name + ": paused (" + count + ")  " + Settings.KeyName(cfg.HkPause) + " resumes"
                    : running ? AppInfo.Name + ": clicking (" + count + ")  " + startKey + " to stop"
                    : AppInfo.Name + ": ready  " + startKey + " to start");
                wasPaused = pausedNow;
            }

            // stay light: 30 updates a second only while you can see the window,
            // fewer while a run goes on in the background, and 4 a second when idle in the tray
            bool onScreen = (Visible && WindowState != FormWindowState.Minimized) || InMini;
            int want = onScreen ? 33 : running || recording || (dry != null && dry.Running) ? 100 : 250;
            if (ui.Interval != want) ui.Interval = want;
            HealthCheck();
        }

        int healthTick = Environment.TickCount;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int flags);

        /// <summary>Every hour, notes memory and Windows handle use in the log, so a leak would show up in bug reports.</summary>
        void HealthCheck()
        {
            if (Environment.TickCount - healthTick < 60 * 60 * 1000) return;
            healthTick = Environment.TickCount;
            try
            {
                using (var p = System.Diagnostics.Process.GetCurrentProcess())
                {
                    int gdi = GetGuiResources(p.Handle, 0), user = GetGuiResources(p.Handle, 1);
                    string line = "Health: " + (p.PrivateMemorySize64 >> 20) + " MB, " + gdi + " GDI, " + user + " USER, " + p.HandleCount + " handles";
                    if (gdi > 3000 || user > 3000) Log.Error(new Exception(line), "too many Windows objects");
                    else Log.Info(line);
                }
            }
            catch { }
        }
    }
}
