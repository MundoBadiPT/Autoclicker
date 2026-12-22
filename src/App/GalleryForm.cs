using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The community gallery: search the shared macros, see what one does before you take it, and import it as a
    /// session. Imported ones show "Imported" or "Update ready". Lists and files download in the background.
    /// </summary>
    class GalleryForm : Form
    {
        const int W = 660, H = 620;

        readonly TableView table;
        readonly InputBox search;
        readonly TextLabel status, details;
        readonly PillButton btnImport, btnVote;
        readonly ToggleSwitch tglAuto;
        readonly ToolTip tips = new ToolTip();
        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
        List<Gallery.Entry> all = new List<Gallery.Entry>();
        Gallery.Entry picked;
        string pickedFile;          // the picked macro, downloaded (for its preview and to import)
        int previewTicket;
        string preferGame;

        /// <summary>Gives the gallery macros you imported (id: version), to show their state.</summary>
        public Func<Dictionary<string, int>> Imported;
        /// <summary>Import (or update) this macro from this downloaded file. Gives a message to show, or null.</summary>
        public Func<Gallery.Entry, string, string> DoImport;
        /// <summary>The session file a gallery macro became when you imported it, or null.</summary>
        public Func<Gallery.Entry, string> MineFile;
        /// <summary>How often the macros you imported from this entry worked on your PC, or null.</summary>
        public Func<Gallery.Entry, string> MyScore;
        /// <summary>Share your current session with the gallery.</summary>
        public Action ShareYours;

        public GalleryForm(string game)
        {
            preferGame = game;
            Text = "Gallery";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Gallery", Align = StringAlignment.Near }, 24, 18, 300, 26);
            Put(new TextLabel { Text = "Macros shared by players. Each one is checked by hand before it's added. Nothing runs until you load it and press Start.",
                                TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 24, 46, W - 48, 34);
            search = Put(new InputBox { Placeholder = "Search: name, game, what it does..." }, 24, 84, W - 48, 32);
            search.Box.TextChanged += (s, e) => Fill();

            table = Put(new TableView { EmptyText = "Loading the gallery..." }, 24, 124, W - 48, 236);
            table.Columns.Add(new TableView.Column { Title = "Macro", Weight = 1.9f, Text = o => ((Gallery.Entry)o).Name, Key = o => ((Gallery.Entry)o).Name });
            table.Columns.Add(new TableView.Column { Title = "Game", Weight = 1f, Text = o => ((Gallery.Entry)o).Game.Length > 0 ? ((Gallery.Entry)o).Game : "Any", Key = o => ((Gallery.Entry)o).Game });
            table.Columns.Add(new TableView.Column { Title = "By", Weight = 0.9f, Text = o => ((Gallery.Entry)o).Author, Key = o => ((Gallery.Entry)o).Author });
            table.Columns.Add(new TableView.Column { Title = "Works", Weight = 0.7f, Text = o => Works((Gallery.Entry)o), Key = o => ((Gallery.Entry)o).Runs > 0 ? ((Gallery.Entry)o).Clean * 1000 / ((Gallery.Entry)o).Runs : -1 });
            table.Columns.Add(new TableView.Column { Title = "Votes", Weight = 1.1f, Text = o => Gallery.VotesText((Gallery.Entry)o),
                                                     Key = o => (((Gallery.Entry)o).Verified ? 100000 : 0) + ((Gallery.Entry)o).Up - ((Gallery.Entry)o).Down });
            table.Columns.Add(new TableView.Column { Title = "Updated", Weight = 0.8f, Text = o => ((Gallery.Entry)o).Updated, Key = o => ((Gallery.Entry)o).Updated });
            table.Columns.Add(new TableView.Column { Title = "", Weight = 0.9f, Text = o => State((Gallery.Entry)o), Key = o => State((Gallery.Entry)o) });
            table.RowClicked = o => Pick((Gallery.Entry)o);

            details = Put(new TextLabel { Text = "Click a macro to see what it does.", TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 24, 370, W - 48 - 112, 150);
            btnVote = Put(new PillButton { Text = "Vote", Icon = "star", FontPx = 12f, Locked = true }, W - 24 - 104, 370, 104, 32);
            tips.SetToolTip(btnVote, "Opens this macro's page on GitHub: give it a thumbs up if it worked for you, or a thumbs down if it didn't");
            btnVote.Pressed += (s, e) =>
            {
                if (picked == null || picked.Issue <= 0) return;
                try { System.Diagnostics.Process.Start(Gallery.IssueUrl + picked.Issue); } catch { }
            };

            tglAuto = Put(new ToggleSwitch { Checked = Gallery.AutoUpdate }, 24, H - 90, 44, 24);
            var lab = Put(new TextLabel { Text = "Update mine by themselves", TextFont = Theme.F(11.5f), IsLink = true }, 74, H - 94, 200, 32);
            lab.Pressed += (s, e) => tglAuto.Checked = !tglAuto.Checked;
            tips.SetToolTip(lab, "When the author fixes a macro you imported, it updates by itself (unless you changed it). Its old version stays in Version history.");
            tglAuto.Changed += (s, e) => { Gallery.Links(); Gallery.AutoUpdate = tglAuto.Checked; Gallery.SaveLinks(); };
            var tglSuggest = Put(new ToggleSwitch { Checked = !Gallery.NoSuggest.Contains("*") }, 24, H - 48, 44, 24);
            var lab2 = Put(new TextLabel { Text = "Suggest macros for games I open", TextFont = Theme.F(11.5f), IsLink = true }, 74, H - 52, 210, 32);
            lab2.Pressed += (s, e) => tglSuggest.Checked = !tglSuggest.Checked;
            tips.SetToolTip(lab2, "When you open a game that has gallery macros (and you have none for it), Autoclicker tells you. Once a day at most.");
            tglSuggest.Changed += (s, e) =>
            {
                Gallery.Links();
                if (tglSuggest.Checked) Gallery.NoSuggest.Remove("*"); else Gallery.NoSuggest.Add("*");
                Gallery.SaveLinks();
            };
            status = Put(new TextLabel { Text = "", TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Far }, W - 24 - 300, 18, 300, 26);

            var share = Put(new PillButton { Text = "Share yours", Icon = "share", FontPx = 12.5f }, W - 24 - 96 - 8 - 120 - 8 - 120, H - 54, 120, 36);
            btnImport = Put(new PillButton { Text = "Import", Icon = "import", Primary = true, FontPx = 12.5f, Locked = true }, W - 24 - 96 - 8 - 120, H - 54, 120, 36);
            var close = Put(new PillButton { Text = "Close", FontPx = 12.5f }, W - 24 - 96, H - 54, 96, 36);
            share.Pressed += (s, e) => { var a = ShareYours; if (a != null) a(); };
            btnImport.Pressed += (s, e) => ImportPicked();
            close.Pressed += (s, e) => Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            TopMost = true;
            Activate();
            LoadList(false);
        }

        void LoadList(bool fresh)
        {
            var t = new Thread(() =>
            {
                List<Gallery.Entry> list = null; string err = null;
                try { list = Gallery.Load(fresh); } catch (Exception ex) { err = ex.Message; }
                Ui(() =>
                {
                    if (err != null) { table.EmptyText = "Couldn't reach the gallery: " + err + ". Check your internet and open it again."; table.Invalidate(); return; }
                    all = list;
                    table.EmptyText = all.Count == 0 ? "The gallery is new and still empty. Share yours!" : "Nothing matches.";
                    // a game you're playing comes first
                    if (!string.IsNullOrEmpty(preferGame) && all.Any(x => Matches(x, preferGame)) && search.Box.Text.Length == 0) search.Box.Text = all.First(x => Matches(x, preferGame)).Game;
                    Fill();
                });
            }) { IsBackground = true, Name = "Gallery list" };
            t.Start();
        }

        static bool Matches(Gallery.Entry e, string game)
        {
            return game.Length > 0 && (string.Equals(e.Window, game, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Game, game, StringComparison.OrdinalIgnoreCase));
        }

        void Fill()
        {
            string q = search.Box.Text.Trim();
            var rows = all.Where(e => q.Length == 0 || new[] { e.Name, e.Game, e.Window, e.Description, e.Author }.Concat(e.Tags)
                                                                .Any(f => f.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).Cast<object>().ToList();
            table.SetRows(rows);
            int ups = all.Count(e => State(e).StartsWith("Update"));
            status.Text = all.Count + (all.Count == 1 ? " macro" : " macros") + (ups > 0 ? "  \u00b7  " + ups + (ups == 1 ? " update ready" : " updates ready") : "");
            status.Invalidate();
        }

        string State(Gallery.Entry e)
        {
            var got = Imported != null ? Imported() : null;
            int v;
            if (got == null || !got.TryGetValue(e.Id, out v)) return "";
            return e.Version > v ? "Update ready" : "Imported";
        }

        void Pick(Gallery.Entry e)
        {
            picked = e;
            pickedFile = null;
            btnVote.Locked = e.Issue <= 0;
            btnVote.Invalidate();
            btnImport.Locked = true;
            btnImport.Text = State(e).StartsWith("Update") ? "Update" : State(e) == "Imported" ? "Import again" : "Import";
            btnImport.Invalidate();
            SetDetails(Head(e) + "\n\nLoading what it does...");
            int ticket = ++previewTicket;
            string score = null;   // from your run history: read here, on the window's thread
            try { score = MyScore != null ? MyScore(e) : null; } catch { }
            var t = new Thread(() =>
            {
                string file = null, err = null, what = null;
                try
                {
                    file = Gallery.Download(e);
                    what = WhatItDoes(file);
                    if (!string.IsNullOrEmpty(score)) what = score + "\n\n" + what;
                    // an update: what changes from the version you have comes first
                    string mine = MineFile != null ? MineFile(e) : null;
                    if (mine != null)
                    {
                        bool risky;
                        string changes = Gallery.Changes(mine, file, out risky);
                        what = "WHAT THIS UPDATE CHANGES" + (risky ? "  \u00b7  check the new keys before you update" : "") + "\n" + changes + "\n\n" + what;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                Ui(() =>
                {
                    if (ticket != previewTicket) return;   // you picked another one meanwhile
                    if (err != null) { SetDetails(Head(e) + "\n\nCouldn't download it: " + err); return; }
                    pickedFile = file;
                    btnImport.Locked = false;
                    btnImport.Invalidate();
                    SetDetails(Head(e) + "\n\n" + what);
                });
            }) { IsBackground = true, Name = "Gallery preview" };
            t.Start();
        }

        static string Works(Gallery.Entry e) { return e.Runs > 0 ? (e.Clean * 100 / e.Runs) + "%" : ""; }

        static string Head(Gallery.Entry e)
        {
            string votes = "";
            if (e.Verified) votes += "\n\u2713 Verified" + (e.VerifiedBy.Length > 0 ? " by " + e.VerifiedBy : "");
            if (e.Up + e.Down > 0) votes += "\nCommunity: " + e.Up + (e.Up == 1 ? " says" : " say") + " it worked, " + e.Down + (e.Down == 1 ? " says" : " say") + " it didn't.";
            else if (e.Issue > 0) votes += "\nNo votes yet. Tried it? Press Vote.";
            return e.Name + (e.Game.Length > 0 ? "  \u00b7  " + e.Game : "") + (e.Author.Length > 0 ? "  \u00b7  by " + e.Author : "") + "  \u00b7  version " + e.Version
                 + (e.Description.Length > 0 ? "\n" + e.Description : "") + votes;
        }

        /// <summary>A plain summary of a shared session's macros: their steps, and every key they press.</summary>
        static string WhatItDoes(string file)
        {
            var s = Settings.LoadFrom(file);
            var lines = new List<string>();
            var keys = new HashSet<string>();
            int pics = System.IO.File.ReadAllLines(file).Count(l => l.StartsWith("image:"));
            var health = Gallery.HealthIn(file);
            for (int i = 0; i < Settings.SlotCount; i++)
            {
                var steps = s.Slots[i];
                if (steps.Count == 0) continue;
                lines.Add("WHAT IT DOES  \u00b7  " + s.SlotNames[i] + ", " + steps.Count + (steps.Count == 1 ? " step" : " steps"));
                int[] h;
                if (health.TryGetValue(i, out h)) lines.Add("  For its author it " + Gallery.Score(h[0], h[1]) + ".");
                foreach (var st in steps.Take(6))
                    lines.Add("  " + StepText.Describe(st, k => s.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]));
                if (steps.Count > 6) lines.Add("  ... and " + (steps.Count - 6) + " more");
                foreach (var st in steps)
                    if (st.NeedsKey || st.Kind == StepKind.Type) keys.Add(st.Kind == StepKind.Type ? "types text" : MacroStep.KeyText(st.Vk, st.Mods));
            }
            if (lines.Count == 0) lines.Add("It has no macro: it's a " + new[] { "follow-the-mouse", "fixed spot", "sequence", "find image" }[Math.Max(0, Math.Min(3, s.Mode))] + " setup.");
            if (keys.Count > 0) lines.Add("Keys: " + string.Join(", ", keys.Take(12)));
            if (pics > 0) lines.Add(pics + (pics == 1 ? " picture" : " pictures") + " come with it.");
            return string.Join("\n", lines);
        }

        void SetDetails(string text)
        {
            details.Text = text;
            details.Color = Theme.Text;
            details.Invalidate();
        }

        void ImportPicked()
        {
            if (picked == null || pickedFile == null || DoImport == null) return;
            string msg = DoImport(picked, pickedFile);
            Fill();
            if (msg != null) { status.Text = msg; status.Invalidate(); }
            btnImport.Text = "Import again";
            btnImport.Invalidate();
        }

        void Ui(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            base.OnKeyDown(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
