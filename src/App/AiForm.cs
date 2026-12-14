using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The AI window, beside the main one: Build (describe a macro, the AI writes it), Pilot (the AI plays live),
    /// Fix (the AI reads a macro and its last run and repairs it) and Settings.
    /// The main buttons sit along the bottom edge, full width, where they are easy to hit.
    /// </summary>
    class AiForm : Form
    {
        public const int W = 520, H = 664;
        const int Top0 = 92;   // where the views start

        // ---- what the main window gives it
        public Func<AiShot> TakeShot;                 // the game window now (null if it isn't open)
        public Func<IEnumerable<string>> PictureNames;
        public Func<string> CurrentScript, RunInfo;
        public Func<bool> Busy;                       // a run or a recording is going
        public event Action<bool> RescueChanged;
        public event Action<List<MacroStep>, int, string> ApplyRequested;   // steps, 0 replace / 1 add to end / 2 new macro, what it is
        public event Action<AiRun> PilotRequested;
        public event Action StopRequested;
        public event Action PicturesChanged;

        readonly AiConfig cfg = AiConfig.Current;
        readonly Segmented tabs;
        readonly Panel[] views = new Panel[4];
        readonly Panel notice;
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer ui = new System.Windows.Forms.Timer { Interval = 120 };
        Writer build, fix;

        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);

        public AiForm()
        {
            Text = AppInfo.Name + " AI";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(this, new TextLabel { TextFont = Theme.F(13.5f, true), Text = "AI macros" }, 16, 10, 200, 26);
            var close = Put(this, new IconButton { Glyph = IconButton.Kind.Close }, W - 46, 0, 46, 40);
            close.Pressed += (s, e) => Hide();
            tabs = Put(this, new Segmented("Build", "Pilot", "Fix", "Settings")
            {
                Icons = new[] { "spark", "route", "pencil", "gear" },
                FontPx = 13f,
                Tooltips = new[]
                {
                    "Describe a macro; the AI writes the steps",
                    "The AI plays live to reach a goal, then you can save what it did",
                    "The AI reads this macro and its last run, and fixes it",
                    "Which AI, limits and safety"
                }
            }, 16, 42, W - 32, 40);
            tabs.Changed += (s, e) => ShowView(tabs.SelectedIndex);

            for (int i = 0; i < 4; i++)
            {
                views[i] = new Panel { BackColor = Theme.Bg, Visible = i == 0 };
                views[i].Bounds = new Rectangle(0, Theme.S(Top0), Theme.S(W), Theme.S(H - Top0));
                Controls.Add(views[i]);
            }
            build = new Writer(this, views[0], false);
            BuildPilot(views[1]);
            fix = new Writer(this, views[2], true);
            BuildSettings(views[3]);

            notice = new Panel { BackColor = Theme.Bg, Visible = false };
            notice.Bounds = new Rectangle(0, Theme.S(Top0 - 50), Theme.S(W), Theme.S(H - Top0 + 50));
            Controls.Add(notice);
            BuildNotice(notice);
            notice.BringToFront();

            ui.Tick += (s, e) => Tick();
            ui.Start();
        }

        static T Put<T>(Control parent, T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            parent.Controls.Add(c);
            return c;
        }

        static TextLabel Caption(Control parent, string text, float x, float y, float w)
        {
            return Put(parent, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = text }, x, y, w, 18);
        }

        /// <summary>Opens a view (0 Build, 1 Pilot, 2 Fix, 3 Settings).</summary>
        public void Open(int view)
        {
            if (tabs.SelectedIndex != view) tabs.SelectedIndex = view;
            else ShowView(view);
            if (!cfg.NoticeOk) ShowNotice();
        }

        void ShowView(int v)
        {
            for (int i = 0; i < 4; i++) views[i].Visible = i == v;
            if (v == 3) LoadSettings();
            Refresh2();
        }

        /// <summary>Fix mode with a note already typed (from Step by step's "Ask AI").</summary>
        public void OpenFix(string note)
        {
            Open(2);
            if (!string.IsNullOrEmpty(note)) fix.SetRequest(note);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
            // keep this window out of the AI's screenshots if it overlaps the game (Windows 10 2004 and later)
            try { SetWindowDisplayAffinity(Handle, 0x11 /* WDA_EXCLUDEFROMCAPTURE */); } catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (pilotRun != null && !pilotRun.Finished) { Stop(); e.SuppressKeyPress = true; return; }
                Hide();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ui.Dispose(); tips.Dispose(); }
            base.Dispose(disposing);
        }

        void Stop() { var h = StopRequested; if (h != null) h(); }

        static string Money(double d) { return "$" + d.ToString(d < 0.1 && d > 0 ? "0.000" : "0.00", CultureInfo.InvariantCulture); }

        /// <summary>One line on which AI is in use, shown under the main buttons.</summary>
        string ProviderLine()
        {
            switch (cfg.Provider)
            {
                case AiConfig.ProviderLocal: return "AI: " + cfg.LocalModel + " on this PC (free, nothing leaves your PC)";
                case AiConfig.ProviderPaste: return "AI: copy and paste with any AI chat";
                case AiConfig.ProviderClaude: return "AI: " + cfg.ModelInfo.Name + " with your key  ·  this month " + Money(cfg.SpentThisMonth) + " of " + Money(cfg.MonthCap);
                default: return "AI is off (Settings)";
            }
        }

        // =====================================================================================
        // Roblox notice: shown once, before the first use
        // =====================================================================================

        void BuildNotice(Panel p)
        {
            Put(p, new TextLabel { TextFont = Theme.F(15f, true), Text = "Before you use AI with Roblox" }, 16, 8, W - 32, 28);
            Put(p, new TextLabel
            {
                TextFont = Theme.F(12.5f),
                Wrap = true,
                VAlign = StringAlignment.Near,
                Text = "Roblox's Community Standards forbid bots and automation that disrupt games or give an unfair advantage, "
                     + "and Roblox can suspend accounts at its own discretion. Letting an AI play is your choice and your risk.\n\n"
                     + "Good uses: chores in your own or private games, setting up a macro, getting back on track after a disconnect. "
                     + "Don't use it to cheat in games with other players.\n\n"
                     + "While the AI works it looks at screenshots of the game window only. With AI on this PC (the default), "
                     + "they never leave your PC and no account or key is needed. With copy and paste, you choose what to send to which chat. "
                     + "Only if you add your own Claude key are screenshots sent to Anthropic.\n\n"
                     + "Stop any AI run with Esc, the Stop button, your Start key, or by moving the mouse to the failsafe corner."
            }, 16, 44, W - 32, 400);
            var rules = Put(p, new TextLabel { TextFont = Theme.F(12f), IsLink = true, Color = Theme.Accent2, Text = "Read the Roblox Community Standards" }, 16, 452, 300, 24);
            rules.Pressed += (s, e) => OpenUrl("https://en.help.roblox.com/hc/en-us/articles/203313410-Roblox-Community-Standards");
            var later = Put(p, new PillButton { Text = "Not now", FontPx = 13f }, 16, H - Top0 + 50 - 64, 150, 48);
            later.Pressed += (s, e) => { notice.Visible = false; Hide(); };
            var ok = Put(p, new PillButton { Text = "I understand", Primary = true, FontPx = 14f }, 174, H - Top0 + 50 - 64, W - 190, 48);
            ok.Pressed += (s, e) => { cfg.NoticeOk = true; cfg.Save(); notice.Visible = false; tabs.Locked = false; Refresh2(); };
        }

        void ShowNotice()
        {
            notice.Visible = true;
            notice.BringToFront();
            tabs.Locked = true;
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        // =====================================================================================
        // Build and Fix: the AI writes (or repairs) a whole macro as text; you see it before anything changes
        // =====================================================================================

        class Writer
        {
            readonly AiForm f;
            readonly bool isFix;
            readonly AiBox request, script;
            readonly TextLabel explain, status, provider, scriptCaption;
            readonly ToggleSwitch tglShot, tglRun;
            readonly PillButton go, again, addEnd, replace, copyReq, copyShot, readAns;
            AiBuild result;
            volatile bool busy, cancel;
            enum State { Idle, Busy, Paste, Result }
            State state = State.Idle;

            public Writer(AiForm f, Panel p, bool isFix)
            {
                this.f = f;
                this.isFix = isFix;
                Caption(p, isFix ? "WHAT'S WRONG? (YOU CAN LEAVE THIS EMPTY)" : "WHAT SHOULD THE MACRO DO?", 16, 0, W - 32);
                request = Put(p, new AiBox(false, false), 16, 20, W - 32, 70);
                request.Placeholder = isFix ? "Like: it walks past the shop and gets stuck at the door"
                                            : "Like: walk to the shop, sell everything, walk back. Or: rebirth when the button shows up";
                tglShot = Put(p, new ToggleSwitch(), 16, 100, 44, 24);
                Put(p, new TextLabel { TextFont = Theme.F(12f), Text = "Look at the game window now" }, 68, 98, 210, 28);
                tglShot.Checked = true;
                if (isFix)
                {
                    tglRun = Put(p, new ToggleSwitch(), 284, 100, 44, 24);
                    Put(p, new TextLabel { TextFont = Theme.F(12f), Text = "Send what the last run did" }, 336, 98, 170, 28);
                    tglRun.Checked = true;
                }
                explain = Put(p, new TextLabel { TextFont = Theme.F(12.5f), Wrap = true, VAlign = StringAlignment.Near }, 16, 132, W - 32, 56);
                scriptCaption = Caption(p, isFix ? "THE FIXED MACRO (YOU CAN EDIT IT)" : "THE MACRO (YOU CAN EDIT IT)", 16, 192, W - 32);
                script = Put(p, new AiBox(true, true), 16, 212, W - 32, 236);
                status = Put(p, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 16, 454, W - 32, 34);

                float by = H - Top0 - 84;
                go = Put(p, new PillButton { Text = isFix ? "Fix this macro" : "Write the macro", Icon = "spark", Primary = true, FontPx = 14f }, 16, by, W - 32, 48);
                again = Put(p, new PillButton { Text = "Try again", Icon = "redo", FontPx = 13f }, 16, by, 128, 48);
                addEnd = Put(p, new PillButton { Text = "Add to end", Icon = "plus", FontPx = 13f }, 152, by, 150, 48);
                replace = Put(p, new PillButton { Text = isFix ? "Use the fix" : "Replace macro", Icon = "check", Primary = true, FontPx = 13.5f }, 310, by, W - 326, 48);
                copyReq = Put(p, new PillButton { Text = "1. Copy request", Icon = "share", FontPx = 13f }, 16, by, 156, 48);
                copyShot = Put(p, new PillButton { Text = "2. Copy picture", Icon = "image", FontPx = 13f }, 180, by, 156, 48);
                readAns = Put(p, new PillButton { Text = "3. Read answer", Icon = "check", Primary = true, FontPx = 13f }, 344, by, W - 360, 48);
                provider = Put(p, new TextLabel { TextFont = Theme.F(10.5f), Color = Theme.Faint, Align = StringAlignment.Center }, 16, by + 52, W - 32, 22);

                f.tips.SetToolTip(tglShot, "Sends a screenshot of the game window, so the AI can place clicks and cut pictures to wait for");
                if (tglRun != null) f.tips.SetToolTip(tglRun, "Sends how the last run ended and how long each step took");
                f.tips.SetToolTip(addEnd, "Adds these steps after the ones you have (Undo takes it back)");
                f.tips.SetToolTip(replace, "Puts these steps in place of the macro's steps (Undo takes it back)");
                f.tips.SetToolTip(copyReq, "Copies the request. Paste it into any AI chat, like claude.ai");
                f.tips.SetToolTip(copyShot, "Copies the game screenshot. Paste it into the same chat message");
                f.tips.SetToolTip(readAns, "Copy the chat's whole answer, then press this (or paste it in the box above)");

                go.Pressed += (s, e) => Start();
                again.Pressed += (s, e) => Again();
                addEnd.Pressed += (s, e) => Use(1);
                replace.Pressed += (s, e) => Use(0);
                copyReq.Pressed += (s, e) => CopyRequest();
                copyShot.Pressed += (s, e) => CopyShot();
                readAns.Pressed += (s, e) => ReadAnswer();
                script.Changed += () => { if (state == State.Result) Reparse(); };
                Show(State.Idle);
            }

            public void SetRequest(string text) { request.Text = text; }

            void Show(State s)
            {
                state = s;
                bool paste = s == State.Paste;
                go.Visible = s == State.Idle || s == State.Busy;
                go.Text = s == State.Busy ? "Stop" : isFix ? "Fix this macro" : "Write the macro";
                go.Icon = s == State.Busy ? "stop" : "spark";
                go.Primary = s != State.Busy;
                go.Danger = s == State.Busy;
                go.Invalidate();
                again.Visible = addEnd.Visible = replace.Visible = s == State.Result;
                addEnd.Visible = s == State.Result && !isFix;
                if (isFix && s == State.Result) { replace.Left = Theme.S(152); replace.Width = Theme.S(W - 168); }
                copyReq.Visible = copyShot.Visible = readAns.Visible = paste;
                copyShot.Locked = result == null || result.Shot == null;
                script.ReadOnly = s == State.Busy;
                request.ReadOnly = s == State.Busy;
                scriptCaption.Text = paste ? "PASTE THE CHAT'S ANSWER HERE (OR PRESS 3)" : isFix ? "THE FIXED MACRO (YOU CAN EDIT IT)" : "THE MACRO (YOU CAN EDIT IT)";
                scriptCaption.Invalidate();
                f.Refresh2();
            }

            public void Refresh()
            {
                provider.Text = f.ProviderLine();
                provider.Invalidate();
                bool off = f.cfg.Provider == AiConfig.ProviderOff;
                if (state == State.Idle)
                {
                    string problem = f.cfg.Problem;
                    go.Text = problem.Length > 0 ? "Set up AI first" : isFix ? "Fix this macro" : "Write the macro";
                    go.Icon = problem.Length > 0 ? "gear" : "spark";
                    go.Invalidate();
                    if (problem.Length > 0 && !busy) SetStatus(problem, Theme.Accent2);
                }
                bool locked = f.Busy != null && f.Busy();
                if (state == State.Result) { replace.Locked = locked || result == null || result.Steps == null; addEnd.Locked = replace.Locked; }
                if (off && state != State.Idle && state != State.Busy) Show(State.Idle);
            }

            void SetStatus(string text, Color c)
            {
                status.Text = text;
                status.Color = c;
                status.Invalidate();
            }

            void Start()
            {
                if (state == State.Busy) { cancel = true; return; }
                if (f.cfg.Problem.Length > 0) { f.tabs.SelectedIndex = 3; return; }
                if (!f.cfg.NoticeOk) { f.ShowNotice(); return; }
                string req = request.Text.Trim();
                if (!isFix && req.Length < 4) { SetStatus("Write what the macro should do first.", Theme.Danger1); request.Focus(); return; }
                string current = isFix ? (f.CurrentScript != null ? f.CurrentScript() : "") : null;
                if (isFix && string.IsNullOrWhiteSpace(current)) { SetStatus("This macro has no steps to fix yet. Use Build to write one.", Theme.Danger1); return; }
                string runInfo = isFix && tglRun.Checked && f.RunInfo != null ? f.RunInfo() : null;
                AiShot shot = null;
                if (tglShot.Checked && f.TakeShot != null)
                {
                    shot = f.TakeShot();
                    if (shot == null) SetStatus("The game window isn't open (Settings > Game window), so the AI works without a screenshot.", Theme.Accent2);
                }
                var names = f.PictureNames != null ? f.PictureNames().ToList() : new List<string>();
                string win = f.cfg.Window;
                if (result != null && result.Shot != null && result.Shot != shot) result.Shot.Dispose();
                result = null;
                explain.Text = "";
                explain.Invalidate();

                if (f.cfg.Provider == AiConfig.ProviderPaste)
                {
                    result = AiBuild.Ask(f.cfg, req, current, runInfo, shot, names, win, () => true);
                    script.Text = "";
                    Show(State.Paste);
                    CopyRequest();
                    return;
                }

                cancel = false;
                busy = true;
                Show(State.Busy);
                SetStatus(f.cfg.Provider == AiConfig.ProviderLocal ? "The AI on this PC is writing... (this can take a minute)" : "The AI is writing...", Theme.Accent2);
                var cfg = f.cfg;
                var t = new Thread(() =>
                {
                    AiBuild b = null;
                    try { b = AiBuild.Ask(cfg, req, current, runInfo, shot, names, win, () => !cancel); }
                    catch (Exception ex) { Log.Error(ex, "AI build"); }
                    try { f.BeginInvoke(new Action(() => Done(b))); } catch { }
                });
                t.IsBackground = true;
                t.Start();
            }

            void Done(AiBuild b)
            {
                busy = false;
                if (b == null) { Show(State.Idle); SetStatus("Something went wrong. Settings > Open logs has the details.", Theme.Danger1); return; }
                result = b;
                if (b.Error != null)
                {
                    Show(State.Idle);
                    SetStatus(cancel ? "Stopped." : b.Error, cancel ? Theme.Muted : Theme.Danger1);
                    return;
                }
                ShowResult();
            }

            void ShowResult()
            {
                explain.Text = result.Explain;
                explain.Invalidate();
                script.Text = result.Script;
                Show(State.Result);
                if (result.Pictures.Count > 0) { var h = f.PicturesChanged; if (h != null) h(); }
                Report();
            }

            void Report()
            {
                string cost = result.Cost > 0 ? "  ·  cost " + Money(result.Cost) : "";
                string pics = result.Pictures.Count > 0 ? "  ·  new pictures: " + string.Join(", ", result.Pictures) : "";
                if (result.Steps != null) SetStatus(result.Steps.Count + (result.Steps.Count == 1 ? " step" : " steps") + ". Nothing changes until you press " + (isFix ? "Use the fix" : "Replace or Add") + "." + cost + pics, Theme.Muted);
                else SetStatus("Line " + result.ParseLine + ": " + result.ParseError + ". Fix it above, or press Try again." + cost, Theme.Danger1);
                f.Refresh2();
            }

            void Reparse()
            {
                if (result == null) return;
                result.Script = script.Text;
                result.Parse();
                Report();
            }

            void Again()
            {
                if (result == null) { Show(State.Idle); return; }
                if (f.cfg.Problem.Length > 0) { f.tabs.SelectedIndex = 3; return; }
                string note = result.Steps == null
                    ? "That macro has a mistake on line " + result.ParseLine + ": " + result.ParseError + ". Send the whole macro again, fixed."
                    : "Write it again, differently. Keep the same goal.";
                if (f.cfg.Provider == AiConfig.ProviderPaste)
                {
                    CopyText(note);
                    script.Text = "";
                    Show(State.Paste);
                    SetStatus("Copied a short note. Paste it into the same chat, then copy its answer and press 3.", Theme.Accent2);
                    return;
                }
                var b = result;
                cancel = false;
                busy = true;
                Show(State.Busy);
                SetStatus("The AI is trying again...", Theme.Accent2);
                var cfg = f.cfg;
                var t = new Thread(() =>
                {
                    try { b.Again(cfg, note, () => !cancel); }
                    catch (Exception ex) { Log.Error(ex, "AI build again"); b.Error = "Something went wrong."; }
                    try { f.BeginInvoke(new Action(() => Done(b))); } catch { }
                });
                t.IsBackground = true;
                t.Start();
            }

            void Use(int how)
            {
                if (result == null) return;
                Reparse();
                if (result.Steps == null) return;
                var h = f.ApplyRequested;
                if (h != null) h(result.Steps.Select(s => s.Clone()).ToList(), how, isFix ? "the AI's fix" : "the AI's macro");
            }

            // ---- copy and paste with any AI chat

            void CopyRequest()
            {
                if (result == null) return;
                CopyText(result.PasteText());
                SetStatus("Request copied. Paste it into any AI chat (like claude.ai)" + (result.Shot != null ? ", then press 2 and paste the picture in the same message" : "")
                        + ". Copy the chat's whole answer and press 3.", Theme.Accent2);
            }

            void CopyShot()
            {
                if (result == null || result.Shot == null) return;
                try { Clipboard.SetImage(result.Shot.Small); SetStatus("Picture copied. Paste it into the same chat message, send it, then copy the answer and press 3.", Theme.Accent2); }
                catch { SetStatus("Couldn't copy the picture. Try again.", Theme.Danger1); }
            }

            void ReadAnswer()
            {
                if (result == null) return;
                string text = script.Text.Trim();
                if (text.Length == 0) { try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { } }
                if (text.Trim().Length == 0) { SetStatus("Copy the chat's answer first (or paste it in the box above).", Theme.Danger1); return; }
                result.Pasted(text);
                if (result.Error != null) { SetStatus(result.Error + " Copy the whole answer, including the code block.", Theme.Danger1); return; }
                ShowResult();
            }

            void CopyText(string t)
            {
                try { Clipboard.SetText(t); }
                catch { SetStatus("Couldn't use the clipboard. Try again.", Theme.Danger1); }
            }
        }

        // =====================================================================================
        // Pilot: the AI plays live; afterwards what it did can be saved as a macro
        // =====================================================================================

        AiBox goal;
        AiView view;
        TextLabel say, meter, pilotProvider, pilotNote;
        AiBox log;
        PillButton pilotGo, allow, skip, stopBig, discard, saveAdd, saveNew;
        ToggleSwitch tglJoin, tglChecks, tglRescue;
        TextLabel lblJoin, lblChecks, lblRescue;
        AiRun pilotRun;
        int logShown;
        bool saved;

        void BuildPilot(Panel p)
        {
            Caption(p, "WHERE SHOULD IT GO, OR WHAT SHOULD IT DO?", 16, 0, W - 32);
            goal = Put(p, new AiBox(false, false), 16, 20, W - 32, 52);
            goal.Placeholder = "Like: walk to the shop with the red roof. Or: open the map and teleport to Spawn";
            view = Put(p, new AiView(), 16, 80, W - 32, 250);
            say = Put(p, new TextLabel { TextFont = Theme.F(12.5f), Wrap = true, VAlign = StringAlignment.Near }, 16, 336, W - 32, 38);
            meter = Put(p, new TextLabel { TextFont = Theme.F(11.5f, true), Color = Theme.Muted }, 16, 376, W - 32, 20);
            log = Put(p, new AiBox(true, true) { ReadOnly = true }, 16, 400, W - 32, 92);
            pilotNote = Put(p, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 16, 400, W - 32, 92);
            pilotNote.Text = "The AI only sees the game window and only presses the keys you allow (Settings > Safety). "
                           + "Press Esc, Stop or your Start key to stop it. Keep this window and the game window side by side.";

            // after a run: how to save it
            tglJoin = Put(p, new ToggleSwitch(), 16, 402, 44, 24);
            lblJoin = Put(p, new TextLabel { TextFont = Theme.F(12f), Text = "Join repeated key holds into one" }, 68, 400, W - 84, 28);
            tglChecks = Put(p, new ToggleSwitch(), 16, 434, 44, 24);
            lblChecks = Put(p, new TextLabel { TextFont = Theme.F(12f), Text = "Keep checkpoints (wait for each landmark picture)" }, 68, 432, W - 84, 28);
            tglRescue = Put(p, new ToggleSwitch(), 16, 466, 44, 24);
            lblRescue = Put(p, new TextLabel { TextFont = Theme.F(12f), Text = "AI rescue: if a checkpoint doesn't show up, the AI gets back on track" }, 68, 464, W - 84, 28);
            tglJoin.Checked = true;
            tglChecks.Checked = true;
            tips.SetToolTip(tglRescue, "When a Wait for picture step in this macro runs out of time, the AI takes over briefly to bring the picture back (needs AI on this PC or your key)");

            float by = H - Top0 - 84;
            pilotGo = Put(p, new PillButton { Text = "Start the pilot", Icon = "route", Primary = true, FontPx = 14f }, 16, by, W - 32, 48);
            stopBig = Put(p, new PillButton { Text = "Stop  (Esc)", Icon = "stop", Danger = true, FontPx = 15f }, 16, by, W - 32, 48);
            allow = Put(p, new PillButton { Text = "Allow", Icon = "check", Primary = true, FontPx = 14f }, 16, by, 220, 48);
            skip = Put(p, new PillButton { Text = "Skip", FontPx = 13f }, 244, by, 110, 48);
            discard = Put(p, new PillButton { Text = "Discard", Icon = "trash", FontPx = 13f }, 16, by, 120, 48);
            saveAdd = Put(p, new PillButton { Text = "Add to this macro", Icon = "plus", FontPx = 13f }, 144, by, 170, 48);
            saveNew = Put(p, new PillButton { Text = "Save as new macro", Icon = "save", Primary = true, FontPx = 13.5f }, 322, by, W - 338, 48);
            pilotProvider = Put(p, new TextLabel { TextFont = Theme.F(10.5f), Color = Theme.Faint, Align = StringAlignment.Center }, 16, by + 52, W - 32, 22);
            // while the AI asks before each action, Stop shares the row with Allow and Skip
            pilotGo.Pressed += (s, e) => StartPilot();
            stopBig.Pressed += (s, e) => Stop();
            // answering hands the game back the focus, or "only while the game is in front" would pause the AI
            allow.Pressed += (s, e) => { var r = pilotRun; if (r != null) { r.Answer(1); BackToGame(r); } };
            skip.Pressed += (s, e) => { var r = pilotRun; if (r != null) { r.Answer(2); BackToGame(r); } };
            discard.Pressed += (s, e) => ResetPilot();
            saveAdd.Pressed += (s, e) => SavePilot(1);
            saveNew.Pressed += (s, e) => SavePilot(2);
            tips.SetToolTip(saveNew, "Saves what the AI did as a new macro, so you can replay it without the AI");
            tips.SetToolTip(saveAdd, "Adds what the AI did after the steps of the macro you have open");
            ResetPilot();
        }

        void StartPilot()
        {
            if (cfg.Problem.Length > 0) { tabs.SelectedIndex = 3; return; }
            if (!cfg.NoticeOk) { ShowNotice(); return; }
            if (!cfg.CanPlay) { say.Text = "Pilot needs a live AI: AI on this PC, or your own key (Settings). Copy and paste can only Build and Fix."; say.Color = Theme.Danger1; say.Invalidate(); return; }
            string g = goal.Text.Trim();
            if (g.Length < 4) { say.Text = "Write the goal first."; say.Color = Theme.Danger1; say.Invalidate(); goal.Focus(); return; }
            if (Busy != null && Busy()) { say.Text = "Stop the run first."; say.Color = Theme.Danger1; say.Invalidate(); return; }
            var run = new AiRun
            {
                Goal = g,
                Cfg = cfg,
                MaxActions = cfg.MaxActions,
                MaxMs = cfg.MaxSec * 1000,
                MaxCost = cfg.MaxRunCost,
                AskEach = cfg.AskEach,
                UseMouse = cfg.UseMouse,
                AllowType = cfg.AllowType,
                KeepLogs = cfg.KeepLogs,
                IsLocal = cfg.Provider != AiConfig.ProviderClaude,
                Allowed = cfg.AllowedVks()
            };
            saved = false;
            logShown = 0;
            log.Text = "";
            say.Color = Theme.Text;
            say.Text = "Starting...";
            say.Invalidate();
            pilotRun = run;
            var h = PilotRequested;
            if (h != null) h(run);   // the main window finds the game and starts the engine (or says why not)
            if (run.Hwnd == IntPtr.Zero && !run.Finished) { pilotRun = null; say.Text = run.EndText.Length > 0 ? run.EndText : "The game window isn't open."; say.Color = Theme.Danger1; say.Invalidate(); }
            Refresh2();
        }

        static void BackToGame(AiRun r)
        {
            try { if (r.Hwnd != IntPtr.Zero) Native.SetForegroundWindow(r.Hwnd); } catch { }
        }

        void ResetPilot()
        {
            pilotRun = null;
            saved = false;
            view.Set(null, new Point(-1, -1));
            say.Text = "";
            say.Color = Theme.Text;
            say.Invalidate();
            meter.Text = "";
            meter.Invalidate();
            log.Text = "";
            Refresh2();
        }

        /// <summary>The AI's recorded actions as a macro: the game window first, then the steps, tidied.</summary>
        List<MacroStep> PilotSteps(AiRun run)
        {
            var list = new List<MacroStep>
            {
                new MacroStep { Kind = StepKind.WaitWindow, Text = cfg.Window, Button = 1, Ms = 10000, Note = "Game" }
            };
            List<MacroStep> rec;
            lock (run.Sync) rec = run.Recorded.Select(s => s.Clone()).ToList();
            foreach (var st in rec)
            {
                if (st.Kind == StepKind.WaitImage && !tglChecks.Checked) continue;
                var last = list[list.Count - 1];
                if (tglJoin.Checked && st.Kind == StepKind.Hold && last.Kind == StepKind.Hold && last.Vk == st.Vk) { last.Ms = Math.Min(60000, last.Ms + st.Ms); continue; }
                if (st.Kind == StepKind.Wait && last.Kind == StepKind.Wait) { last.Ms = Math.Min(60000, last.Ms + st.Ms); continue; }
                list.Add(st);
            }
            while (list.Count > 1 && list[list.Count - 1].Kind == StepKind.Wait) list.RemoveAt(list.Count - 1);
            return list;
        }

        void SavePilot(int how)
        {
            var run = pilotRun;
            if (run == null || !run.Finished) return;
            var steps = PilotSteps(run);
            if (steps.Count <= 1) { say.Text = "The AI didn't do anything to save."; say.Color = Theme.Danger1; say.Invalidate(); return; }
            var h = ApplyRequested;
            if (h != null) h(steps, how, how == 2 ? AiPictures.CleanName(run.Goal) : "the AI's run");
            saved = true;
            if (tglRescue.Checked) { var r = RescueChanged; if (r != null) r(true); }
            Refresh2();
        }

        // =====================================================================================
        // Settings: which AI, limits, safety
        // =====================================================================================

        Segmented setTabs, segProvider, segModel;
        readonly List<Control>[] setPages = { new List<Control>(), new List<Control>(), new List<Control>() };
        readonly List<Control> grpLocal = new List<Control>(), grpPaste = new List<Control>(), grpClaude = new List<Control>(), grpOff = new List<Control>();
        InputBox keyBox, urlBox, modelBox, keysBox, winBox;
        TextLabel keyState, modelNote, spent, localState;
        PillButton keySave, keyRemove, localTest;
        Stepper stActions, stSec, stCost, stCap;
        ToggleSwitch tAsk, tFront, tMouse, tType, tLogs;
        bool loading;
        static readonly int[] ProviderOrder = { AiConfig.ProviderLocal, AiConfig.ProviderPaste, AiConfig.ProviderClaude, AiConfig.ProviderOff };

        T SP<T>(Panel p, int page, T c, float x, float y, float w, float h, List<Control> grp = null) where T : Control
        {
            Put(p, c, x, y, w, h);
            setPages[page].Add(c);
            if (grp != null) grp.Add(c);
            return c;
        }

        void BuildSettings(Panel p)
        {
            setTabs = Put(p, new Segmented("Which AI", "Limits", "Safety") { FontPx = 12.5f }, 16, 0, W - 32, 34);
            setTabs.Changed += (s, e) => ShowSettingsPage();

            // ---- page 0: which AI
            SP(p, 0, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "HOW THE AI RUNS" }, 16, 46, W - 32, 18);
            segProvider = SP(p, 0, new Segmented("On this PC", "Copy & paste", "Claude key", "Off")
            {
                FontPx = 12.5f,
                Tooltips = new[]
                {
                    "Free. A local AI (Ollama) runs on your PC. No account, no key, nothing leaves your PC",
                    "No AI in the app: Build and Fix copy a request for any AI chat, and read the answer back",
                    "Optional: your own Claude API key. Strongest, paid per use",
                    "No AI at all"
                }
            }, 16, 66, W - 32, 40);
            segProvider.Changed += (s, e) => { if (loading) return; cfg.Provider = ProviderOrder[segProvider.SelectedIndex]; cfg.Save(); ShowSettingsPage(); Refresh2(); };

            // on this PC
            SP(p, 0, new TextLabel { TextFont = Theme.F(12f), Wrap = true, VAlign = StringAlignment.Near, Color = Theme.Muted,
                Text = "Install Ollama (ollama.com), then run: ollama pull qwen3-vl:8b\nIt needs a good graphics card. Local AI is free but much weaker than big online AIs at playing games: expect Build and Fix to work better than Pilot." },
                16, 116, W - 32, 76, grpLocal);
            SP(p, 0, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "OLLAMA ADDRESS" }, 16, 198, 230, 18, grpLocal);
            urlBox = SP(p, 0, new InputBox { Placeholder = "http://localhost:11434" }, 16, 218, 236, 38, grpLocal);
            SP(p, 0, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "MODEL (MUST SEE PICTURES)" }, 264, 198, 240, 18, grpLocal);
            modelBox = SP(p, 0, new InputBox { Placeholder = "qwen3-vl:8b" }, 264, 218, W - 280, 38, grpLocal);
            localTest = SP(p, 0, new PillButton { Text = "Test", Icon = "check", FontPx = 13f }, 16, 266, 120, 40, grpLocal);
            localState = SP(p, 0, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true }, 144, 266, W - 160, 40, grpLocal);
            var getOllama = SP(p, 0, new TextLabel { TextFont = Theme.F(12f), IsLink = true, Color = Theme.Accent2, Text = "Get Ollama" }, 16, 314, 120, 24, grpLocal);
            getOllama.Pressed += (s, e) => OpenUrl("https://ollama.com/download");
            urlBox.Box.TextChanged += (s, e) => { if (!loading) { cfg.LocalUrl = urlBox.Box.Text.Trim(); cfg.Save(); } };
            modelBox.Box.TextChanged += (s, e) => { if (!loading) { cfg.LocalModel = modelBox.Box.Text.Trim(); cfg.Save(); Refresh2(); } };
            localTest.Pressed += (s, e) => TestLocal();

            // copy and paste
            SP(p, 0, new TextLabel { TextFont = Theme.F(12f), Wrap = true, VAlign = StringAlignment.Near, Color = Theme.Muted,
                Text = "Build and Fix copy a request (and a screenshot) for you to paste into any AI chat you like, such as claude.ai in your browser. "
                     + "Copy the chat's answer back and press Read answer. No key, nothing is sent by the app.\n\n"
                     + "Pilot and AI rescue play live, so they need AI on this PC (or a key)." },
                16, 116, W - 32, 130, grpPaste);

            // Claude key (optional)
            SP(p, 0, new TextLabel { TextFont = Theme.F(12f), Wrap = true, VAlign = StringAlignment.Near, Color = Theme.Muted,
                Text = "Optional. Only if you want to use your own Claude API key (console.anthropic.com, paid per use). It's encrypted for your Windows account and never goes in macros, sessions, share codes or logs." },
                16, 116, W - 32, 58, grpClaude);
            keyBox = SP(p, 0, new InputBox { Placeholder = "Paste a key (sk-ant-...)" }, 16, 180, 330, 38, grpClaude);
            keyBox.Box.UseSystemPasswordChar = true;
            keySave = SP(p, 0, new PillButton { Text = "Save key", Primary = true, FontPx = 13f }, 354, 180, W - 370, 38, grpClaude);
            keyState = SP(p, 0, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted }, 16, 222, 360, 28, grpClaude);
            keyRemove = SP(p, 0, new PillButton { Text = "Remove", Icon = "trash", FontPx = 12f }, W - 16 - 110, 222, 110, 30, grpClaude);
            SP(p, 0, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "MODEL" }, 16, 260, 100, 18, grpClaude);
            segModel = SP(p, 0, new Segmented(AiModels.All.Select(m => m.Name).ToArray()) { FontPx = 12.5f }, 16, 280, W - 32, 38, grpClaude);
            modelNote = SP(p, 0, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 16, 324, W - 32, 40, grpClaude);
            spent = SP(p, 0, new TextLabel { TextFont = Theme.F(11.5f, true), Color = Theme.Muted }, 16, 368, W - 32, 22, grpClaude);
            keySave.Pressed += (s, e) => SaveKey();
            keyBox.Submit += (s, e) => SaveKey();
            keyRemove.Pressed += (s, e) => { cfg.SetKey(""); LoadSettings(); Refresh2(); };
            segModel.Changed += (s, e) => { if (loading) return; cfg.Model = segModel.SelectedIndex; cfg.Save(); LoadSettings(); Refresh2(); };

            SP(p, 0, new TextLabel { TextFont = Theme.F(12f), Wrap = true, VAlign = StringAlignment.Near, Color = Theme.Muted, Text = "AI is off. Nothing is sent anywhere, and the AI buttons do nothing." },
                16, 116, W - 32, 40, grpOff);

            // ---- page 1: limits
            float y = 50;
            stActions = LimitRow(p, ref y, "Most actions in a run", "The AI stops after this many actions", 5, 500, 0);
            stSec = LimitRow(p, ref y, "Longest run (seconds)", "The AI stops after this long", 20, 1800, 0);
            stCost = LimitRow(p, ref y, "Most cost per run ($)", "Only with your own Claude key", 0.05, 10, 2);
            stCap = LimitRow(p, ref y, "Monthly cap ($)", "Only with your own Claude key. AI stops for the month when it's reached", 0, 200, 2);
            stActions.ValueChanged += (s, e) => { if (!loading) { cfg.MaxActions = (int)stActions.Value; cfg.Save(); } };
            stSec.ValueChanged += (s, e) => { if (!loading) { cfg.MaxSec = (int)stSec.Value; cfg.Save(); } };
            stCost.ValueChanged += (s, e) => { if (!loading) { cfg.MaxRunCost = stCost.Value; cfg.Save(); } };
            stCap.ValueChanged += (s, e) => { if (!loading) { cfg.MonthCap = stCap.Value; cfg.Save(); Refresh2(); } };
            stCost.StepFn = v => 0.05;
            stCap.StepFn = v => 1;
            stSec.StepFn = v => 10;
            stActions.StepFn = v => 5;
            SP(p, 1, new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near,
                Text = "The AI also stops when the screen doesn't change after 3 tries in a row (it's stuck), and AI rescue runs at most 5 times per run." },
                16, y + 6, W - 32, 44);

            // ---- page 2: safety
            y = 46;
            tAsk = SafetyRow(p, ref y, "Ask before each action", "You press Allow or Skip for every key and click");
            tFront = SafetyRow(p, ref y, "Only while the game is in front", "The AI pauses when you switch to another window");
            tMouse = SafetyRow(p, ref y, "Let the AI use the mouse", "Clicks, drags and scrolling, inside the game window");
            tType = SafetyRow(p, ref y, "Let the AI type text", "Off keeps it out of the chat");
            tLogs = SafetyRow(p, ref y, "Keep run logs on this PC", "Screenshots and steps of the last 30 runs, in your data folder");
            tAsk.Changed += (s, e) => { if (!loading) { cfg.AskEach = tAsk.Checked; cfg.Save(); } };
            tFront.Changed += (s, e) => { if (!loading) { cfg.OnlyFront = tFront.Checked; cfg.Save(); } };
            tMouse.Changed += (s, e) => { if (!loading) { cfg.UseMouse = tMouse.Checked; cfg.Save(); } };
            tType.Changed += (s, e) => { if (!loading) { cfg.AllowType = tType.Checked; cfg.Save(); } };
            tLogs.Changed += (s, e) => { if (!loading) { cfg.KeepLogs = tLogs.Checked; cfg.Save(); } };
            SP(p, 2, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "KEYS THE AI MAY PRESS" }, 16, y, 300, 18);
            keysBox = SP(p, 2, new InputBox { Placeholder = "W A S D Space E" }, 16, y + 20, W - 32, 36);
            keysBox.Box.TextChanged += (s, e) => { if (!loading) { cfg.Keys = keysBox.Box.Text; cfg.Save(); } };
            y += 64;
            SP(p, 2, new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "GAME WINDOW (A TITLE OR PROGRAM NAME)" }, 16, y, 330, 18);
            winBox = SP(p, 2, new InputBox { Placeholder = "Roblox" }, 16, y + 20, 236, 36);
            winBox.Box.TextChanged += (s, e) => { if (!loading) { cfg.Window = winBox.Box.Text.Trim(); cfg.Save(); } };
            var logsBtn = SP(p, 2, new PillButton { Text = "Open run logs", Icon = "folder", FontPx = 12.5f }, 264, y + 20, 140, 36);
            logsBtn.Pressed += (s, e) => { try { System.IO.Directory.CreateDirectory(AiConfig.LogDir); Process.Start(AiConfig.LogDir); } catch { } };
            var again = SP(p, 2, new PillButton { Text = "Roblox notice", FontPx = 12.5f }, 412, y + 20, W - 428, 36);
            again.Pressed += (s, e) => ShowNotice();
            tips.SetToolTip(keysBox, "Space-separated key names. Win, Alt, Esc, Tab and Print Screen are never allowed, nor your " + AppInfo.Name + " hotkeys");
        }

        Stepper LimitRow(Panel p, ref float y, string title, string sub, double min, double max, int decimals)
        {
            SP(p, 1, new InfoLabel { Title = title, Sub = sub }, 16, y, 300, 44);
            var st = SP(p, 1, new Stepper { Decimals = decimals }, 324, y + 4, W - 340, 36);
            st.SetRange(min, max);
            y += 56;
            return st;
        }

        ToggleSwitch SafetyRow(Panel p, ref float y, string title, string sub)
        {
            var lbl = SP(p, 2, new InfoLabel { Title = title, Sub = sub, Tappable = true }, 16, y, W - 92, 44);
            var t = SP(p, 2, new ToggleSwitch(), W - 16 - 44, y + 10, 44, 24);
            lbl.Pressed += (s, e) => t.Checked = !t.Checked;   // the whole row flips it (a bigger target)
            y += 50;
            return t;
        }

        void ShowSettingsPage()
        {
            int pg = setTabs.SelectedIndex;
            for (int i = 0; i < 3; i++) foreach (var c in setPages[i]) c.Visible = i == pg;
            if (pg == 0)
            {
                foreach (var c in grpLocal) c.Visible = cfg.Provider == AiConfig.ProviderLocal;
                foreach (var c in grpPaste) c.Visible = cfg.Provider == AiConfig.ProviderPaste;
                foreach (var c in grpClaude) c.Visible = cfg.Provider == AiConfig.ProviderClaude;
                foreach (var c in grpOff) c.Visible = cfg.Provider == AiConfig.ProviderOff;
                keyRemove.Visible = cfg.Provider == AiConfig.ProviderClaude && cfg.HasKey;
            }
        }

        void LoadSettings()
        {
            loading = true;
            try
            {
                segProvider.SelectedIndex = Math.Max(0, Array.IndexOf(ProviderOrder, cfg.Provider));
                segModel.SelectedIndex = cfg.Model;
                if (urlBox.Box.Text != cfg.LocalUrl) urlBox.Box.Text = cfg.LocalUrl;
                if (modelBox.Box.Text != cfg.LocalModel) modelBox.Box.Text = cfg.LocalModel;
                keyState.Text = cfg.HasKey ? "Saved: " + cfg.KeyHint : "No key saved";
                keyState.Invalidate();
                var m = cfg.ModelInfo;
                modelNote.Text = m.Name + ": " + Money(m.In) + " in, " + Money(m.Out) + " out per million tokens (" + m.Short + ")." + (cfg.Model == 1 ? " Recommended." : "") + " A Pilot run costs about $0.05 to $0.30 with Sonnet.";
                modelNote.Invalidate();
                spent.Text = "Spent this month: " + Money(cfg.SpentThisMonth) + " of " + Money(cfg.MonthCap);
                spent.Invalidate();
                stActions.Value = cfg.MaxActions;
                stSec.Value = cfg.MaxSec;
                stCost.Value = cfg.MaxRunCost;
                stCap.Value = cfg.MonthCap;
                tAsk.Checked = cfg.AskEach;
                tFront.Checked = cfg.OnlyFront;
                tMouse.Checked = cfg.UseMouse;
                tType.Checked = cfg.AllowType;
                tLogs.Checked = cfg.KeepLogs;
                if (keysBox.Box.Text != cfg.Keys) keysBox.Box.Text = cfg.Keys;
                if (winBox.Box.Text != cfg.Window) winBox.Box.Text = cfg.Window;
            }
            finally { loading = false; }
            ShowSettingsPage();
        }

        void SaveKey()
        {
            string k = keyBox.Box.Text.Trim();
            if (k.Length == 0) { keyState.Text = "Paste a key first"; keyState.Color = Theme.Danger1; keyState.Invalidate(); return; }
            bool ok = cfg.SetKey(k);
            keyBox.Box.Text = "";
            LoadSettings();
            keyState.Color = ok ? Theme.Muted : Theme.Danger1;
            if (!ok) keyState.Text = "Windows couldn't encrypt it, so it wasn't saved";
            keyState.Invalidate();
            Refresh2();
        }

        void TestLocal()
        {
            localState.Text = "Asking the local AI...";
            localState.Color = Theme.Accent2;
            localState.Invalidate();
            localTest.Locked = true;
            var c = new OllamaClient(cfg.LocalUrl, cfg.LocalModel);
            var t = new Thread(() =>
            {
                string msg;
                bool ok;
                try
                {
                    var chat = new AiChat { System = "Answer in one short sentence.", MaxTokens = 200 };
                    chat.User(AiChat.Text("Say hello."));
                    var r = c.Send(chat, () => true);
                    ok = r.Error == null;
                    msg = ok ? "It works. The AI said: " + (r.Text.Length > 60 ? r.Text.Substring(0, 60) + "..." : r.Text) : r.Error;
                }
                catch (Exception ex) { ok = false; msg = ex.Message; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        localTest.Locked = false;
                        localState.Text = msg;
                        localState.Color = ok ? Theme.Good : Theme.Danger1;
                        localState.Invalidate();
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // =====================================================================================
        // Live updates
        // =====================================================================================

        /// <summary>Shows and hides the buttons for the current state.</summary>
        void Refresh2()
        {
            if (build == null || fix == null || pilotGo == null) return;
            build.Refresh();
            fix.Refresh();
            var run = pilotRun;
            bool live = run != null && !run.Finished;
            bool done = run != null && run.Finished;
            string pending = null;
            if (live) lock (run.Sync) pending = run.Pending;
            pilotGo.Visible = run == null;
            stopBig.Visible = live;
            allow.Visible = skip.Visible = live && pending != null;
            if (live && pending != null) { stopBig.Left = Theme.S(362); stopBig.Width = Theme.S(W - 378); }
            else { stopBig.Left = Theme.S(16); stopBig.Width = Theme.S(W - 32); }
            int recCount = 0;
            if (done) lock (run.Sync) recCount = run.Recorded.Count;
            bool canSave = done && !saved && recCount > 0;
            discard.Visible = saveAdd.Visible = saveNew.Visible = done;
            saveAdd.Locked = saveNew.Locked = !canSave || (Busy != null && Busy());
            foreach (Control c in new Control[] { tglJoin, lblJoin, tglChecks, lblChecks, tglRescue, lblRescue }) c.Visible = done;
            log.Visible = live;
            pilotNote.Visible = run == null;
            goal.ReadOnly = live;
            string problem = cfg.Problem;
            pilotGo.Text = problem.Length > 0 ? "Set up AI first" : "Start the pilot";
            pilotGo.Icon = problem.Length > 0 ? "gear" : "route";
            pilotGo.Invalidate();
            pilotProvider.Text = ProviderLine();
            pilotProvider.Invalidate();
            if (run == null && problem.Length == 0 && !cfg.CanPlay && cfg.Provider != AiConfig.ProviderOff)
            {
                say.Text = "Pilot needs a live AI: AI on this PC, or your own key (Settings). Copy and paste can only Build and Fix.";
                say.Color = Theme.Accent2;
                say.Invalidate();
            }
        }

        void Tick()
        {
            if (!Visible) return;
            var run = pilotRun;
            if (run != null)
            {
                Bitmap v; Point mk; string s, pend; int actions; double cost; List<string> lines;
                lock (run.Sync)
                {
                    v = run.View;
                    mk = run.Marker;
                    s = run.Say;
                    pend = run.Pending;
                    actions = run.Actions;
                    cost = run.Cost;
                    lines = run.Lines.Count > logShown ? run.Lines.Skip(logShown).ToList() : null;
                    if (lines != null) logShown = run.Lines.Count;
                    if (v != null && view.Shown != v) view.Set((Bitmap)v.Clone(), mk);
                    else if (view.MarkerAt != mk) view.SetMarker(mk);
                }
                if (lines != null) log.AppendLines(lines);
                int ms = run.Finished ? 0 : Environment.TickCount - run.StartTick;
                string text = run.Finished ? (run.Success ? "Done: " : "Ended: ") + run.EndText : pend != null ? "Wants to: " + pend : s;
                if (say.Text != text) { say.Text = text; say.Color = run.Finished ? (run.Success ? Theme.Good : Theme.Danger1) : pend != null ? Theme.Accent2 : Theme.Text; say.Invalidate(); }
                string m = "Actions " + actions + " of " + run.MaxActions
                         + (run.Finished ? "" : "  ·  " + Clock(ms) + " of " + Clock(run.MaxMs))
                         + (run.IsLocal ? "" : "  ·  " + Money(cost) + " of " + Money(run.MaxCost));
                if (run.Finished) { int k; lock (run.Sync) k = run.NewPictures.Count; if (k > 0) m += "  ·  " + k + (k == 1 ? " checkpoint" : " checkpoints"); }
                if (meter.Text != m) { meter.Text = m; meter.Invalidate(); }
                bool wasLive = stopBig.Visible;
                bool pendVis = allow.Visible;
                if (wasLive == run.Finished || pendVis != (pend != null && !run.Finished))
                {
                    if (run.Finished) { int k; lock (run.Sync) k = run.NewPictures.Count; if (k > 0) { var h = PicturesChanged; if (h != null) h(); } }
                    Refresh2();
                }
            }
        }

        static string Clock(int ms) { var t = TimeSpan.FromMilliseconds(Math.Max(0, ms)); return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        /// <summary>The main window's run ended (the engine stopped).</summary>
        public void RunEnded()
        {
            var run = pilotRun;
            if (run != null && !run.Finished) { run.Finished = true; if (run.EndText.Length == 0) run.EndText = "stopped"; }
            Refresh2();
        }

        public bool PilotLive { get { var r = pilotRun; return r != null && !r.Finished; } }
    }

    /// <summary>A text box on a rounded card (the box itself is plain, so it works the same everywhere).</summary>
    class AiBox : Control
    {
        readonly TextBox tb;
        string placeholder = "";
        public event Action Changed;

        public AiBox(bool mono, bool scroll)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            tb = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                WordWrap = !mono,
                ScrollBars = scroll ? (mono ? ScrollBars.Both : ScrollBars.Vertical) : ScrollBars.None,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.F(13f)
            };
            if (mono)
            {
                tb.Font = new Font(FontFamily.GenericMonospace, Theme.SF(12.5f), FontStyle.Regular, GraphicsUnit.Pixel);
                try { tb.Font = new Font("Consolas", Theme.SF(12.5f), FontStyle.Regular, GraphicsUnit.Pixel); } catch { }
            }
            tb.TextChanged += (s, e) => { var h = Changed; if (h != null) h(); };
            Controls.Add(tb);
        }

        public override string Text { get { return tb.Text; } set { tb.Text = (value ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"); } }
        public bool ReadOnly { get { return tb.ReadOnly; } set { tb.ReadOnly = value; tb.BackColor = Theme.Card; } }
        public string Placeholder
        {
            get { return placeholder; }
            set { placeholder = value ?? ""; if (tb.IsHandleCreated) Native.SetCueBanner(tb.Handle, placeholder); }
        }
        public new void Focus() { tb.Focus(); }

        public void AppendLines(IEnumerable<string> lines)
        {
            foreach (var l in lines) tb.AppendText((tb.TextLength > 0 ? "\r\n" : "") + l);
            tb.SelectionStart = tb.TextLength;
            tb.ScrollToCaret();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (placeholder.Length > 0) { try { Native.SetCueBanner(tb.Handle, placeholder); } catch { } }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int p = Theme.S(8);
            tb.Bounds = new Rectangle(p, p, Math.Max(10, Width - 2 * p), Math.Max(10, Height - 2 * p));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, ClientRectangle);
            using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.SF(8)))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                using (var pen = new Pen(tb.Focused ? Theme.Accent2 : Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>What the AI saw last, with a mark where it aimed.</summary>
    class AiView : Control
    {
        Bitmap bmp;
        Point marker = new Point(-1, -1);
        public Bitmap Shown { get; private set; }
        public Point MarkerAt { get { return marker; } }

        public AiView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>Takes ownership of <paramref name="b"/>.</summary>
        public void Set(Bitmap b, Point mk)
        {
            if (bmp != null) bmp.Dispose();
            bmp = b;
            Shown = b == null ? null : b;
            marker = mk;
            Invalidate();
        }

        public void SetMarker(Point mk) { marker = mk; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                if (bmp == null)
                {
                    Glyphs.Draw(g, "spark", Width / 2f, Height / 2f - Theme.SF(18), Theme.SF(30), Theme.Faint);
                    Theme.DrawText(g, "What the AI sees shows here", Theme.F(12f), Theme.Muted,
                        new RectangleF(0, Height / 2f + Theme.SF(4), Width, Theme.SF(24)), StringAlignment.Center, StringAlignment.Center);
                }
                else
                {
                    float s = Math.Min((Width - 8f) / bmp.Width, (Height - 8f) / bmp.Height);
                    float w = bmp.Width * s, h = bmp.Height * s;
                    var dst = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
                    var old = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(bmp, dst, new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel);
                    g.InterpolationMode = old;
                    if (marker.X >= 0 && marker.Y >= 0)
                    {
                        float mx = dst.X + marker.X * s, my = dst.Y + marker.Y * s, rr = Theme.SF(9);
                        using (var pen = new Pen(Theme.Accent2, Theme.SF(2.2f)))
                        {
                            g.DrawEllipse(pen, mx - rr, my - rr, rr * 2, rr * 2);
                            g.DrawLine(pen, mx - rr * 1.6f, my, mx - rr * 0.5f, my);
                            g.DrawLine(pen, mx + rr * 0.5f, my, mx + rr * 1.6f, my);
                            g.DrawLine(pen, mx, my - rr * 1.6f, mx, my - rr * 0.5f);
                            g.DrawLine(pen, mx, my + rr * 0.5f, mx, my + rr * 1.6f);
                        }
                    }
                }
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && bmp != null) { bmp.Dispose(); bmp = null; }
            base.Dispose(disposing);
        }
    }
}
