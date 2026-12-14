using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A row of small one-tap choices (the speed chips). Picked is the index, or -1 for none.</summary>
    class ChipRow : SkControl
    {
        public string[] Labels = new string[0];
        public string[] Tips;
        int picked = -1, hov = -1;
        readonly ToolTip tip = new ToolTip();
        public event Action<int> Chosen;
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        public int Picked { get { return picked; } set { if (picked != value) { picked = value; Invalidate(); } } }

        RectangleF Cell(int i)
        {
            float gap = Theme.SF(6), w = (Width - gap * (Labels.Length - 1)) / Math.Max(1, Labels.Length);
            return new RectangleF(i * (w + gap) + 0.5f, 0.5f, w - 1f, Height - 1f);
        }

        int At(Point p) { for (int i = 0; i < Labels.Length; i++) if (Cell(i).Contains(p)) return i; return -1; }

        protected override bool Hit(Point p) { return At(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hov)
            {
                hov = i;
                Invalidate();
                tip.SetToolTip(this, Tips != null && i >= 0 && i < Tips.Length ? Tips[i] : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }

        protected override void OnPress(Point p) { int i = At(p); if (i >= 0) { var h = Chosen; if (h != null) h(i); } }

        protected override void Draw(Graphics g)
        {
            bool glass = Backdrop.Active(this);
            for (int i = 0; i < Labels.Length; i++)
            {
                var r = Cell(i);
                bool on = i == picked, hot = i == hov && !Locked;
                using (var p = Theme.Round(r, Theme.SF(9)))
                {
                    if (on) using (var b = Theme.Grad(r, false, 0.3f * Alpha)) g.FillPath(b, p);
                    else if (glass) Theme.FillGlassHover(g, p, hot, Alpha);
                    else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                    using (var pen = new Pen(on ? Theme.Fade(Theme.Accent1, 0.95f * Alpha) : glass ? Theme.Line : Theme.CardBorder, on ? Theme.SF(1.5f) : 1f))
                        g.DrawPath(pen, p);
                }
                Theme.DrawText(g, Labels[i], Theme.F(11.5f, true), Theme.Fade(on ? Theme.OnSoftAccent : hot ? Theme.Text : Theme.Muted, Alpha), r);
            }
        }
    }

    /// <summary>
    /// One plain sentence that says what Start will do. Words between ** are bold.
    /// It wraps onto a second line when it has to.
    /// </summary>
    class StartSummary : SkControl
    {
        string text = "";
        public string Sentence
        {
            get { return text; }
            set { value = value ?? ""; if (text == value) return; text = value; AccessibleName = value.Replace("**", ""); Invalidate(); }
        }

        public override bool Clickable { get { return false; } }

        struct Word { public string Text; public bool Bold; }

        List<Word> Words()
        {
            var list = new List<Word>();
            var parts = text.Split(new[] { "**" }, StringSplitOptions.None);
            for (int k = 0; k < parts.Length; k++)
                foreach (var w in parts[k].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    list.Add(new Word { Text = w, Bold = k % 2 == 1 });
            // punctuation right after a bold part sticks to it (no space before it)
            return list;
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool glass = Backdrop.Active(this);
            using (var p = Theme.Round(r, Theme.SF(14)))
            {
                if (glass) Theme.FillGlassHover(g, p, true);
                else using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Theme.Accent1, Theme.Accent2, 0f))
                using (var pen = new Pen(lg, Theme.SF(1.5f)))
                    g.DrawPath(pen, p);
            }
            // play badge
            float d = Theme.SF(26), cy = Height / 2f, bx = Theme.SF(14);
            var badge = new RectangleF(bx, cy - d / 2f, d, d);
            using (var b = Theme.Grad(badge, false)) g.FillEllipse(b, badge);
            using (var b = new SolidBrush(Color.White))
                g.FillPolygon(b, new[] { new PointF(bx + d * 0.4f, cy - d * 0.22f), new PointF(bx + d * 0.72f, cy), new PointF(bx + d * 0.4f, cy + d * 0.22f) });

            // the sentence, word by word
            float x0 = badge.Right + Theme.SF(12), maxW = Width - x0 - Theme.SF(14);
            var reg = Theme.F(12.5f); var bold = Theme.F(12.5f, true);
            using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                var words = Words();
                float space = g.MeasureString(" ", reg, 1000, sf).Width;
                var lines = new List<List<KeyValuePair<Word, float>>> { new List<KeyValuePair<Word, float>>() };
                float x = 0;
                foreach (var w in words)
                {
                    float ww = g.MeasureString(w.Text, w.Bold ? bold : reg, 10000, sf).Width;
                    bool glue = w.Text.Length > 0 && ",.;:".IndexOf(w.Text[0]) >= 0;   // ", and" after a bold part
                    float lead = lines[lines.Count - 1].Count == 0 || glue ? 0 : space;
                    if (x + lead + ww > maxW && lines[lines.Count - 1].Count > 0 && !glue)
                    {
                        lines.Add(new List<KeyValuePair<Word, float>>());
                        x = 0; lead = 0;
                    }
                    lines[lines.Count - 1].Add(new KeyValuePair<Word, float>(w, x + lead));
                    x += lead + ww;
                }
                float lh = reg.GetHeight(g) * 1.12f;
                float y = cy - lh * lines.Count / 2f;
                using (var tb = new SolidBrush(Theme.Fade(Theme.Text, Alpha)))
                using (var mb = new SolidBrush(Theme.Fade(Theme.Muted, Alpha)))
                    foreach (var line in lines)
                    {
                        foreach (var kv in line)
                            g.DrawString(kv.Key.Text, kv.Key.Bold ? bold : reg, kv.Key.Bold ? tb : mb, x0 + kv.Value, y + (kv.Key.Bold ? 0 : Theme.SF(0.5f)), sf);
                        y += lh;
                    }
            }
        }
    }
}
