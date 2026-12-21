using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>One line on the card: words, the block it's about (a click shows it), and a button that does something.</summary>
    class FlowCardLine
    {
        public string Text = "";
        public int Tone;            // 0 plain, 1 good, 2 bad, 3 quiet, 4 heading
        public int Step = FlowGraph.None;
        public float Bar = -1;      // 0-1: a bar behind the words
        public string Button;       // the button's words (null: none)
        public Action Do;           // what the button does
        public Action Click;        // what a click on the words does (null: shows the block)
    }

    /// <summary>What Compare says about a block: new, what it was, or where it came from.</summary>
    class FlowMark { public string Words = ""; public Color Color; }

    // The card on the right of the graph: Forecast, Stress, Tune-up and Compare.
    partial class FlowCanvas
    {
        public event EventHandler CardClosed;
        public event Action<int> CardTabPicked;                 // a tab of the card: 0 Forecast, 1 Stress, 2 Tune-up, 3 Compare

        public static readonly string[] CardTabs = { "Forecast", "Stress", "Tune-up", "Compare" };
        static readonly float[] CardTabW = { 63, 49, 57, 63 };
        const float CardLineH = 20, CardW = 266, CardHead = 32;

        int cardTab;
        List<FlowCardLine> card;
        int hovLine = -1;
        float cardScroll;           // pixels
        /// <summary>By step: what changed (the Compare tab).</summary>
        public Dictionary<int, FlowMark> Marks = new Dictionary<int, FlowMark>();

        public void SetCard(int tab, List<FlowCardLine> lines)
        {
            bool open = (card == null) != (lines == null), fits = open && graph != null && graph.Nodes.Count > 1 && Area().Contains(Rectangle.Round(ToScreen(AllBounds())));
            if (open || tab != cardTab) cardScroll = 0;
            cardTab = tab; card = lines;
            hovLine = -1;
            if (fits && Big) FitView(true);   // it all showed: keep it that way next to the card
            ScrollCard(0);
            Invalidate();
        }

        public bool HasCard { get { return card != null; } }
        public int CardTab { get { return cardTab; } }

        /// <summary>On the card or the screen view, so not on the graph.</summary>
        bool OnPanel(Point p) { return CardRect().Contains(p) || ScreenRect().Contains(p); }

        static float CardLine(FlowCardLine l) { return l.Tone == 4 ? CardLineH + 4 : CardLineH; }

        float CardBodyH { get { return Theme.SF(card.Sum(l => CardLine(l)) + 8); } }

        RectangleF CardRect()
        {
            if (card == null || graph == null || exporting || map) return RectangleF.Empty;
            var a = Area();
            float top = Theme.SF(36), w = Math.Min(Theme.SF(CardW), a.Width - Theme.SF(16));
            return new RectangleF(a.Right - w - Theme.SF(8), top, w, Math.Max(Theme.SF(CardHead), Math.Min(Theme.SF(CardHead + 2) + CardBodyH, a.Bottom - top - Theme.SF(6))));
        }

        RectangleF CardCloseRect()
        {
            var r = CardRect();
            return r.IsEmpty ? r : new RectangleF(r.Right - Theme.SF(27), r.Y + Theme.SF(4), Theme.SF(24), Theme.SF(24));
        }

        RectangleF CardTabRect(int k)
        {
            var r = CardRect();
            if (r.IsEmpty) return r;
            float x = r.X + Theme.SF(3);
            for (int j = 0; j < k; j++) x += Theme.SF(CardTabW[j]);
            return new RectangleF(x, r.Y + Theme.SF(4), Theme.SF(CardTabW[k]), Theme.SF(24));
        }

        /// <summary>The part under the tabs, where the lines scroll.</summary>
        RectangleF CardBody()
        {
            var r = CardRect();
            return r.IsEmpty ? r : new RectangleF(r.X, r.Y + Theme.SF(CardHead), r.Width, Math.Max(0, r.Height - Theme.SF(CardHead) - 2));
        }

        void ScrollCard(int delta)
        {
            if (card == null) return;
            float most = Math.Max(0, CardBodyH - CardBody().Height), was = cardScroll;
            cardScroll = Math.Max(0, Math.Min(most, cardScroll - Math.Sign(delta) * Theme.SF(CardLineH * 3)));
            if (cardScroll != was) { hovLine = -1; Invalidate(); }
        }

        /// <summary>Every line with its place, scrolled.</summary>
        IEnumerable<KeyValuePair<int, RectangleF>> CardLines()
        {
            var b = CardBody();
            if (b.IsEmpty) yield break;
            float y = b.Y - cardScroll;
            for (int i = 0; i < card.Count; i++)
            {
                float h = Theme.SF(CardLine(card[i]));
                if (y + h > b.Y && y < b.Bottom) yield return new KeyValuePair<int, RectangleF>(i, new RectangleF(b.X + Theme.SF(10), y, b.Width - Theme.SF(20), h));
                y += h;
            }
        }

        static RectangleF PillRect(FlowCardLine l, RectangleF line)
        {
            if (l.Button == null) return RectangleF.Empty;
            float w = TextW(l.Button, Theme.F(10.5f, true)) + Theme.SF(12);
            return new RectangleF(line.Right - w + Theme.SF(4), line.Bottom - Theme.SF(CardLineH) + Theme.SF(1), w, Theme.SF(CardLineH - 2));
        }

        int CardPartAt(Point p)
        {
            if (!CardRect().Contains(p)) return -1;
            if (CardCloseRect().Contains(p)) return TCardClose;
            for (int k = 0; k < CardTabs.Length; k++) if (CardTabRect(k).Contains(p)) return TCardTab + k;
            if (CardBody().Contains(p)) foreach (var kv in CardLines()) if (PillRect(card[kv.Key], kv.Value).Contains(p)) return TCardPill + kv.Key;
            return -1;
        }

        void PressCard(int id)
        {
            if (id == TCardClose) { SetCard(cardTab, null); if (CardClosed != null) CardClosed(this, EventArgs.Empty); }
            else if (id >= TCardPill) { if (card != null && id - TCardPill < card.Count && card[id - TCardPill].Do != null) card[id - TCardPill].Do(); }
            else if (CardTabPicked != null) CardTabPicked(id - TCardTab);
        }

        /// <summary>The line under the mouse that a click does something with, or -1.</summary>
        int CardLineAt(Point p)
        {
            if (!CardBody().Contains(p)) return -1;
            foreach (var kv in CardLines())
                if (p.Y >= kv.Value.Y && p.Y < kv.Value.Bottom) return (card[kv.Key].Step >= 0 || card[kv.Key].Click != null) && !PillRect(card[kv.Key], kv.Value).Contains(p) ? kv.Key : -1;
            return -1;
        }

        void DrawCard(Graphics g)
        {
            var r = CardRect();
            if (r.IsEmpty) return;
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, r.X + 3, r.Y + 4, r.Width, r.Height);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            for (int k = 0; k < CardTabs.Length; k++)
            {
                var t = CardTabRect(k);
                bool on = k == cardTab, hot = hovBtn == TCardTab + k;
                if (hot && !on) using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillRectangle(b, t);
                Theme.DrawText(g, CardTabs[k], Theme.F(11f, true), on ? Theme.Text : Theme.Muted, t);
                if (on) using (var b = Theme.Grad(new RectangleF(t.X, t.Bottom, t.Width, Theme.SF(3)), false)) g.FillRectangle(b, t.X + Theme.SF(4), t.Bottom, t.Width - Theme.SF(8), Theme.SF(2.5f));
            }
            var x = CardCloseRect();
            Glyphs.Draw(g, "x", x.X + x.Width / 2f, x.Y + x.Height / 2f, Theme.SF(11), hovBtn == TCardClose ? Theme.Text : Theme.Muted);
            var body = CardBody();
            var clip = g.Clip;
            g.SetClip(body, System.Drawing.Drawing2D.CombineMode.Intersect);
            foreach (var kv in CardLines())
            {
                var l = card[kv.Key];
                var lr = kv.Value;
                if (l.Bar >= 0) using (var b = new SolidBrush(Theme.Fade(Heat(Math.Sqrt(l.Bar)), 0.35f))) g.FillRectangle(b, lr.X - Theme.SF(4), lr.Y + 1, (lr.Width + Theme.SF(8)) * Math.Min(1, l.Bar), lr.Height - 2);
                if (kv.Key == hovLine) using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillRectangle(b, lr.X - Theme.SF(4), lr.Y, lr.Width + Theme.SF(8), lr.Height);
                Color c = l.Tone == 1 ? Theme.Good : l.Tone == 2 ? Theme.Mix(Theme.Danger1, Theme.Text, 0.35f) : l.Tone == 3 || l.Tone == 4 ? Theme.Muted : Theme.Text;
                var pill = PillRect(l, lr);
                if (l.Tone == 4) { lr.Y += Theme.SF(4); lr.Height -= Theme.SF(4); }
                if (!pill.IsEmpty) lr.Width = pill.Left - Theme.SF(4) - lr.X;
                Theme.DrawText(g, l.Text, Theme.F(l.Tone == 4 ? 10f : 11.5f, l.Tone == 4 || l.Tone == 0), c, lr, StringAlignment.Near);
                if (pill.IsEmpty) continue;
                bool hot = hovBtn == TCardPill + kv.Key;
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, ReadOnly ? 0.12f : hot ? 0.55f : 0.3f))) g.FillRectangle(b, pill);
                using (var pen = new Pen(Theme.Fade(Theme.Accent1, ReadOnly ? 0.3f : 0.85f), 1f)) g.DrawRectangle(pen, pill.X, pill.Y, pill.Width, pill.Height);
                Theme.DrawText(g, l.Button, Theme.F(10.5f, true), Theme.Fade(Theme.Text, ReadOnly ? 0.5f : 1f), pill);
            }
            g.Clip = clip;
            // more lines than fit: where you are in them
            float all = CardBodyH;
            if (all > body.Height + 1)
            {
                float h = Math.Max(Theme.SF(16), body.Height * body.Height / all), y = body.Y + (body.Height - h) * cardScroll / (all - body.Height);
                using (var b = new SolidBrush(Theme.Fade(Theme.Muted, 0.6f))) g.FillRectangle(b, body.Right - Theme.SF(4), y, Theme.SF(3), h);
            }
        }
    }
}
