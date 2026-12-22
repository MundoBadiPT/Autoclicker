using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AC
{
    /// <summary>A note on the graph: your own words next to the blocks. It has a place for each layout.</summary>
    class FlowNote
    {
        public const int MaxText = 300, Max = 30;
        public string Text = "";
        public int Color = 4;
        public PointF At, AtV;          // left to right, top to bottom (graph units)
        internal float High; internal string HighOf;
    }

    // Notes on the graph: written from the empty canvas's menu, dragged anywhere, double-click changes the words.
    partial class FlowCanvas
    {
        const float NoteW = 178;
        List<FlowNote> notes = new List<FlowNote>();
        int hovNote = -1, dragNote = -1;
        PointF noteFrom;

        public event Action<int, Point> NoteMenu;       // right-click on a note
        public event Action<int> NoteEdit;              // double-click
        public event Action NoteMoved;

        /// <summary>The notes that show (null: none).</summary>
        public List<FlowNote> Notes { set { notes = value ?? new List<FlowNote>(); hovNote = dragNote = -1; Invalidate(); } }

        /// <summary>A spot on your screen in the graph's own units.</summary>
        public PointF GraphAt(Point screen) { return ToGraph(PointToClient(screen)); }

        RectangleF NoteBox(FlowNote n)
        {
            if (n.HighOf != n.Text)
            {
                using (var bmp = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    n.High = (float)Math.Ceiling(g.MeasureString(n.Text.Length == 0 ? " " : n.Text, Fz(11.5f, 1), (int)(NoteW - 22)).Height) + 16;
                }
                n.HighOf = n.Text;
            }
            var at = Vert ? n.AtV : n.At;
            return new RectangleF(at.X, at.Y, NoteW, Math.Max(34, n.High));
        }

        int NoteAt(Point p)
        {
            if (map || graph == null || !Area().Contains(p) || MiniRect().Contains(p) || OnPanel(p)) return -1;
            for (int i = notes.Count - 1; i >= 0; i--) if (ToScreen(NoteBox(notes[i])).Contains(p)) return i;
            return -1;
        }

        void DrawNote(Graphics g, FlowNote n, int i)
        {
            var r = ToScreen(NoteBox(n));
            var c = FlowFrame.Tint(n.Color);
            bool hot = !exporting && (i == hovNote || i == dragNote);
            using (var b = new SolidBrush(Theme.Mix(Theme.Card, c, hot ? 0.34f : 0.26f))) g.FillRectangle(b, r);
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y, Math.Max(2f, 4 * K), r.Height);
            using (var pen = new Pen(Theme.Fade(c, hot ? 0.9f : 0.5f), hot ? Math.Max(1.4f, 1.6f * K) : 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (K >= 0.4f) Theme.DrawText(g, n.Text, Fz(11.5f, K), Theme.Text, new RectangleF(r.X + 12 * K, r.Y + 5 * K, r.Width - 16 * K, r.Height - 8 * K), StringAlignment.Near, StringAlignment.Center, true);
        }

        void DragNote(Point p)
        {
            if (dragNote < 0 || dragNote >= notes.Count) return;
            float x = noteFrom.X + (p.X - downAt.X) / K, y = noteFrom.Y + (p.Y - downAt.Y) / K;
            if (Snap && (ModifierKeys & System.Windows.Forms.Keys.Alt) == 0) { x = (float)Math.Round(x / 14) * 14; y = (float)Math.Round(y / 14) * 14; }
            if (Vert) notes[dragNote].AtV = new PointF(x, y); else notes[dragNote].At = new PointF(x, y);
        }
    }
}
