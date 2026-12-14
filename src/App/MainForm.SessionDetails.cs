using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // A session's details, in place of the list (Esc goes back): big square buttons, notes you type in place,
    // what it holds, what loading it would change, and how much you use it.
    partial class MainForm
    {
        ScrollPanel sdScroll;
        Card sdHead, sdInside, sdDiff, sdUse;
        TextLabel sdTitle, sdSub;
        PillButton btnSdBack, btnSdLoad, btnSdRename, btnSdDup, btnSdFav, btnSdGame, btnSdLink, btnSdSched, btnSdExport, btnSdDelete;
        InputBox sdNotes;
        KeyValueList sdInsideList, sdDiffList;
        StatTile sdRuns, sdTime, sdClicks, sdLast;
        DayBars sdBars;
        TextLabel sdBarsLbl, sdBarsLbl2;
        string sdPath;
        SessionInfo sdInfo;

        void BuildSessionDetails(Page pg)
        {
            sdScroll = At(pg, new ScrollPanel(), 0, 0, 486, 408, Theme.Bg);
            sdScroll.Visible = false;
            var page = sdScroll.Content;

            sdHead = At(page, new Card(), 0, 0, 472, 212, Theme.Bg);
            btnSdBack = sdHead.Add(new PillButton { Text = "All sessions", Icon = "list", FontPx = 12f }, 16, 14, 118, 36);
            btnSdBack.Pressed += (s, e) => CloseSessionDetails();
            tips.SetToolTip(btnSdBack, "Back to the list (Esc)");
            sdTitle = sdHead.Add(new TextLabel { TextFont = Theme.F(15f, true) }, 144, 10, 222, 24);
            sdSub = sdHead.Add(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Muted }, 144, 34, 222, 18);
            btnSdLoad = sdHead.Add(new PillButton { Text = "Load", Primary = true, FontPx = 13f }, 372, 12, 84, 40);
            btnSdLoad.Pressed += (s, e) => { var i = sdInfo; if (i == null) return; CloseSessionDetails(); LoadSession(i, true); };

            Func<string, string, float, float, PillButton> big = (text, icon, x, y) =>
            {
                var b = sdHead.Add(new PillButton { Text = text, Icon = icon, FontPx = 12f }, x, y, 107, 38);
                return b;
            };
            btnSdRename = big("Rename", "pencil", 16, 62);
            btnSdDup = big("Duplicate", "plus", 127, 62);
            btnSdFav = big("Star it", "star", 238, 62);
            btnSdGame = big("Game", "target", 349, 62);
            btnSdLink = big("Auto-load", "link", 16, 104);
            btnSdSched = big("Schedule", "redo", 127, 104);
            btnSdExport = big("Export", "export", 238, 104);
            btnSdDelete = big("Delete", "trash", 349, 104);
            btnSdRename.Pressed += (s, e) => { if (sdInfo != null) RenameSession(sdInfo); };
            btnSdDup.Pressed += (s, e) => { if (sdInfo != null) DuplicateSession(sdInfo); };
            btnSdFav.Pressed += (s, e) => { if (sdInfo != null) ToggleFav(sdInfo); };
            btnSdGame.Pressed += (s, e) => { if (sdInfo != null) SetSessionGame(sdInfo); };
            btnSdLink.Pressed += (s, e) => { if (sdInfo != null) { LinkSession(sdInfo); RefreshSessionDetails(); } };
            btnSdSched.Pressed += (s, e) => { if (sdInfo != null) { EditSchedule(sdInfo); RefreshSessionDetails(); } };
            btnSdExport.Pressed += (s, e) => { if (sdInfo != null) ExportSession(sdInfo); };
            btnSdDelete.Pressed += (s, e) => { if (sdInfo != null) DeleteSession(sdInfo); };
            tips.SetToolTip(btnSdDup, "A copy with the same setup, notes and game (not the link, schedule or star)");
            tips.SetToolTip(btnSdGame, "Which game it's for: sessions are grouped by game in the list");
            tips.SetToolTip(btnSdLink, "Load this session by itself when an app or game comes to the front");
            tips.SetToolTip(btnSdSched, "Start this session by itself at a time of day");
            tips.SetToolTip(btnSdExport, "Save it as one file to share, pictures included");

            sdNotes = sdHead.Add(new InputBox { Placeholder = "Notes: what it's for, which world, anything to remember" }, 16, 158, 440, 38);
            sdNotes.Box.MaxLength = 200;
            sdNotes.Box.Font = Theme.F(12.5f);
            sdNotes.Submit += (s, e) => { SaveDetailNotes(); ActiveControl = null; };
            sdNotes.Box.Leave += (s, e) => SaveDetailNotes();

            sdInside = At(page, new Card { Title = "WHAT'S INSIDE" }, 0, 222, 472, 100, Theme.Bg);
            sdInsideList = sdInside.Add(new KeyValueList(), 16, 38, 440, 44);

            sdDiff = At(page, new Card { Title = "IF YOU LOAD IT" }, 0, 330, 472, 100, Theme.Bg);
            sdDiffList = sdDiff.Add(new KeyValueList { Diff = true }, 16, 38, 440, 44);

            sdUse = At(page, new Card { Title = "HOW YOU USE IT" }, 0, 440, 472, 190, Theme.Bg);
            sdRuns = sdUse.Add(new StatTile { Label = "runs" }, 16, 38, 104, 58);
            sdTime = sdUse.Add(new StatTile { Label = "total time" }, 128, 38, 104, 58);
            sdClicks = sdUse.Add(new StatTile { Label = "clicks" }, 240, 38, 104, 58);
            sdLast = sdUse.Add(new StatTile { Label = "last used" }, 352, 38, 104, 58);
            sdBars = sdUse.Add(new DayBars(), 16, 106, 440, 52);
            sdBarsLbl = sdUse.Add(new TextLabel { Text = "14 days ago", TextFont = Theme.F(10.5f), Color = Theme.Faint }, 16, 160, 200, 18);
            sdBarsLbl2 = sdUse.Add(new TextLabel { Text = "Runs per day  ·  today", TextFont = Theme.F(10.5f), Color = Theme.Faint, Align = StringAlignment.Far }, 256, 160, 200, 18);
        }

        void OpenSessionDetails(SessionInfo info)
        {
            if (sdScroll == null) return;
            sdPath = info.Path;
            sesNowCard.Visible = false;
            sesListCard.Visible = false;
            sdScroll.Visible = true;
            sdScroll.BringToFront();
            RefreshSessionDetails();
        }

        void CloseSessionDetails()
        {
            if (sdScroll == null || !sdScroll.Visible) return;
            SaveDetailNotes();
            sdScroll.Visible = false;
            sesNowCard.Visible = true;
            sesListCard.Visible = true;
            sdInfo = null;
            RefreshSessions();
        }

        void SessionRenamed(string from, string to)
        {
            if (sdInfo != null && SameName(sdInfo.Name, from)) sdPath = Settings.SessionPath(to);
        }

        bool DeleteSessionFile(SessionInfo info)
        {
            if (ChoiceForm.Ask(this, "Delete \"" + info.Name + "\"?", "It can't be brought back.", -1, "Delete", "Cancel") != 0) return false;
            try { File.Delete(info.Path); }
            catch (Exception ex) { Flash("Couldn't delete: " + ex.Message); return false; }
            Flash("Deleted \"" + info.Name + "\"");
            return true;
        }

        void SaveDetailNotes()
        {
            if (sdInfo == null || !File.Exists(sdInfo.Path)) return;
            string t = sdNotes.Box.Text.Trim();
            if (t == (sdInfo.Notes ?? "").Trim()) return;
            try { Settings.SetNotes(sdInfo.Path, t); sdInfo.Notes = t; }
            catch (Exception ex) { Flash("Couldn't save the notes: " + ex.Message); return; }
            Flash(t.Length == 0 ? "Notes removed" : "Notes saved");
        }

        static string WhenText(DateTime t)
        {
            var cc = CultureInfo.CurrentCulture;
            if (t == DateTime.MinValue) return "never";
            if (t.Date == DateTime.Today) return "today " + t.ToString("HH:mm", cc);
            if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday " + t.ToString("HH:mm", cc);
            int days = (int)(DateTime.Today - t.Date).TotalDays;
            return days < 7 ? days + " days ago" : t.ToString("d MMM", cc);
        }

        /// <summary>What a session holds, in words.</summary>
        static List<string[]> InsideRows(Settings s, SessionInfo info)
        {
            var cc = CultureInfo.CurrentCulture;
            var r = new List<string[]>();
            Action<string, string> add = (k, v) => r.Add(new[] { k, v });
            add("Mode", SessionText.ModeName(s.Mode));
            if (s.Mode == 4)
            {
                add("Macro", s.SlotNames[s.CurSlot] + ", " + s.Steps.Count + (s.Steps.Count == 1 ? " step" : " steps"));
                int others = Enumerable.Range(0, Settings.SlotCount).Count(i => i != s.CurSlot && s.Slots[i].Count > 0);
                if (others > 0) add("Other macros", others + (others == 1 ? " more slot with steps" : " more slots with steps"));
            }
            else
            {
                if (s.Mode == 3)
                {
                    add("Pictures", s.ImgEnabledSet ? SessionText.Names(s.ImgEnabled) + (s.ImgEnabled.Count > 1 ? " (first found wins)" : "") : "all pictures");
                    add("Match", new[] { "Exact", "Close", "Loose" }[Math.Max(0, Math.Min(2, s.ImgLevel))] + (s.ImgOnce ? ", clicks once each time it shows" : ", keeps clicking"));
                }
                else if (s.Mode == 2) add("Points", s.Points.Count + (s.Points.Count == 1 ? " point" : " points") + (s.SeqShuffle ? ", shuffled" : ""));
                else if (s.Mode == 1) add("Spot", s.X < 0 ? "not set" : s.X + ", " + s.Y);
                add("Speed", s.SpeedText() + ", " + new[] { "Left", "Right", "Middle" }[Math.Max(0, Math.Min(2, s.Button))] + (s.Double ? " double click" : " click"));
            }
            add("Stops", SessionText.StopText(s));
            if (s.HumanOn || s.BreakOn) add("Human timing", (s.HumanOn ? "on" : "off") + (s.BreakOn ? ", breaks of " + s.BreakForMin.ToString("0.#", cc) + " min" : ""));
            if (s.FollowWin && s.WinApp.Length > 0) add("Follows", s.WinApp + "'s window");
            if (!string.IsNullOrEmpty(info.AutoApp)) add("Auto-loads", "when " + info.AutoApp + " is in front");
            if (info.ScheduleAt.Length > 0) add("Schedule", ScheduleForm.Describe(info.ScheduleOn, info.ScheduleAt, info.ScheduleDays));
            add("Saved", WhenText(info.Modified));
            return r;
        }

        void RefreshSessionDetails()
        {
            if (sdScroll == null || !sdScroll.Visible) return;
            var info = Settings.ListSessions().FirstOrDefault(x => string.Equals(x.Path, sdPath, StringComparison.OrdinalIgnoreCase));
            if (info == null) { CloseSessionDetails(); return; }
            sdInfo = info;
            var s = Settings.LoadFrom(info.Path);
            bool cur = currentSession != null && SameName(currentSession, info.Name);
            bool run = ClickEngine.IsRunning;

            sdTitle.Text = info.Name + (info.Fav ? "  ★" : "");
            sdTitle.Invalidate();
            sdSub.Text = SessionText.KindName(s.Mode) + (info.Game.Length > 0 ? "  ·  " + info.Game : "") + (cur ? "  ·  in use" : "");
            sdSub.Color = cur ? Theme.Accent2 : Theme.Muted;
            sdSub.Invalidate();
            btnSdFav.Text = info.Fav ? "Starred" : "Star it";
            btnSdFav.Icon = info.Fav ? "starfill" : "star";
            btnSdGame.Text = info.Tag.Length > 0 ? info.Tag : "Game";
            btnSdLink.Text = string.IsNullOrEmpty(info.AutoApp) ? "Auto-load" : "Unlink app";
            btnSdSched.Text = info.ScheduleAt.Length > 0 ? info.ScheduleAt : "Schedule";
            btnSdLoad.Text = cur ? "Reload" : "Load";
            foreach (var b in new[] { btnSdLoad, btnSdRename, btnSdDup, btnSdFav, btnSdGame, btnSdLink, btnSdSched, btnSdExport, btnSdDelete }) { b.Locked = run; b.Invalidate(); }
            tips.SetToolTip(btnSdLoad, cur ? "Load the saved version again (your unsaved changes are replaced; Undo brings them back)" : "Load this session (Undo brings back what you have now)");
            if (!sdNotes.Box.Focused) sdNotes.Box.Text = info.Notes ?? "";

            sdInsideList.Rows = InsideRows(s, info);
            List<string[]> diff;
            if (cur)
            {
                CheckSessionDirty(true);
                diff = sesDiff.Select(d => new[] { d[0], d[2], d[1] }).ToList();   // loading the saved one undoes your changes
                sdDiff.Title = "IF YOU LOAD IT AGAIN";
                sdDiffList.Empty = "Nothing changes: you have it exactly as saved.";
            }
            else
            {
                CollectSettings();
                diff = SessionText.Diff(cfg, s);
                sdDiff.Title = "IF YOU LOAD IT";
                sdDiffList.Empty = "Nothing changes: it's the same as what you have now.";
            }
            sdDiffList.Rows = diff;

            var st = StatOf(info.Name);
            var cc = CultureInfo.CurrentCulture;
            sdRuns.Set(st.Runs.ToString("#,##0", cc));
            sdTime.Set(st.Runs == 0 ? "0m" : ShortDur(st.Ms));
            sdClicks.Set(st.Clicks.ToString("#,##0", cc));
            sdLast.Set(st.Runs == 0 ? "never" : WhenText(st.Last).Split(' ')[0]);
            sdBars.Days = st.Days;
            sdBars.Invalidate();

            // stack the cards: the lists are as tall as their rows
            float y = 222;
            Func<Card, KeyValueList, float> place = (card, list) =>
            {
                float h = list.WantHeight;
                list.Height = Theme.S(h);
                card.Bounds = new Rectangle(0, Theme.S(y), Theme.S(472), Theme.S(38 + h + 14));
                card.Invalidate();
                y += 38 + h + 14 + 10;
                return y;
            };
            place(sdInside, sdInsideList);
            place(sdDiff, sdDiffList);
            sdUse.Top = Theme.S(y);
            y += 190 + 6;
            sdScroll.ContentHeight = y;
            sdInsideList.Invalidate();
            sdDiffList.Invalidate();
        }
    }

    /// <summary>Rows of "what: value", or "what: before → after" (Diff). Not clickable.</summary>
    class KeyValueList : SkControl
    {
        public List<string[]> Rows = new List<string[]>();
        public bool Diff;
        public string Empty = "";
        public int MaxRows = 9;
        const float RowH = 22;
        public override bool Clickable { get { return false; } }

        int Shown { get { return Math.Min(Rows.Count, MaxRows); } }
        /// <summary>Unscaled height for the rows (one row for the empty note, one more for "and N more").</summary>
        public float WantHeight { get { return RowH * Math.Max(1, Shown + (Rows.Count > MaxRows ? 1 : 0)); } }

        protected override void Draw(Graphics g)
        {
            float rh = Theme.SF(RowH), kw = Theme.SF(118);
            var f = Theme.F(12f);
            if (Rows.Count == 0)
            {
                Theme.DrawText(g, Empty, f, Theme.Muted, new RectangleF(0, 0, Width, rh), StringAlignment.Near);
                return;
            }
            for (int i = 0; i < Shown; i++)
            {
                var r = Rows[i];
                float y = i * rh;
                Theme.DrawText(g, r[0], f, Theme.Muted, new RectangleF(0, y, kw - Theme.SF(6), rh), StringAlignment.Near);
                if (!Diff || r.Length < 3)
                {
                    Theme.DrawText(g, r[1], f, Theme.Text, new RectangleF(kw, y, Width - kw, rh), StringAlignment.Near);
                    continue;
                }
                float x = kw;
                if (r[1].Length > 0)
                {
                    float w = Math.Min((Width - kw) * 0.45f, g.MeasureString(r[1], f).Width + Theme.SF(2));
                    Theme.DrawText(g, r[1], f, Theme.Faint, new RectangleF(x, y, w, rh), StringAlignment.Near);
                    using (var pen = new Pen(Theme.Faint, 1f)) g.DrawLine(pen, x + Theme.SF(2), y + rh / 2f + Theme.SF(1), x + w - Theme.SF(2), y + rh / 2f + Theme.SF(1));
                    x += w + Theme.SF(6);
                    Glyphs.Draw(g, "right", x + Theme.SF(5), y + rh / 2f, Theme.SF(10), Theme.Muted);
                    x += Theme.SF(16);
                }
                Theme.DrawText(g, r[2], Theme.F(12f, true), Theme.Accent2, new RectangleF(x, y, Math.Max(1f, Width - x), rh), StringAlignment.Near);
            }
            if (Rows.Count > MaxRows)
                Theme.DrawText(g, "and " + (Rows.Count - MaxRows) + " more", f, Theme.Faint, new RectangleF(kw, Shown * rh, Width - kw, rh), StringAlignment.Near);
        }
    }

    /// <summary>Runs per day for the last 14 days (today on the right, in the second accent).</summary>
    class DayBars : SkControl
    {
        public int[] Days = new int[14];
        public override bool Clickable { get { return false; } }

        protected override void Draw(Graphics g)
        {
            int n = Days.Length, max = Math.Max(1, Days.Max());
            float gap = Theme.SF(5), w = (Width - gap * (n - 1)) / n;
            using (var line = new Pen(Theme.Fade(Theme.Text, 0.1f), 1f)) g.DrawLine(line, 0, Height - 0.5f, Width, Height - 0.5f);
            for (int i = 0; i < n; i++)
            {
                float h = Days[i] == 0 ? Theme.SF(2) : Math.Max(Theme.SF(4), (Height - Theme.SF(2)) * Days[i] / (float)max);
                Color c = i == n - 1 ? Theme.Accent2 : Theme.Fade(Theme.Accent1, Days[i] == 0 ? 0.3f : 0.75f);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, i * (w + gap), Height - h, w, h);
            }
        }
    }
}
