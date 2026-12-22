using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Builds a condition without typing: a list of checks (picture on screen, pixel color, number on screen, window,
    /// key held, mouse area, variable, every Nth round, chance, clock), each one can be flipped with NOT, and they're
    /// joined with "all of these" or "any of these". "Any of" groups nest. The plain-words sentence under the list
    /// says what it will do. "Type it" shows the same condition as text.
    /// </summary>
    class CondEditor : Form
    {
        // what the main window gives it
        public Action<Control, string, Action<string>> PicturePicker;   // anchor, current picture, picked
        public Func<Tuple<Point, int>> PixelPicker;                      // a pixel and its color now
        public Func<string, Rectangle?> AreaPicker;                       // hint -> an area on screen
        public Func<string, string> Tester;                               // condition text -> "TRUE right now" / "FALSE right now" / a problem
        public IList<string> VarNames = new List<string>();
        public IList<string> PlaceNames = new List<string>();

        public string Result { get; private set; }

        class Item { public bool Not; public Cond C; }
        readonly List<Item> items = new List<Item>();
        bool any;
        readonly string head;
        bool typing;
        int capKey = -1;     // the item waiting for a key press

        const int W = 680, RowH = 40, RowGap = 14, RowsTop = 104, MaxItems = 7;
        readonly List<Control> rowCtl = new List<Control>();
        readonly PillButton allBtn, anyBtn, addBtn, groupBtn, typeBtn, testBtn, okBtn, cancelBtn;
        readonly TextLabel title, reads, readsHead, help;
        readonly InputBox textBox;

        static readonly Cond.K[] KindOrder = { Cond.K.Image, Cond.K.Color, Cond.K.Number, Cond.K.Math, Cond.K.Window, Cond.K.Front, Cond.K.Key, Cond.K.Mouse, Cond.K.Every, Cond.K.Chance, Cond.K.Clock, Cond.K.At, Cond.K.Look, Cond.K.Yes };
        static readonly string[] KindNames = { "Picture on screen", "Pixel color", "Number on screen", "Variable", "Window is open", "Window in front", "Key held down", "Mouse in an area", "Every Nth round", "Chance", "Clock time", "I'm at a place", "Screen look", "Always" };
        static readonly string[] KindSubs = { "a picture from your Images folder", "a pixel is (or isn't) a color", "read a number, like HP, and compare", "compare a variable: hp < 30", "a window with this title", "that window is the active one", "Shift, Ctrl, a mouse button...", "the mouse is inside a box", "every 2nd, 3rd... round", "a random % of the time", "between two times of day", "a place of your map is on the screen", "spots with their colors, taken on the map", "always true (handy for testing)" };
        static readonly string[] Ops = { "<", "<=", "=", "!=", ">=", ">" };
        static readonly string[] OpNames = { "is below", "is at most", "is", "isn't", "is at least", "is above" };

        /// <param name="head">The block's word: If, While, Until, Wait until, Whenever, Else if.</param>
        public CondEditor(string titleText, string head, string text)
        {
            this.head = head;
            Text = titleText;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;

            title = Add(new TextLabel { TextFont = Theme.F(14.5f, true), Text = titleText, Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            Add(new TextLabel { TextFont = Theme.F(11.5f), Text = "Run when", Color = Theme.Muted, Align = StringAlignment.Near }, 24, 58, 80, 34);
            allBtn = Add(new PillButton { Text = "ALL of these are true", FontPx = 12f }, 104, 58, 190, 34);
            anyBtn = Add(new PillButton { Text = "ANY of these is true", FontPx = 12f }, 298, 58, 190, 34);
            allBtn.Pressed += (s, e) => { any = false; Changed(); };
            anyBtn.Pressed += (s, e) => { any = true; Changed(); };

            addBtn = Add(new PillButton { Text = "+ Add a check", FontPx = 12.5f }, 24, 0, 200, 36);
            groupBtn = Add(new PillButton { Text = "+ Add an \"any of\" group", FontPx = 12.5f }, 230, 0, 220, 36);
            addBtn.Pressed += (s, e) => ShowKindMenu(addBtn, -1);
            groupBtn.Pressed += (s, e) =>
            {
                var g = new Cond { Kind = Cond.Op.Or };
                g.Kids.Add(Cond.Check(Cond.K.Image));
                g.Kids.Add(new Cond { Kind = Cond.Op.Check, What = Cond.K.Math, MathText = "hp < 30" });
                items.Add(new Item { C = g });
                Changed(true);
                EditGroup(items.Count - 1);
            };

            readsHead = Add(new TextLabel { TextFont = Theme.F(10f, true), Text = "READS AS", Color = Theme.Faint, Align = StringAlignment.Near }, 24, 0, 200, 18);
            reads = Add(new TextLabel { TextFont = Theme.F(13f, true), Text = "", Align = StringAlignment.Near, VAlign = StringAlignment.Near, Wrap = true }, 24, 0, W - 48, 44);

            textBox = Add(new InputBox { Placeholder = "image \"Boss\" and hp < 30" }, 24, RowsTop, W - 48, 36);
            textBox.Box.Font = Theme.F(13f);
            textBox.Visible = false;
            textBox.Box.TextChanged += (s, e) => { if (typing) UpdateReads(); };
            help = Add(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Near, VAlign = StringAlignment.Near, Wrap = true,
                Text = "Checks: image \"Boss\",  color 120,340 #FF0000,  number 10,10 90,30 < 30,  window \"Roblox\",  front \"Roblox\",  key Shift,  mouse in 0,0 400,300,  every 3,  chance 25,  clock 09:00-17:00,  hp < 30.   Join with and / or / not and ( )." }, 24, RowsTop + 44, W - 48, 60);
            help.Visible = false;

            typeBtn = Add(new PillButton { Text = "Type it", FontPx = 12.5f }, 24, 0, 100, 40);
            testBtn = Add(new PillButton { Text = "Test now", FontPx = 12.5f }, 128, 0, 110, 40);
            cancelBtn = Add(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 228, 0, 110, 40);
            okBtn = Add(new PillButton { Text = "OK", Primary = true, FontPx = 13f }, W - 24 - 114, 0, 114, 40);
            typeBtn.Pressed += (s, e) => ToggleTyping();
            testBtn.Pressed += (s, e) => Test();
            cancelBtn.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            okBtn.Pressed += (s, e) => Finish();

            LoadText(text);
            Changed(true);
        }

        T Add<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        void LoadText(string text)
        {
            items.Clear();
            any = false;
            Cond c; string err;
            if (string.IsNullOrWhiteSpace(text) || !Logic.TryParseCond(text, out c, out err))
            {
                if (!string.IsNullOrWhiteSpace(text)) { typing = true; textBox.Box.Text = text; }
                else items.Add(new Item { C = Cond.Check(Cond.K.Image) });
                return;
            }
            IEnumerable<Cond> kids = new[] { c };
            if (c.Kind == Cond.Op.And) kids = c.Kids;
            else if (c.Kind == Cond.Op.Or) { kids = c.Kids; any = true; }
            foreach (var k in kids)
            {
                if (k.Kind == Cond.Op.Not && k.Kids.Count > 0) items.Add(new Item { Not = true, C = k.Kids[0] });
                else items.Add(new Item { C = k });
            }
            if (items.Count > MaxItems) { typing = true; textBox.Box.Text = text; }
        }

        Cond Build()
        {
            var kids = items.Select(it => it.Not ? new Cond { Kind = Cond.Op.Not, Kids = { it.C } } : it.C).ToList();
            if (kids.Count == 0) return Cond.Check(Cond.K.Yes);
            if (kids.Count == 1) return kids[0];
            var g = new Cond { Kind = any ? Cond.Op.Or : Cond.Op.And };
            g.Kids.AddRange(kids);
            return g;
        }

        string CurrentText { get { return typing ? textBox.Box.Text.Trim() : Logic.CondText(Build()); } }

        // ---------------- layout ----------------

        int ListH { get { return typing ? 104 : Math.Max(1, items.Count) * (RowH + RowGap); } }

        void Changed(bool rows = false)
        {
            if (rows || typing) BuildRows();
            allBtn.Primary = !any; anyBtn.Primary = any;
            allBtn.Visible = anyBtn.Visible = !typing && items.Count > 1;
            allBtn.Invalidate(); anyBtn.Invalidate();
            int y = RowsTop + ListH + 2;
            addBtn.Visible = groupBtn.Visible = !typing;
            addBtn.Top = groupBtn.Top = Theme.S(y);
            addBtn.Locked = groupBtn.Locked = items.Count >= MaxItems;
            if (!typing) y += 50;
            readsHead.Top = Theme.S(y);
            reads.Top = Theme.S(y + 20);
            y += 20 + 64;
            typeBtn.Text = typing ? "Use the picker" : "Type it";
            typeBtn.Width = Theme.S(typing ? 140 : 100);
            testBtn.Left = typeBtn.Right + Theme.S(4);
            typeBtn.Top = testBtn.Top = okBtn.Top = cancelBtn.Top = Theme.S(y);
            ClientSize = new Size(Theme.S(W), Theme.S(y + 40 + 22));
            UpdateReads();
            Invalidate();
        }

        void UpdateReads()
        {
            string t = CurrentText;
            Cond c; string err;
            if (Logic.TryParseCond(t, out c, out err))
            {
                reads.Text = head + " " + Logic.Describe(c);
                reads.Color = Theme.Text;
            }
            else
            {
                reads.Text = err;
                reads.Color = Theme.Danger1;
            }
            reads.Invalidate();
        }

        void BuildRows()
        {
            foreach (var c in rowCtl) { Controls.Remove(c); c.Dispose(); }
            rowCtl.Clear();
            textBox.Visible = help.Visible = typing;
            if (typing) return;
            for (int i = 0; i < items.Count; i++) BuildRow(i, RowsTop + i * (RowH + RowGap));
        }

        T RowAdd<T>(T c, int x, int y, int w) where T : Control
        {
            Add(c, x, y, w, RowH);
            rowCtl.Add(c);
            return c;
        }

        PillButton RowBtn(string text, int x, int y, int w, Action press, bool strong = false)
        {
            var b = RowAdd(new PillButton { Text = text, FontPx = 12f, Primary = strong }, x, y, w);
            b.Pressed += (s, e) => press();
            return b;
        }

        void BuildRow(int i, int y)
        {
            var it = items[i];
            var c = it.C;
            int k = i;
            // NOT flips the check; the kind opens the list of checks
            RowBtn(it.Not ? "NOT" : "is", 24, y, 58, () => { items[k].Not = !items[k].Not; Changed(true); }, it.Not);
            bool group = c.Kind != Cond.Op.Check;
            string kname = group ? (c.Kind == Cond.Op.Or ? "Any of" : "All of") : KindNames[Math.Max(0, Array.IndexOf(KindOrder, c.What == Cond.K.No ? Cond.K.Yes : c.What))];
            var kb = RowBtn(kname + "  ▾", 86, y, 170, () => { });
            kb.Pressed += (s, e) => ShowKindMenu(kb, k);
            int x = 262, end = W - 24 - 44;
            RowBtn("✕", end + 4, y, 40, () => { items.RemoveAt(k); Changed(true); });
            if (group)
            {
                RowBtn(Logic.Describe(c), x, y, end - x, () => EditGroup(k));
                return;
            }
            switch (c.What)
            {
                case Cond.K.Image:
                {
                    PillButton pb = null;
                    pb = RowBtn(string.IsNullOrEmpty(c.Name) ? "Pick a picture" : c.Name, x, y, end - x, () =>
                    {
                        if (PicturePicker != null) PicturePicker(pb, c.Name, n => { c.Name = n; Changed(true); });
                    }, false);
                    break;
                }
                case Cond.K.Color:
                {
                    bool set = c.X != 0 || c.Y != 0;
                    RowAdd(new Swatch { Value = set ? c.Color : -1 }, x, y, 40);
                    RowBtn(set ? "at " + c.X + ", " + c.Y + "   #" + (c.Color & 0xFFFFFF).ToString("X6") : "Pick the pixel", x + 44, y, end - x - 44, () =>
                    {
                        if (PixelPicker == null) return;
                        Tuple<Point, int> p;
                        Opacity = 0;
                        try { p = PixelPicker(); } finally { Opacity = 1; Activate(); }
                        if (p == null) return;
                        c.X = p.Item1.X; c.Y = p.Item1.Y; c.Color = p.Item2;
                        Changed(true);
                    });
                    break;
                }
                case Cond.K.Number:
                {
                    bool set = c.X2 > c.X && c.Y2 > c.Y;
                    RowBtn(set ? (c.X2 - c.X) + "×" + (c.Y2 - c.Y) + " area" : "Pick area", x, y, 120, () => PickArea(c, "Drag a box around the number (a little room around it helps).     Esc to cancel"));
                    RowBtn(c.Percent ? "x/y %" : "123", x + 124, y, 64, () => { c.Percent = !c.Percent; Changed(true); });
                    AddOp(c, x + 192, y);
                    AddValue(c, x + 192 + 104, y, end - (x + 192 + 104));
                    break;
                }
                case Cond.K.Math:
                {
                    string l, op, r;
                    SplitMath(c.MathText, out l, out op, out r);
                    var lb = RowAdd(new InputBox { Placeholder = "hp" }, x, y, 120);
                    lb.Box.Font = Theme.F(12.5f);
                    lb.Box.Text = l;
                    PillButton vb = null;
                    vb = RowBtn("▾", x + 122, y, 28, () => ShowVarMenu(vb, n => { lb.Box.Text = n; }));
                    var opb = RowBtn(op, x + 154, y, 50, () => { });
                    var rb = RowAdd(new InputBox { Placeholder = "30" }, x + 208, y, end - x - 208);
                    rb.Box.Font = Theme.F(12.5f);
                    rb.Box.Text = r;
                    Action sync = () => { c.MathText = lb.Box.Text.Trim() + " " + opb.Text + " " + rb.Box.Text.Trim(); c.MathFn = null; UpdateReads(); };
                    lb.Box.TextChanged += (s, e) => sync();
                    rb.Box.TextChanged += (s, e) => sync();
                    opb.Pressed += (s, e) => ShowOpMenu(opb, o => { opb.Text = o; opb.Invalidate(); sync(); });
                    break;
                }
                case Cond.K.At:
                {
                    PillButton pb = null;
                    pb = RowBtn(string.IsNullOrEmpty(c.Name) ? "Pick a place" : c.Name, x, y, end - x, () =>
                    {
                        var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
                        foreach (var n in PlaceNames) { string nn = n; m.Items.Add(n, null, (s, e) => { c.Name = nn; Changed(true); }); }
                        if (PlaceNames.Count == 0) m.Items.Add("No places yet: add them on the map (Macro tab)").Enabled = false;
                        m.Show(pb, new Point(0, pb.Height));
                    });
                    break;
                }
                case Cond.K.Look:
                    RowAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Text = c.Pts == null ? "Add it on the map" : c.Pts.Length / 3 + " spots of the screen have their color", Align = StringAlignment.Near }, x + 6, y, end - x - 6);
                    break;
                case Cond.K.Window: case Cond.K.Front:
                {
                    var ib = RowAdd(new InputBox { Placeholder = "Window title or app, like Roblox" }, x, y, end - x);
                    ib.Box.Font = Theme.F(12.5f);
                    ib.Box.Text = c.Name ?? "";
                    ib.Box.TextChanged += (s, e) => { c.Name = ib.Box.Text.Trim(); UpdateReads(); };
                    break;
                }
                case Cond.K.Key:
                    RowBtn(capKey == k ? "Press a key..." : c.Vk > 0 ? Settings.KeyName(c.Vk) : "Pick a key", x, y, 200, () => { capKey = k; Changed(true); }, capKey == k);
                    RowBtn("Left mouse", x + 204, y, 110, () => SetKey(k, 1));
                    break;
                case Cond.K.Mouse:
                {
                    bool set = c.X2 > c.X && c.Y2 > c.Y;
                    RowBtn(set ? c.X + "," + c.Y + "  to  " + c.X2 + "," + c.Y2 : "Drag a box on screen", x, y, end - x, () => PickArea(c, "Drag a box: the check is true while the mouse is inside it.     Esc to cancel"));
                    break;
                }
                case Cond.K.Every:
                {
                    var sp = RowAdd(NewStepper(1, 10000, Math.Max(1, c.A)), x, y, 110);
                    sp.ValueChanged += (s, e) => { c.A = (int)sp.Value; UpdateReads(); };
                    RowAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Text = "2 = every 2nd round, 3 = every 3rd..." }, x + 116, y, end - x - 116);
                    break;
                }
                case Cond.K.Chance:
                {
                    var sp = RowAdd(NewStepper(1, 99, Math.Max(1, Math.Min(99, c.A))), x, y, 110);
                    sp.Suffix = " %";
                    sp.ValueChanged += (s, e) => { c.A = (int)sp.Value; UpdateReads(); };
                    RowAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Text = "of the time (random each time)" }, x + 116, y, end - x - 116);
                    break;
                }
                case Cond.K.Clock:
                {
                    var a = RowAdd(new InputBox { Placeholder = "09:00" }, x, y, 90);
                    RowAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Text = "to", Align = StringAlignment.Center }, x + 92, y, 30);
                    var b = RowAdd(new InputBox { Placeholder = "17:00" }, x + 124, y, 90);
                    a.Box.Font = b.Box.Font = Theme.F(12.5f);
                    a.Box.Text = Clock(c.A); b.Box.Text = Clock(c.B);
                    a.Box.TextChanged += (s, e) => { int m; if (ParseClock(a.Box.Text, out m)) { c.A = m; UpdateReads(); } };
                    b.Box.TextChanged += (s, e) => { int m; if (ParseClock(b.Box.Text, out m)) { c.B = m; UpdateReads(); } };
                    RowAdd(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Faint, Text = "24 h, your PC's time" }, x + 220, y, end - x - 220);
                    break;
                }
                default:
                    RowAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Text = it.Not ? "never true" : "always true" }, x, y, end - x);
                    break;
            }
        }

        static Stepper NewStepper(double min, double max, double v)
        {
            var st = new Stepper { ZoneScale = 0.78f, Decimals = 0 };
            st.FontPx = 12.5f;
            st.SetRange(min, max);
            st.StepFn = x => x < 10 ? 1 : x < 100 ? 5 : 50;
            st.Value = v;
            return st;
        }

        void AddOp(Cond c, int x, int y)
        {
            PillButton b = null;
            b = RowBtn(string.IsNullOrEmpty(c.Cmp) ? "<" : c.Cmp, x, y, 100, () => ShowOpMenu(b, o => { c.Cmp = o; c.MathFn = null; Changed(true); }));
            b.Text = OpWord(c.Cmp);
        }

        void AddValue(Cond c, int x, int y, int w)
        {
            var ib = RowAdd(new InputBox { Placeholder = "30" }, x, y, w);
            ib.Box.Font = Theme.F(12.5f);
            ib.Box.Text = c.Rhs ?? "";
            ib.Box.TextChanged += (s, e) => { c.Rhs = ib.Box.Text.Trim(); c.MathFn = null; UpdateReads(); };
        }

        static string OpWord(string op) { int i = Array.IndexOf(Ops, op == "==" ? "=" : op == "<>" ? "!=" : op); return i >= 0 ? OpNames[i] : op; }

        static void SplitMath(string m, out string l, out string op, out string r)
        {
            m = (m ?? "").Trim();
            foreach (var o in new[] { "<=", ">=", "!=", "<>", "==", "<", ">", "=" })
            {
                int at = m.IndexOf(o, StringComparison.Ordinal);
                if (at > 0) { l = m.Substring(0, at).Trim(); op = o == "==" ? "=" : o == "<>" ? "!=" : o; r = m.Substring(at + o.Length).Trim(); return; }
            }
            l = m; op = "<"; r = "";
        }

        static string Clock(int m) { return (m / 60).ToString("00") + ":" + (m % 60).ToString("00"); }
        static bool ParseClock(string t, out int m)
        {
            m = 0;
            var p = (t ?? "").Trim().Split(':');
            int h, mi = 0;
            if (p.Length < 1 || p.Length > 2 || !int.TryParse(p[0], out h) || (p.Length == 2 && !int.TryParse(p[1], out mi))) return false;
            if (h < 0 || h > 23 || mi < 0 || mi > 59) return false;
            m = h * 60 + mi;
            return true;
        }

        // ---------------- menus ----------------

        ContextMenuStrip NewMenu() { return new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) }; }

        void ShowMenu(ContextMenuStrip m, Control anchor)
        {
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        ToolStripMenuItem MenuItem(string text, Action act, bool bold = false)
        {
            var it = new ToolStripMenuItem(text) { Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(6), Theme.S(4)) };
            if (bold) it.Font = Theme.F(12.5f, true);
            it.Click += (s, e) => BeginInvoke(act);
            return it;
        }

        /// <summary>The list of checks. <paramref name="k"/> = -1 adds a new one.</summary>
        void ShowKindMenu(Control anchor, int k)
        {
            var m = NewMenu();
            for (int j = 0; j < KindOrder.Length; j++)
            {
                var kind = KindOrder[j];
                if (kind == Cond.K.Look) continue;   // taken on the map
                bool cur = k >= 0 && items[k].C.Kind == Cond.Op.Check && items[k].C.What == kind;
                m.Items.Add(MenuItem(KindNames[j] + "    —  " + KindSubs[j], () => SetKind(k, kind), cur));
            }
            ShowMenu(m, anchor);
        }

        void SetKind(int k, Cond.K kind)
        {
            var c = Cond.Check(kind);
            switch (kind)
            {
                case Cond.K.Number: c.Cmp = "<"; c.Rhs = "30"; break;
                case Cond.K.Math: c.MathText = (VarNames.FirstOrDefault() ?? "hp") + " < 30"; break;
                case Cond.K.At: c.Name = PlaceNames.FirstOrDefault() ?? ""; break;
                case Cond.K.Chance: c.A = 50; break;
                case Cond.K.Every: c.A = 2; break;
                case Cond.K.Clock: c.A = 9 * 60; c.B = 17 * 60; break;
                case Cond.K.Key: c.Vk = 0x10; c.Name = Settings.KeyName(0x10); break;
            }
            if (k < 0) { if (items.Count < MaxItems) items.Add(new Item { C = c }); k = items.Count - 1; }
            else items[k].C = c;
            Changed(true);
            // pickers open right away, so a new check is set up in one go
            if (kind == Cond.K.Image && PicturePicker != null)
            {
                var row = rowCtl.OfType<PillButton>().Where(b => b.Text == "Pick a picture").LastOrDefault();
                if (row != null) PicturePicker(row, "", n => { c.Name = n; Changed(true); });
            }
        }

        void ShowOpMenu(Control anchor, Action<string> picked)
        {
            var m = NewMenu();
            for (int j = 0; j < Ops.Length; j++) { string o = Ops[j]; m.Items.Add(MenuItem(Ops[j] + "    " + OpNames[j], () => picked(o))); }
            ShowMenu(m, anchor);
        }

        void ShowVarMenu(Control anchor, Action<string> picked)
        {
            var m = NewMenu();
            foreach (var n in VarNames.Take(20)) { string nn = n; m.Items.Add(MenuItem(n, () => picked(nn))); }
            if (VarNames.Count > 0) m.Items.Add(new ToolStripSeparator());
            var bi = new ToolStripMenuItem("Built-in values") { Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(6), Theme.S(4)) };
            foreach (var n in Logic.BuiltIns) { string nn = n; bi.DropDownItems.Add(MenuItem(n, () => picked(nn))); }
            m.Items.Add(bi);
            ShowMenu(m, anchor);
        }

        void PickArea(Cond c, string hint)
        {
            if (AreaPicker == null) return;
            Rectangle? r;
            Opacity = 0;
            try { r = AreaPicker(hint); } finally { Opacity = 1; Activate(); }
            if (!r.HasValue) return;
            c.X = r.Value.Left; c.Y = r.Value.Top; c.X2 = r.Value.Right; c.Y2 = r.Value.Bottom;
            Changed(true);
        }

        void EditGroup(int k)
        {
            var g = items[k].C;
            using (var f = new CondEditor("An \"any of\" group", "", Logic.CondText(g)))
            {
                f.PicturePicker = PicturePicker; f.PixelPicker = PixelPicker; f.AreaPicker = AreaPicker; f.Tester = Tester; f.VarNames = VarNames;
                f.any = g.Kind != Cond.Op.And;
                f.Changed(true);
                if (f.ShowDialog(this) != DialogResult.OK) return;
                Cond c; string err;
                if (Logic.TryParseCond(f.Result, out c, out err)) items[k].C = c;
            }
            Changed(true);
        }

        void SetKey(int k, int vk)
        {
            if (k < 0 || k >= items.Count) return;
            items[k].C.Vk = vk;
            items[k].C.Name = Settings.KeyName(vk);
            capKey = -1;
            Changed(true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (capKey >= 0 && !typing)
            {
                int vk = (int)e.KeyCode;
                if (vk == 0x10 || vk == 0x11 || vk == 0x12) vk = (int)e.KeyCode;
                if (e.KeyCode == Keys.Escape) { capKey = -1; Changed(true); }
                else SetKey(capKey, vk);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Enter && !(ActiveControl is InputBox && !typing)) { Finish(); e.Handled = e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        // ---------------- buttons ----------------

        void ToggleTyping()
        {
            if (!typing)
            {
                textBox.Box.Text = CurrentText;
                typing = true;
                Changed(true);
                textBox.Box.Focus();
                textBox.Box.SelectionStart = textBox.Box.Text.Length;
                return;
            }
            Cond c; string err;
            if (!Logic.TryParseCond(textBox.Box.Text, out c, out err)) { reads.Text = err; reads.Color = Theme.Danger1; reads.Invalidate(); return; }
            string t = textBox.Box.Text;
            typing = false;
            LoadText(t);
            if (typing) { reads.Text = "That's too much for the picker. Keep typing it."; reads.Color = Theme.Danger1; reads.Invalidate(); return; }
            Changed(true);
        }

        void Test()
        {
            if (Tester == null) return;
            string r = Tester(CurrentText);
            reads.Text = (head + " " + Logic.DescribeText(CurrentText)).Trim() + "\n→ " + r;
            reads.Color = r.StartsWith("TRUE") ? Theme.Kinds[Math.Min(3, Theme.Kinds.Length - 1)] : r.StartsWith("FALSE") ? Theme.Muted : Theme.Danger1;
            reads.Invalidate();
        }

        void Finish()
        {
            string t = CurrentText;
            Cond c; string err;
            if (!Logic.TryParseCond(t, out c, out err)) { reads.Text = err; reads.Color = Theme.Danger1; reads.Invalidate(); return; }
            Result = Logic.CondText(c);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            // the list: a soft panel behind the checks, with a line that joins them (all / any)
            if (!typing && items.Count > 0)
            {
                var r = new RectangleF(Theme.SF(16), Theme.SF(RowsTop - 6), Width - Theme.SF(32), Theme.SF(ListH + 2));
                using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.6f))) g.FillRectangle(b, r);
                if (items.Count > 1)
                {
                    for (int i = 1; i < items.Count; i++)
                    {
                        float y = Theme.SF(RowsTop + i * (RowH + RowGap) - RowGap);
                        Theme.DrawText(g, any ? "OR" : "AND", Theme.F(9f, true), any ? Theme.Accent2 : Theme.Muted, new RectangleF(Theme.SF(86), y, Theme.SF(170), Theme.SF(RowGap)));
                    }
                }
            }
        }

        /// <summary>A color dot (square), -1 = not picked yet.</summary>
        class Swatch : Control
        {
            public int Value = -1;
            public Swatch() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                var r = new Rectangle(Theme.S(6), Theme.S(6), Width - Theme.S(12), Height - Theme.S(12));
                if (Value < 0) using (var pen = new Pen(Theme.Faint, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawRectangle(pen, r);
                else
                {
                    using (var b = new SolidBrush(Color.FromArgb(255, Color.FromArgb(Value)))) g.FillRectangle(b, r);
                    using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r);
                }
            }
        }
    }
}
