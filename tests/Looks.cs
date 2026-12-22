using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // "checks.exe looks": opens the real window, walks through its pages, themes and sizes, and saves a picture of each in "shots".
    partial class Checks
    {
        static int Looks(string part)
        {
            Application.EnableVisualStyles();
            Directory.CreateDirectory("shots");
            string data = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), AppInfo.PortableFolder);
            if (Directory.Exists(data)) Directory.Delete(data, true);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "settings.ini"), "mode=0\nopenTab=0\ntours=255\ntutorialSeen=1\nupdateEvery=3\n" + (part == "big" ? "winW=1000\nwinH=720\n" : part == "run" ? "look=2\ntheme=13\naccent=13\niconPick=0\n" : part == "kept" ? "theme=2\naccent=3\niconPick=5\n" : ""));
            AppInfo.DetectPortable(Application.ExecutablePath);
            if (AppInfo.PortableDir == null) return 1;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Dpi = Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            var st = Settings.LoadEarly();
            Theme.UseTheme(st.EffectiveTheme());
            Theme.UseAccent(st.Accent);
            using (var f = new MainForm(false))
            {
                f.Show();
                f.Location = new Point(4, 4);
                Pump(700);
                f.LooksWalk(part);
                f.LooksClose();
            }
            return bad;
        }
    }

    partial class MainForm
    {
        int shotNo;

        /// <summary>The website's pictures: the pages with made-up things in them.</summary>
        void LooksSite()
        {
            Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Right - 3, 300);   // off the window: no hover, no tooltips
            SelectTab(TabClick);
            Checks.Pump(500);
            LeakShot("site-click", this);
            var names = new[] { "Shop", "Buy x10", "Close", "Rebirth", "Yes" };
            var at = new[] { new Point(420, 410), new Point(780, 560), new Point(1110, 240), new Point(1300, 720), new Point(760, 580) };
            for (int i = 0; i < names.Length; i++) cfg.Points.Add(new ClickPoint { X = at[i].X, Y = at[i].Y, Name = names[i], ExtraMs = i == 3 ? 400 : 0 });
            RebuildPoints();
            Directory.CreateDirectory(Template.DirOf(""));
            var pics = new[] { "Claim", "Sell", "Rebirth", "Upgrade", "Bag full", "Play again" };
            var colors = new[] { 0xE8961E, 0x2FA84F, 0x8E44DD, 0x2C7BE5, 0xD23B3B, 0x14A3A3 };
            for (int i = 0; i < pics.Length; i++)
                using (var b = new Bitmap(120, 44))
                using (var g = Graphics.FromImage(b))
                using (var fill = new SolidBrush(Color.FromArgb(255, Color.FromArgb(colors[i]))))
                using (var font = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.Clear(Color.FromArgb(34, 38, 46));
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.FillRectangle(fill, 4, 4, 112, 36);
                    g.DrawString(pics[i].ToUpperInvariant(), font, Brushes.White, new RectangleF(0, 0, 120, 44), mid);
                    b.Save(Path.Combine(Template.DirOf(""), pics[i] + ".png"));
                }
            RefreshTargets();
            cfg.SlotNames[cfg.CurSlot] = "Farm and sell";
            SelectTab(TabFlow);
            FlowInsertSteps(0, LeakSteps("group \"Collect\"\nclick left at 420,410\nwait 250-450ms\nclick left at 780,560\nwait 250-450ms\nend\nif image \"Bag full\"\nclick left at 1110,240\nwait 800ms\nset sold++\nelse\nwait 200ms\nend").ToList());
            int[] on = { TabClick, TabSequence, TabImage, TabKeys };
            string[] saved = { "Tycoon idle", "Obby practice", "Fishing night", "Farm and sell" };
            for (int i = 0; i < saved.Length; i++) { SelectTab(on[i]); Checks.Pump(150); WriteSession(saved[i], false); Checks.Pump(1100); }
            Checks.Pump(2600);
            string[] shots = { "click", "sequence", "image", "keys", "circuit", "sessions", "settings", "stats" };
            for (int i = 1; i < shots.Length; i++)
            {
                tabs.SelectedIndex = i;
                Checks.Pump(500);
                if (i == TabFlow) foreach (var v in FlowViews()) v.Canvas.FitView(true);
                Checks.Pump(400);
                LeakShot("site-" + shots[i], this);
            }
            SelectTab(TabKeys);
            ShowQuickSearch();
            var box = quickOpen.Controls.OfType<InputBox>().First().Box;
            foreach (var t in new[] { "", "k", "ke", "kee", "keep", "", "f", "fa", "far", "farm", "", "r", "ro", "roy", "roya", "royal" })
            {
                box.Text = t;
                Checks.Pump(200);
                LeakShot("search-" + (++shotNo).ToString("00") + "-" + t, this);
            }
            quickOpen.Close();
        }

        /// <summary>The Sequence tab, plain and on the beat grid, and the big editor.</summary>
        void LooksSeq()
        {
            var names = new[] { "Shop", "Buy x10", "Close", "Rebirth", "Attack", "Dodge" };
            var at = new[] { new Point(420, 410), new Point(780, 560), new Point(1110, 240), new Point(1300, 720), new Point(760, 580), new Point(300, 700) };
            for (int i = 0; i < names.Length; i++) cfg.Points.Add(new ClickPoint { X = at[i].X, Y = at[i].Y, Name = names[i], ExtraMs = 100 + 150 * (i % 3) });
            cfg.Points[5] = new ClickPoint { Kind = 1, Vk = 0x20, Name = "Dodge", ExtraMs = 300 };
            RebuildPoints();
            SelectTab(TabSequence);
            Checks.Pump(500);
            LeakShot("seq-1-plain", this);
            segOrder.SelectedIndex = 4;
            Checks.Pump(900);
            LeakShot("seq-2-from-waits", this);
            var lanes = new[] { "x/x", "..x-/..x-", "......x/......x", "............x---", "x.x.x.x.x.x.x.x/x.x.x.xxx.x.x.xx", "....x.......x" };
            for (int i = 0; i < lanes.Length; i++) cfg.Points[i].Beat = lanes[i];
            cfg.SeqMore = new SeqMore { Beat = true, Steps = 16, StepMs = 150, Song = "AAAB" };
            ApplySequenceSettings(); RebuildPoints();
            Checks.Pump(300);
            LeakShot("seq-3-beat", this);
            OpenBigMap(RectangleF.Empty);
            Checks.Pump(700);
            LeakShot("seq-4-editor", bigMap);
            bigMap.Size = new Size(1024, 700);
            Checks.Pump(500);
            LeakShot("seq-5-small", bigMap);
            Rehearse();
            Checks.Pump(900);
            LeakShot("seq-6-plays", bigMap);
            LeakShot("seq-7-plays-page", this);
            ClickEngine.Stop();
            Checks.Pump(300);
            bigMap.Beat.Grid.Pattern = 1;
            ShowFillMenu(bigMap.Beat.BtnFill, 4, new Point(0, 30));
            Checks.Pump(300);
            ShowSeqReport0("seq-8-report");
            bigMap.Close();
            segOrder.SelectedIndex = 0;
            Checks.Pump(600);
            LeakShot("seq-9-back", this);
            using (var f = new RecipeForm("Ready-made sequences", "Pick one, then click the spots it asks for. You can change everything after.", "sequence", SeqRecipe.All, "My sequence", false, true)) { f.StartPosition = FormStartPosition.Manual; f.Location = new Point(100, 100); f.Show(); Checks.Pump(200); LeakShot("seq-d-ready-made", f); f.Close(); }

            // on the screen, over something that looks like a game
            using (var game = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen.Bounds, BackColor = Color.FromArgb(62, 118, 74), ShowInTaskbar = false })
            {
                game.Paint += (s, e) =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        var r = new Rectangle(at[i].X - 70, at[i].Y - 26, 140, 52);
                        using (var b = new SolidBrush(new[] { Color.OrangeRed, Color.SteelBlue, Color.Firebrick, Color.MediumPurple, Color.Goldenrod }[i])) e.Graphics.FillRectangle(b, r);
                        using (var ft = new Font("Arial", 20f, FontStyle.Bold, GraphicsUnit.Pixel)) e.Graphics.DrawString(names[i], ft, Brushes.White, r.X + 14, r.Y + 14);
                    }
                };
                game.Show();
                Checks.Pump(300);
                cfg.Points[1].Kind = 2; cfg.Points[1].X2 = 1000; cfg.Points[1].Y2 = 500; cfg.Points[1].HoldMs = 500;
                cfg.Points[3].Spread = 40; cfg.Points[2].ExtraMs = 1200;
                OpenStage();
                Checks.Pump(900);
                LeakShot("seq-a-stage", stage);
                StageKey(Keys.Space);
                Checks.Pump(1500);
                LeakShot("seq-b-stage-plays", stage);
                stage.Close();
                Checks.Pump(600);
                LeakShot("seq-c-after", this);
            }
        }

        /// <summary>The report opens as a dialog: takes its picture and closes it.</summary>
        void ShowSeqReport0(string shot)
        {
            var t = new Timer { Interval = 500 };
            t.Tick += (s, e) => { t.Stop(); Form f = null; foreach (Form x in Application.OpenForms) if (x is SeqReportForm) f = x; if (f != null) { f.Location = new Point(20, 20); Checks.Pump(200); LeakShot(shot, f); f.Close(); } };
            t.Start();
            ShowSeqReport();
            t.Dispose();
        }

        internal void LooksClose() { exiting = true; updateExit = true; Close(); }

        internal void LooksWalk(string part)
        {
            if (part == "themes")
            {
                Console.WriteLine("theme " + cfg.ThemeIdx + ", accent " + cfg.Accent + ", icon " + cfg.IconPick);
                SelectTab(TabClick);
                for (int i = 0; i < Theme.Themes.Length; i++) { ApplyTheme(i); Checks.Pump(150); LeakShot("theme-" + Theme.Get(i).Name, this); }
                return;
            }
            if (part == "kept") { Console.WriteLine("theme " + cfg.ThemeIdx + ", accent " + cfg.Accent + ", icon " + cfg.IconPick); LeakShot("kept", this); return; }
            if (part == "zoom") { SetZoom(80); Checks.Pump(500); LeakShot("zoom-80", this); SetZoom(125); Checks.Pump(500); LeakShot("zoom-125", this); return; }
            if (part == "run")
            {
                cfg.Click.KeyOn = false;
                SelectTab(TabKeys);
                FlowInsertSteps(0, LeakSteps("loop 40\nset gold++\nwait 50ms\nend").ToList());
                StartClicking(0); Checks.Pump(900); LeakShot("running", this); ClickEngine.Stop(); Checks.Pump(300);
                LeakShot("stopped", this);
                var m = LMenu();
                for (int i = 0; i < 5; i++) m.Items.Add(LItem("Something to pick " + i, () => { }));
                m.Show(this, new Point(300, 100)); m.Items[2].Select(); Checks.Pump(200); LeakShot("menu", this); m.Close(); m.Dispose();
                ShowThemeMenu(); Checks.Pump(300); LeakShot("theme-menu", this);
                return;
            }
            if (part == "icons")
            {
                var a = Theme.Accents;
                using (var b = new Bitmap(a.Length * 140, 230))
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(32, 32, 36));
                    for (int i = 0; i < a.Length; i++)
                    {
                        int y = 8;
                        foreach (int size in new[] { 120, 48, 32, 16 }) using (var l = Theme.Logo(size, a[i].A, a[i].B)) { g.DrawImage(l, 10 + i * 140, y, size, size); y += size + 4; }
                    }
                    b.Save(Path.Combine("shots", "icons.png"));
                }
                return;
            }
            if (part == "extra")
            {
                StartTour(TourMacro); Checks.Pump(900); LeakShot("tour", this);
                foreach (Form x in Application.OpenForms.Cast<Form>().ToList()) Console.WriteLine("open " + x.GetType().Name + " " + x.Bounds + " " + x.Visible);
                if (Tour.Current != null) Tour.Current.End(false);
                Checks.Pump(300);
                EnterMini(); Checks.Pump(600); foreach (Form x in Application.OpenForms.Cast<Form>().ToList()) if (x.Visible) LeakShot("mini-" + x.GetType().Name, x);
                ExitMini(); Checks.Pump(500); LeakShot("after-mini", this);
                return;
            }
            if (part == "site") { LooksSite(); return; }
            if (part == "seq") { LooksSeq(); return; }
            for (int i = 0; i < pages.Length; i++) { tabs.SelectedIndex = i; Checks.Pump(600); LeakShot((part == "big" ? "big-" : "page-") + i, this); }
        }
    }
}
