using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Mouse wheel amounts. A mouse notch is 120, a precision touchpad sends many small amounts, and a fast spin can
    /// arrive as one big amount. Scrolling follows the amount (leftovers carry to the next event) instead of moving one
    /// step per event, so touchpads aren't too fast and fast spins aren't too slow.
    /// </summary>
    static class WheelMath
    {
        public static int Take(ref double rest, int delta, double perNotch)
        {
            rest += delta / 120.0 * perNotch;
            int n = (int)rest;
            rest -= n;
            return n;
        }
    }

    /// <summary>Small line icons drawn with GDI+ (no icon fonts needed).</summary>
    static class Glyphs
    {
        public static void Draw(Graphics g, string kind, float cx, float cy, float s, Color c)
        {
            float h = s / 2f;
            float w = Math.Max(1.2f, s * 0.1f);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, w))
            using (var br = new SolidBrush(c))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "target":
                        g.DrawEllipse(pen, cx - h * 0.82f, cy - h * 0.82f, h * 1.64f, h * 1.64f);
                        g.FillEllipse(br, cx - h * 0.3f, cy - h * 0.3f, h * 0.6f, h * 0.6f);
                        break;
                    case "crosshair":
                    {
                        float r = h * 0.6f, a = h, b = h * 0.32f;
                        g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
                        g.DrawLine(pen, cx - a, cy, cx - b, cy);
                        g.DrawLine(pen, cx + b, cy, cx + a, cy);
                        g.DrawLine(pen, cx, cy - a, cx, cy - b);
                        g.DrawLine(pen, cx, cy + b, cx, cy + a);
                        break;
                    }
                    case "list":
                        for (int i = 0; i < 3; i++)
                        {
                            float y = cy - h * 0.62f + i * h * 0.62f;
                            float d = w * 1.9f;
                            g.FillEllipse(br, cx - h * 0.85f - d / 2f, y - d / 2f, d, d);
                            g.DrawLine(pen, cx - h * 0.35f, y, cx + h * 0.85f, y);
                        }
                        break;
                    case "star":
                    case "starfill":
                        using (var p = new GraphicsPath())
                        {
                            var pts = new PointF[10];
                            for (int i = 0; i < 10; i++)
                            {
                                double a = -Math.PI / 2 + i * Math.PI / 5;
                                float rr = i % 2 == 0 ? h * 0.95f : h * 0.42f;
                                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + h * 0.06f + (float)Math.Sin(a) * rr);
                            }
                            p.AddPolygon(pts);
                            if (kind == "starfill") g.FillPath(br, p);
                            g.DrawPath(pen, p);
                        }
                        break;
                    case "bookmark":
                        using (var p = new GraphicsPath())
                        {
                            p.AddLines(new[]
                            {
                                new PointF(cx - h * 0.6f, cy - h * 0.85f), new PointF(cx + h * 0.6f, cy - h * 0.85f),
                                new PointF(cx + h * 0.6f, cy + h * 0.85f), new PointF(cx, cy + h * 0.38f),
                                new PointF(cx - h * 0.6f, cy + h * 0.85f)
                            });
                            p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        break;
                    case "gear":
                    {
                        var pts = new List<PointF>();
                        float r1 = h * 0.92f, r2 = h * 0.66f;
                        for (int i = 0; i < 8; i++)
                        {
                            double t = i * Math.PI / 4;
                            double d1 = 0.2, d2 = 0.11;
                            pts.Add(P(cx, cy, r2, t - d1 - 0.05));
                            pts.Add(P(cx, cy, r1, t - d2));
                            pts.Add(P(cx, cy, r1, t + d2));
                            pts.Add(P(cx, cy, r2, t + d1 + 0.05));
                        }
                        g.DrawPolygon(pen, pts.ToArray());
                        float ri = h * 0.28f;
                        g.DrawEllipse(pen, cx - ri, cy - ri, ri * 2, ri * 2);
                        break;
                    }
                    case "plus":
                        g.DrawLine(pen, cx - h * 0.7f, cy, cx + h * 0.7f, cy);
                        g.DrawLine(pen, cx, cy - h * 0.7f, cx, cy + h * 0.7f);
                        break;
                    case "eye":
                        g.DrawBezier(pen, cx - h * 0.95f, cy, cx - h * 0.45f, cy - h * 0.8f, cx + h * 0.45f, cy - h * 0.8f, cx + h * 0.95f, cy);
                        g.DrawBezier(pen, cx - h * 0.95f, cy, cx - h * 0.45f, cy + h * 0.8f, cx + h * 0.45f, cy + h * 0.8f, cx + h * 0.95f, cy);
                        g.FillEllipse(br, cx - h * 0.26f, cy - h * 0.26f, h * 0.52f, h * 0.52f);
                        break;
                    case "more":
                    {
                        float d = Math.Max(2.4f, h * 0.24f);
                        for (int k = -1; k <= 1; k++) g.FillEllipse(br, cx + k * h * 0.42f - d / 2f, cy - d / 2f, d, d);
                        break;
                    }
                    case "undo":
                    {
                        var rr = new RectangleF(cx - h * 0.5f, cy - h * 0.45f, h * 1.0f, h * 0.9f);
                        g.DrawArc(pen, rr, 200, 250);
                        float ax = cx - h * 0.47f, ay = cy - h * 0.15f;
                        g.DrawLine(pen, ax, ay, ax - h * 0.05f, ay - h * 0.42f);
                        g.DrawLine(pen, ax, ay, ax + h * 0.36f, ay - h * 0.12f);
                        break;
                    }
                    case "search":
                    {
                        float rr0 = h * 0.36f;
                        g.DrawEllipse(pen, cx - h * 0.18f - rr0, cy - h * 0.12f - rr0, rr0 * 2, rr0 * 2);
                        g.DrawLine(pen, cx + h * 0.08f, cy + h * 0.14f, cx + h * 0.42f, cy + h * 0.46f);
                        break;
                    }
                    case "redo":
                    {
                        var rr = new RectangleF(cx - h * 0.5f, cy - h * 0.45f, h * 1.0f, h * 0.9f);
                        g.DrawArc(pen, rr, -20, -250);
                        float ax = cx + h * 0.47f, ay = cy - h * 0.15f;
                        g.DrawLine(pen, ax, ay, ax + h * 0.05f, ay - h * 0.42f);
                        g.DrawLine(pen, ax, ay, ax - h * 0.36f, ay - h * 0.12f);
                        break;
                    }
                    case "share":
                    {
                        float r0 = h * 0.17f;
                        var a1 = new PointF(cx + h * 0.42f, cy - h * 0.45f);
                        var a2 = new PointF(cx - h * 0.42f, cy);
                        var a3 = new PointF(cx + h * 0.42f, cy + h * 0.45f);
                        g.DrawLine(pen, a2, a1);
                        g.DrawLine(pen, a2, a3);
                        foreach (var q in new[] { a1, a2, a3 }) g.FillEllipse(br, q.X - r0, q.Y - r0, r0 * 2, r0 * 2);
                        break;
                    }
                    case "trash":
                        g.DrawLine(pen, cx - h * 0.78f, cy - h * 0.52f, cx + h * 0.78f, cy - h * 0.52f);
                        g.DrawLine(pen, cx - h * 0.26f, cy - h * 0.82f, cx + h * 0.26f, cy - h * 0.82f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - h * 0.56f, cy - h * 0.52f), new PointF(cx - h * 0.44f, cy + h * 0.85f),
                            new PointF(cx + h * 0.44f, cy + h * 0.85f), new PointF(cx + h * 0.56f, cy - h * 0.52f)
                        });
                        break;
                    case "expand":   // two corners pointing out: opens bigger
                    {
                        float a = h * 0.7f, k = h * 0.35f;
                        g.DrawLines(pen, new[] { new PointF(cx + a - k, cy - a), new PointF(cx + a, cy - a), new PointF(cx + a, cy - a + k) });
                        g.DrawLines(pen, new[] { new PointF(cx - a, cy + a - k), new PointF(cx - a, cy + a), new PointF(cx - a + k, cy + a) });
                        g.DrawLine(pen, cx + a, cy - a, cx + a * 0.25f, cy - a * 0.25f);
                        g.DrawLine(pen, cx - a, cy + a, cx - a * 0.25f, cy + a * 0.25f);
                        break;
                    }
                    case "play":
                        g.FillPolygon(br, new[] { new PointF(cx - h * 0.45f, cy - h * 0.6f), new PointF(cx + h * 0.6f, cy), new PointF(cx - h * 0.45f, cy + h * 0.6f) });
                        break;
                    case "x":
                        g.DrawLine(pen, cx - h * 0.55f, cy - h * 0.55f, cx + h * 0.55f, cy + h * 0.55f);
                        g.DrawLine(pen, cx - h * 0.55f, cy + h * 0.55f, cx + h * 0.55f, cy - h * 0.55f);
                        break;
                    case "up":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.55f, cy + h * 0.28f), new PointF(cx, cy - h * 0.28f), new PointF(cx + h * 0.55f, cy + h * 0.28f) });
                        break;
                    case "left":
                        g.DrawLines(pen, new[] { new PointF(cx + h * 0.28f, cy - h * 0.55f), new PointF(cx - h * 0.28f, cy), new PointF(cx + h * 0.28f, cy + h * 0.55f) });
                        break;
                    case "right":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.28f, cy - h * 0.55f), new PointF(cx + h * 0.28f, cy), new PointF(cx - h * 0.28f, cy + h * 0.55f) });
                        break;
                    case "cursor":
                        g.DrawPolygon(pen, new[] { new PointF(cx - h * 0.6f, cy - h * 0.85f), new PointF(cx + h * 0.65f, cy + h * 0.05f),
                            new PointF(cx + h * 0.05f, cy + h * 0.2f), new PointF(cx - h * 0.25f, cy + h * 0.85f) });
                        break;
                    case "route":
                    {
                        var pts = new[] { new PointF(cx - h * 0.7f, cy - h * 0.55f), new PointF(cx + h * 0.7f, cy - h * 0.2f), new PointF(cx - h * 0.2f, cy + h * 0.7f) };
                        g.DrawLine(pen, pts[0], pts[1]);
                        g.DrawLine(pen, pts[1], pts[2]);
                        float d = h * 0.48f;
                        foreach (var q in pts) g.FillEllipse(br, q.X - d / 2f, q.Y - d / 2f, d, d);
                        break;
                    }
                    case "check":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.7f, cy), new PointF(cx - h * 0.2f, cy + h * 0.5f), new PointF(cx + h * 0.75f, cy - h * 0.5f) });
                        break;
                    case "clock":
                        g.DrawEllipse(pen, cx - h * 0.85f, cy - h * 0.85f, h * 1.7f, h * 1.7f);
                        g.DrawLines(pen, new[] { new PointF(cx, cy - h * 0.5f), new PointF(cx, cy), new PointF(cx + h * 0.38f, cy + h * 0.22f) });
                        break;
                    case "play":
                        g.FillPolygon(br, new[] { new PointF(cx - h * 0.5f, cy - h * 0.75f), new PointF(cx + h * 0.75f, cy), new PointF(cx - h * 0.5f, cy + h * 0.75f) });
                        break;
                    case "window":
                        g.DrawRectangle(pen, cx - h * 0.85f, cy - h * 0.7f, h * 1.7f, h * 1.4f);
                        g.DrawLine(pen, cx - h * 0.85f, cy - h * 0.3f, cx + h * 0.85f, cy - h * 0.3f);
                        break;
                    case "dice":
                    {
                        g.DrawRectangle(pen, cx - h * 0.78f, cy - h * 0.78f, h * 1.56f, h * 1.56f);
                        float d = Math.Max(2f, h * 0.28f);
                        foreach (var q in new[] { new PointF(cx - h * 0.38f, cy - h * 0.38f), new PointF(cx, cy), new PointF(cx + h * 0.38f, cy + h * 0.38f) })
                            g.FillEllipse(br, q.X - d / 2f, q.Y - d / 2f, d, d);
                        break;
                    }
                    case "hash":
                        g.DrawLine(pen, cx - h * 0.25f, cy - h * 0.8f, cx - h * 0.4f, cy + h * 0.8f);
                        g.DrawLine(pen, cx + h * 0.4f, cy - h * 0.8f, cx + h * 0.25f, cy + h * 0.8f);
                        g.DrawLine(pen, cx - h * 0.75f, cy - h * 0.3f, cx + h * 0.8f, cy - h * 0.3f);
                        g.DrawLine(pen, cx - h * 0.8f, cy + h * 0.3f, cx + h * 0.75f, cy + h * 0.3f);
                        break;
                    case "loop":
                    {
                        var rr = new RectangleF(cx - h * 0.75f, cy - h * 0.6f, h * 1.5f, h * 1.2f);
                        g.DrawArc(pen, rr, 20, 300);
                        float ax = cx + h * 0.72f, ay = cy - h * 0.2f;
                        g.DrawLine(pen, ax, ay, ax + h * 0.12f, ay - h * 0.42f);
                        g.DrawLine(pen, ax, ay, ax - h * 0.36f, ay - h * 0.16f);
                        break;
                    }
                    case "branch":
                        g.DrawLine(pen, cx - h * 0.8f, cy, cx - h * 0.1f, cy);
                        g.DrawLines(pen, new[] { new PointF(cx + h * 0.8f, cy - h * 0.65f), new PointF(cx + h * 0.15f, cy - h * 0.65f), new PointF(cx - h * 0.1f, cy), new PointF(cx + h * 0.15f, cy + h * 0.65f), new PointF(cx + h * 0.8f, cy + h * 0.65f) });
                        break;
                    case "map":
                        g.DrawPolygon(pen, new[] { new PointF(cx - h * 0.85f, cy - h * 0.6f), new PointF(cx - h * 0.3f, cy - h * 0.8f), new PointF(cx + h * 0.3f, cy - h * 0.6f), new PointF(cx + h * 0.85f, cy - h * 0.8f),
                            new PointF(cx + h * 0.85f, cy + h * 0.6f), new PointF(cx + h * 0.3f, cy + h * 0.8f), new PointF(cx - h * 0.3f, cy + h * 0.6f), new PointF(cx - h * 0.85f, cy + h * 0.8f) });
                        g.DrawLine(pen, cx - h * 0.3f, cy - h * 0.8f, cx - h * 0.3f, cy + h * 0.6f);
                        g.DrawLine(pen, cx + h * 0.3f, cy - h * 0.6f, cx + h * 0.3f, cy + h * 0.8f);
                        break;
                    case "chevdown":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.55f, cy - h * 0.28f), new PointF(cx, cy + h * 0.28f), new PointF(cx + h * 0.55f, cy - h * 0.28f) });
                        break;
                    case "warn":
                        g.DrawPolygon(pen, new[] { new PointF(cx, cy - h * 0.85f), new PointF(cx + h * 0.9f, cy + h * 0.7f), new PointF(cx - h * 0.9f, cy + h * 0.7f) });
                        g.DrawLine(pen, cx, cy - h * 0.3f, cx, cy + h * 0.15f);
                        g.FillEllipse(br, cx - w * 0.7f, cy + h * 0.38f, w * 1.4f, w * 1.4f);
                        break;
                    case "pencil":
                        g.DrawPolygon(pen, new[] { new PointF(cx - h * 0.75f, cy + h * 0.75f), new PointF(cx - h * 0.7f, cy + h * 0.3f),
                            new PointF(cx + h * 0.4f, cy - h * 0.8f), new PointF(cx + h * 0.8f, cy - h * 0.4f), new PointF(cx - h * 0.3f, cy + h * 0.7f) });
                        break;
                    case "down":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.55f, cy - h * 0.28f), new PointF(cx, cy + h * 0.28f), new PointF(cx + h * 0.55f, cy - h * 0.28f) });
                        break;
                    case "folder":
                        using (var p = new GraphicsPath())
                        {
                            p.AddLines(new[]
                            {
                                new PointF(cx - h * 0.85f, cy + h * 0.7f), new PointF(cx - h * 0.85f, cy - h * 0.7f),
                                new PointF(cx - h * 0.25f, cy - h * 0.7f), new PointF(cx - h * 0.05f, cy - h * 0.45f),
                                new PointF(cx + h * 0.85f, cy - h * 0.45f), new PointF(cx + h * 0.85f, cy + h * 0.7f)
                            });
                            p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        break;
                    case "image":
                        using (var p = Theme.Round(new RectangleF(cx - h * 0.88f, cy - h * 0.72f, h * 1.76f, h * 1.44f), h * 0.22f))
                            g.DrawPath(pen, p);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - h * 0.62f, cy + h * 0.45f), new PointF(cx - h * 0.18f, cy - h * 0.05f),
                            new PointF(cx + h * 0.12f, cy + h * 0.22f), new PointF(cx + h * 0.32f, cy + h * 0.05f),
                            new PointF(cx + h * 0.62f, cy + h * 0.45f)
                        });
                        g.FillEllipse(br, cx + h * 0.22f, cy - h * 0.48f, h * 0.3f, h * 0.3f);
                        break;
                    case "link":
                    {
                        var st = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(-45);
                        float lw = h * 0.95f, lh = h * 0.62f;
                        using (var p1 = Theme.Round(new RectangleF(-lw - h * 0.12f, -lh / 2f, lw, lh), lh / 2f)) g.DrawPath(pen, p1);
                        using (var p2 = Theme.Round(new RectangleF(h * 0.12f, -lh / 2f, lw, lh), lh / 2f)) g.DrawPath(pen, p2);
                        g.DrawLine(pen, -h * 0.4f, 0, h * 0.4f, 0);
                        g.Restore(st);
                        break;
                    }
                    case "export":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.8f, cy + h * 0.1f), new PointF(cx - h * 0.8f, cy + h * 0.85f), new PointF(cx + h * 0.8f, cy + h * 0.85f), new PointF(cx + h * 0.8f, cy + h * 0.1f) });
                        g.DrawLine(pen, cx, cy + h * 0.4f, cx, cy - h * 0.85f);
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.4f, cy - h * 0.45f), new PointF(cx, cy - h * 0.85f), new PointF(cx + h * 0.4f, cy - h * 0.45f) });
                        break;
                    case "import":
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.8f, cy + h * 0.1f), new PointF(cx - h * 0.8f, cy + h * 0.85f), new PointF(cx + h * 0.8f, cy + h * 0.85f), new PointF(cx + h * 0.8f, cy + h * 0.1f) });
                        g.DrawLine(pen, cx, cy - h * 0.85f, cx, cy + h * 0.4f);
                        g.DrawLines(pen, new[] { new PointF(cx - h * 0.4f, cy), new PointF(cx, cy + h * 0.4f), new PointF(cx + h * 0.4f, cy) });
                        break;
                    case "keyboard":
                    {
                        using (var p1 = Theme.Round(new RectangleF(cx - h * 0.95f, cy - h * 0.6f, h * 1.9f, h * 1.2f), h * 0.2f)) g.DrawPath(pen, p1);
                        float d = Math.Max(1.2f, w * 1.1f);
                        for (int row = 0; row < 2; row++)
                            for (int col = 0; col < 4; col++)
                                g.FillRectangle(br, cx - h * 0.62f + col * h * 0.4f - d / 2f, cy - h * 0.28f + row * h * 0.32f - d / 2f, d, d);
                        g.DrawLine(pen, cx - h * 0.4f, cy + h * 0.33f, cx + h * 0.4f, cy + h * 0.33f);
                        break;
                    }
                    case "record":
                        g.FillEllipse(br, cx - h * 0.55f, cy - h * 0.55f, h * 1.1f, h * 1.1f);
                        break;
                    case "stop":
                        g.FillRectangle(br, cx - h * 0.45f, cy - h * 0.45f, h * 0.9f, h * 0.9f);
                        break;
                    case "chart":
                        g.DrawLine(pen, cx - h * 0.6f, cy + h * 0.8f, cx - h * 0.6f, cy + h * 0.05f);
                        g.DrawLine(pen, cx, cy + h * 0.8f, cx, cy - h * 0.75f);
                        g.DrawLine(pen, cx + h * 0.6f, cy + h * 0.8f, cx + h * 0.6f, cy - h * 0.3f);
                        break;
                    case "save":
                        using (var p = Theme.Round(new RectangleF(cx - h * 0.8f, cy - h * 0.8f, h * 1.6f, h * 1.6f), h * 0.25f))
                            g.DrawPath(pen, p);
                        g.DrawLine(pen, cx - h * 0.35f, cy - h * 0.8f, cx - h * 0.35f, cy - h * 0.3f);
                        g.DrawLine(pen, cx - h * 0.35f, cy - h * 0.3f, cx + h * 0.3f, cy - h * 0.3f);
                        g.DrawLine(pen, cx + h * 0.3f, cy - h * 0.3f, cx + h * 0.3f, cy - h * 0.8f);
                        break;
                }
            }
            g.SmoothingMode = old;
        }

        static PointF P(float cx, float cy, float r, double a)
        {
            return new PointF(cx + (float)(Math.Cos(a) * r), cy + (float)(Math.Sin(a) * r));
        }
    }

    /// <summary>Two-line label: bold title + muted description.</summary>
    public class InfoLabel : SkControl
    {
        public string Title = "", Sub = "";
        /// <summary>Clicking it does something (like flipping the switch on its row).</summary>
        public bool Tappable;
        public override bool Clickable { get { return Tappable; } }

        protected override void Draw(Graphics g)
        {
            float half = Height / 2f;
            Theme.DrawText(g, Title, Theme.F(13f, true), Theme.Fade(Tappable && hover && !Locked ? Theme.Accent2 : Theme.Text, Alpha),
                new RectangleF(0, 0, Width, half + Theme.SF(1)), StringAlignment.Near, StringAlignment.Far);
            Theme.DrawText(g, Sub, Theme.F(11.5f), Theme.Fade(Theme.Muted, Alpha),
                new RectangleF(0, half + Theme.SF(1), Width, half), StringAlignment.Near, StringAlignment.Near);
        }
    }

    /// <summary>Rounded text input with placeholder.</summary>
    public class InputBox : SkControl
    {
        public readonly TextBox Box;
        public string Placeholder = "";
        public event EventHandler Submit;

        public InputBox()
        {
            Box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Track,
                ForeColor = Theme.Text,
                Font = Theme.F(13.5f),
                MaxLength = 60
            };
            Controls.Add(Box);
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var h = Submit; if (h != null) h(this, EventArgs.Empty); }
                else if (e.Control && e.KeyCode == Keys.A) { Box.SelectAll(); e.SuppressKeyPress = true; }
            };
            Box.HandleCreated += (s, e) => { try { Native.SetCueBanner(Box.Handle, Placeholder); } catch { } };
        }

        public override bool Clickable { get { return false; } }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = Theme.S(12);
            Box.Width = Math.Max(10, Width - 2 * pad);
            Box.Left = pad;
            Box.Top = (Height - Box.Height) / 2;
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool glass = Backdrop.Active(this);
            using (var p = Theme.Round(r, glass ? Theme.SF(14) : Theme.SF(10)))
            {
                using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
                Color bc = Box.Focused ? Theme.Accent1 : glass ? Theme.Line : Theme.CardBorder;
                using (var pen = new Pen(bc, Box.Focused ? Theme.SF(1.5f) : 1f)) g.DrawPath(pen, p);
            }
        }
    }

    public interface IWheelTarget { void Wheel(int delta); }

    /// <summary>A control that keeps sizes of its own (beyond its bounds and fonts) and needs to fix them when the app size changes.</summary>
    public interface IRescale { void Rescale(float from, float to); }

    /// <summary>Vertical list of row controls with smooth wheel scrolling and a slim dark scrollbar.</summary>
    /// <summary>A list row that can be picked (Ctrl/Shift click) and dragged by its number.</summary>
    public interface IListRow
    {
        bool Selected { get; set; }
        /// <summary>The drag handle (the number badge), in row coordinates.</summary>
        bool OnHandle(Point p);
    }

    /// <summary>A list row that sits inside blocks: indented, with a colored line per block on its left, maybe folded away.</summary>
    public interface IRailRow
    {
        int Indent { get; }
        Color[] Rails { get; }
        bool Hidden { get; }
    }

    public class ScrollList : Control, IWheelTarget, IRescale
    {
        /// <summary>How far each block level indents its rows (unscaled pixels).</summary>
        public float IndentW = 10;
        int IndentPx { get { return (int)Math.Round(Theme.SF(IndentW)); } }
        static bool IsHidden(Control c) { var r = c as IRailRow; return r != null && r.Hidden; }
        static int IndentOf(Control c) { var r = c as IRailRow; return r == null ? 0 : Math.Max(0, Math.Min(10, r.Indent)); }
        /// <summary>The rows that show (not folded away), in order: row index by slot.</summary>
        List<int> Shown() { var l = new List<int>(rows.Count); for (int i = 0; i < rows.Count; i++) if (!IsHidden(rows[i])) l.Add(i); return l; }
        readonly List<Control> rows = new List<Control>();
        /// <summary>Rows can be dragged to a new place by their number.</summary>
        public bool Reorderable;
        /// <summary>A row was dropped: (from index, to index).</summary>
        public event Action<int, int> Reordered;
        public event EventHandler SelectionChanged;
        readonly SortedSet<int> selected = new SortedSet<int>();
        int anchor = -1;
        int dragRow = -1, dragTo = -1, grabDy, dragStartY;
        bool rowDragging;

        public IEnumerable<int> Selected { get { return selected; } }
        public int SelectedCount { get { return selected.Count; } }

        public void ClearSelection() { if (selected.Count == 0) return; selected.Clear(); anchor = -1; ShowSelection(); }

        public void SelectAll()
        {
            selected.Clear();
            for (int i = 0; i < rows.Count; i++) selected.Add(i);
            ShowSelection();
        }

        public void SetSelection(IEnumerable<int> idx)
        {
            selected.Clear();
            foreach (int i in idx) if (i >= 0 && i < rows.Count) selected.Add(i);
            ShowSelection();
        }

        void ShowSelection()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i] as IListRow;
                if (r != null && r.Selected != selected.Contains(i)) { r.Selected = selected.Contains(i); rows[i].Invalidate(); }
            }
            var h = SelectionChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Ctrl click toggles a row, Shift click picks a range.</summary>
        public void ClickRow(Control row, Keys mods)
        {
            int i = rows.IndexOf(row);
            if (i < 0) return;
            if ((mods & Keys.Shift) != 0 && anchor >= 0)
            {
                if ((mods & Keys.Control) == 0) selected.Clear();
                for (int k = Math.Min(anchor, i); k <= Math.Max(anchor, i); k++) selected.Add(k);
            }
            else if ((mods & Keys.Control) != 0)
            {
                if (!selected.Remove(i)) selected.Add(i);
                anchor = i;
            }
            else
            {
                // a plain click picks just this row (or lets go of it, if it was the only one picked)
                bool only = selected.Count == 1 && selected.Contains(i);
                selected.Clear();
                if (!only) selected.Add(i);
                anchor = i;
            }
            ShowSelection();
        }

        /// <summary>Called by a row when its number is pressed: drag it to move it.</summary>
        public void BeginRowDrag(Control row, Point at)
        {
            if (!Reorderable || rows.Count < 2) return;
            int i = rows.IndexOf(row);
            if (i < 0) return;
            dragRow = i;
            dragTo = i;
            grabDy = at.Y;
            dragStartY = row.Top + at.Y;
            rowDragging = false;
            Capture = true;
        }
        public int RowH = 44, Gap = 6;
        public string EmptyText = "";
        int scroll;
        bool dragging;
        int dragY, dragScroll;

        public ScrollList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public IList<Control> Rows { get { return rows; } }

        public void SetRows(IEnumerable<Control> newRows)
        {
            selected.Clear();
            anchor = -1;
            dragRow = -1;
            rowDragging = false;
            SuspendLayout();
            foreach (var c in rows) { Controls.Remove(c); c.Dispose(); }
            rows.Clear();
            foreach (var c in newRows)
            {
                c.BackColor = BackColor;
                rows.Add(c);
                Controls.Add(c);
            }
            ResumeLayout(false);
            Clamp();
            LayoutRows();
            Invalidate();
        }

        int ShownCount { get { int c = 0; foreach (var r in rows) if (!IsHidden(r)) c++; return c; } }
        int ContentH { get { int c = ShownCount; return c == 0 ? 0 : c * (RowH + Gap) - Gap; } }
        int MaxScroll { get { return Math.Max(0, ContentH - Height); } }
        bool HasBar { get { return MaxScroll > 0; } }
        int BarW { get { return Theme.S(6); } }

        void Clamp() { scroll = Math.Max(0, Math.Min(MaxScroll, scroll)); }

        void LayoutRows()
        {
            int w = Width - (HasBar ? BarW + Theme.S(8) : 0);
            var shown = Shown();
            int dSlot = rowDragging ? shown.IndexOf(dragRow) : -1, tSlot = rowDragging ? Math.Max(0, shown.IndexOf(dragTo)) : -1;
            for (int i = 0; i < rows.Count; i++)
            {
                if (IsHidden(rows[i])) { if (rows[i].Visible) rows[i].Visible = false; continue; }
                if (!rows[i].Visible) rows[i].Visible = true;
                if (rowDragging && i == dragRow) continue;
                int slot = shown.IndexOf(i);
                if (rowDragging && dSlot >= 0)
                {
                    // make room where the dragged row would land
                    if (dSlot < tSlot && slot > dSlot && slot <= tSlot) slot--;
                    else if (dSlot > tSlot && slot >= tSlot && slot < dSlot) slot++;
                }
                int x = IndentOf(rows[i]) * IndentPx;
                rows[i].SetBounds(x, slot * (RowH + Gap) - scroll, Math.Max(Theme.S(120), w - x), RowH);
            }
            var h = Laid; if (h != null) h(this, EventArgs.Empty);
        }

        /// <summary>Rows were folded or unfolded: lay them out again.</summary>
        public void Relayout() { Clamp(); LayoutRows(); Invalidate(); }

        /// <summary>The rows moved (scrolled, dragged or replaced).</summary>
        public event EventHandler Laid;

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); LayoutRows(); }

        float rowL, gapL;   // RowH and Gap in unscaled pixels (worked out the first time the app size changes)

        public void Rescale(float from, float to)
        {
            if (rowL == 0 || (int)Math.Round(rowL * from) != RowH) rowL = RowH / from;
            if ((int)Math.Round(gapL * from) != Gap) gapL = Gap / from;
            RowH = (int)Math.Round(rowL * to);
            Gap = (int)Math.Round(gapL * to);
            scroll = (int)Math.Round(scroll * to / from);
            Clamp();
            LayoutRows();
            Invalidate();
        }

        double wheelRest;

        public void Wheel(int delta)
        {
            int before = scroll;
            int px = WheelMath.Take(ref wheelRest, delta, RowH + Gap);
            if (px == 0) return;   // a small touchpad move: wait for more
            scroll -= px;
            Clamp();
            if (scroll == before)
            {
                wheelRest = 0;
                // the list can't scroll further (or at all): scroll the page around it instead
                for (var p = Parent; p != null; p = p.Parent)
                {
                    var w = p as IWheelTarget;
                    if (w != null) { w.Wheel(delta); return; }
                }
                return;
            }
            LayoutRows();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e) { Wheel(e.Delta); }

        public void ScrollTo(int index)
        {
            if (index < 0 || index >= rows.Count) return;
            var shown = Shown();
            int slot = shown.IndexOf(index);
            if (slot < 0) { slot = shown.Count(k => k < index) - 1; if (slot < 0) return; }
            int top = slot * (RowH + Gap), bottom = top + RowH;
            if (top < scroll) scroll = top;
            else if (bottom > scroll + Height) scroll = bottom - Height;
            else return;
            Clamp();
            LayoutRows();
            Invalidate();
        }

        public void ScrollToEnd() { scroll = MaxScroll; LayoutRows(); Invalidate(); }

        RectangleF Thumb()
        {
            float th = Math.Max(Theme.SF(28), Height * (float)Height / Math.Max(1, ContentH));
            float ty = MaxScroll == 0 ? 0 : scroll * (Height - th) / MaxScroll;
            return new RectangleF(Width - BarW, ty, BarW, th);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.X < Width - BarW - Theme.S(4) && selected.Count > 0 && !rows.Any(r => r.Bounds.Contains(e.Location)))
                ClearSelection();   // click on the empty space below the rows
            if (!HasBar || e.X < Width - BarW - Theme.S(4)) return;
            var t = Thumb();
            if (e.Y < t.Top || e.Y > t.Bottom)
            {
                scroll = (int)((e.Y - t.Height / 2f) * MaxScroll / Math.Max(1f, Height - t.Height));
                Clamp(); LayoutRows(); Invalidate();
            }
            dragging = true; dragY = e.Y; dragScroll = scroll;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragRow >= 0)
            {
                if (!rowDragging && Math.Abs(e.Y - dragStartY) < Theme.S(5)) return;
                if (!rowDragging) { rowDragging = true; rows[dragRow].BringToFront(); Cursor = Cursors.SizeNS; }
                int w = Width - (HasBar ? BarW + Theme.S(8) : 0);
                int y = Math.Max(-RowH / 2, Math.Min(Height - RowH / 2, e.Y - grabDy));
                int x = IndentOf(rows[dragRow]) * IndentPx;
                rows[dragRow].SetBounds(x, y, Math.Max(Theme.S(120), w - x), RowH);
                var shown = Shown();
                int slot = Math.Max(0, Math.Min(shown.Count - 1, (int)Math.Round((y + scroll) / (float)(RowH + Gap))));
                dragTo = shown.Count > 0 ? shown[slot] : dragRow;
                // scroll when dragging near the top or bottom
                if (e.Y < Theme.S(16) && scroll > 0) { scroll = Math.Max(0, scroll - Theme.S(8)); }
                else if (e.Y > Height - Theme.S(16) && scroll < MaxScroll) { scroll = Math.Min(MaxScroll, scroll + Theme.S(8)); }
                LayoutRows();
                return;
            }
            if (!dragging) return;
            float th = Thumb().Height;
            scroll = dragScroll + (int)((e.Y - dragY) * MaxScroll / Math.Max(1f, Height - th));
            Clamp(); LayoutRows(); Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            // read the drop before letting go of the mouse: losing the mouse cancels a drag (OnMouseCaptureChanged)
            int from = dragRow, to = dragTo;
            bool moved = rowDragging;
            dragRow = -1; dragTo = -1; rowDragging = false;
            Capture = false;
            if (from >= 0)
            {
                Cursor = Cursors.Default;
                LayoutRows();
                if (moved && from != to) { var h = Reordered; if (h != null) h(from, to); }
                else if (!moved && from < rows.Count) ClickRow(rows[from], ModifierKeys);
            }
        }

        /// <summary>The colored lines on the left of rows inside blocks: one per block, from its header down to its End.</summary>
        void PaintRails(Graphics g)
        {
            int ip = IndentPx;
            float rw = Math.Max(2f, Theme.SF(3));
            var shown = Shown();
            for (int k = 0; k < shown.Count; k++)
            {
                var c = rows[shown[k]];
                var rr = c as IRailRow;
                if (rr == null || rr.Rails == null || rr.Indent == 0) continue;
                if (rowDragging && shown[k] == dragRow) continue;
                if (c.Bottom < -Gap || c.Top > Height + Gap) continue;
                int next = k + 1 < shown.Count ? IndentOf(rows[shown[k + 1]]) : -1;
                for (int lv = 0; lv < rr.Indent && lv < rr.Rails.Length; lv++)
                {
                    float x = lv * ip + ip / 2f - rw / 2f;
                    float top = c.Top - Gap, bottom = c.Bottom + (next >= lv ? Gap : 0);
                    using (var b = new SolidBrush(Color.FromArgb(200, rr.Rails[lv]))) g.FillRectangle(b, x, top, rw, bottom - top);
                }
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragRow >= 0 && !Capture) { dragRow = -1; rowDragging = false; Cursor = Cursors.Default; LayoutRows(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (!Backdrop.Paint(g, this)) g.Clear(BackColor);
            Theme.Hi(g);
            if (rows.Count == 0 && EmptyText.Length > 0)
                Theme.DrawText(g, EmptyText, Theme.F(12.5f), Theme.Muted, new RectangleF(Theme.SF(20), 0, Width - Theme.SF(40), Height),
                    StringAlignment.Center, StringAlignment.Center, true);
            PaintRails(g);
            if (HasBar)
            {
                var track = new RectangleF(Width - BarW, 0, BarW, Height);
                using (var p = Theme.Round(track, 0)) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
                using (var p = Theme.Round(Thumb(), 0)) using (var b = new SolidBrush(dragging ? Theme.Muted : Theme.Faint)) g.FillPath(b, p);
            }
        }
    }

    /// <summary>Sends mouse-wheel to whatever is under the cursor (scroll lists without clicking them first).</summary>
    class WheelRedirect : IMessageFilter
    {
        /// <summary>Ctrl + wheel over a window: (control under the mouse, wheel delta). Return true when it was used.</summary>
        public static Func<Control, int, bool> CtrlWheel;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;
            long lp = m.LParam.ToInt64();
            var pos = new Point((short)(lp & 0xffff), (short)((lp >> 16) & 0xffff));
            IntPtr h = Native.WindowFromPoint(pos);
            Control c = h == IntPtr.Zero ? null : Control.FromChildHandle(h);
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xffff);
            var zoom = CtrlWheel;
            if (c != null && (m.WParam.ToInt64() & 0x0008) != 0 && zoom != null && zoom(c, delta)) return true;   // MK_CONTROL
            while (c != null && !(c is IWheelTarget)) c = c.Parent;
            if (c == null) return false;
            ((IWheelTarget)c).Wheel(delta);
            return true;
        }
    }
}

namespace AC
{
    /// <summary>Shows a hotkey; click it, then press a new key.</summary>
    public class KeyCapture : SkControl
    {
        int vk;
        bool capturing;
        public Func<int, string> Namer = k => k.ToString();
        public event EventHandler CaptureStarted;

        public int Key { get { return vk; } set { vk = value; Invalidate(); } }
        public bool Capturing { get { return capturing; } set { capturing = value; Invalidate(); } }

        protected override void OnPress(Point p)
        {
            Capturing = true;
            var h = CaptureStarted; if (h != null) h(this, EventArgs.Empty);
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(9)))
            {
                using (var b = new SolidBrush(hover && !Locked ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                using (var pen = new Pen(capturing ? Theme.Accent2 : Theme.CardBorder, capturing ? Theme.SF(1.6f) : 1f)) g.DrawPath(pen, path);
            }
            string t = capturing ? "Press a key..." : Namer(vk);
            Theme.DrawText(g, t, Theme.F(capturing ? 12f : 13f, !capturing), Theme.Fade(capturing ? Theme.Accent2 : Theme.Text, Alpha), r);
        }
    }

    /// <summary>A big number with a small label underneath.</summary>
    public class StatTile : SkControl
    {
        public string Value = "0", Label = "";
        public Color ValueColor = Theme.Text;
        public override bool Clickable { get { return false; } }

        public void Set(string v)
        {
            if (v == Value) return;
            Value = v;
            Invalidate();
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(r, Theme.SF(10)))
            using (var b = new SolidBrush(Theme.Raised))
                g.FillPath(b, path);
            Theme.DrawText(g, Value, Theme.F(Value.Length > 9 ? 15f : 21f, true), ValueColor, new RectangleF(0, Theme.SF(6), Width, Height * 0.58f));
            Theme.DrawText(g, Label, Theme.F(11.5f), Theme.Muted, new RectangleF(0, Height * 0.58f, Width, Height * 0.36f), StringAlignment.Center, StringAlignment.Near);
        }
    }
}

namespace AC
{
    /// <summary>Title bar chip that shows the current theme (its two accent dots and name). Click to switch.</summary>
    public class ThemeChip : SkControl
    {
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, Theme.SF(1), Width - 1f, Height - Theme.SF(2));
            bool glass = Backdrop.Active(this);
            using (var p = Theme.Round(r, r.Height / 2f))
            {
                if (glass) Theme.FillGlassHover(g, p, hover);
                else using (var b = new SolidBrush(hover ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                using (var pen = new Pen(glass ? (hover ? Theme.Fade(Theme.Accent1, 0.55f) : Theme.Line) : Theme.CardBorder, 1f)) g.DrawPath(pen, p);
            }
            float d = Theme.SF(10), cy = r.Y + r.Height / 2f, x = r.X + Theme.SF(9);
            using (var b = new SolidBrush(Theme.Accent1)) Theme.FillDot(g, b, x, cy - d / 2f, d, d);
            var d2 = new RectangleF(x + d * 0.6f, cy - d / 2f, d, d);
            var ring = d2; ring.Inflate(Theme.SF(1.5f), Theme.SF(1.5f));
            using (var b = new SolidBrush(Theme.Bg)) Theme.FillDot(g, b, ring);
            using (var b = new SolidBrush(Theme.Accent2)) Theme.FillDot(g, b, d2);
            string name = Theme.Get(Theme.ThemeIndex).Name;
            float tx = d2.Right + Theme.SF(6);
            Theme.DrawText(g, name, Theme.F(11.5f, true), Theme.Fade(hover ? Theme.Text : Theme.Mix(Theme.Muted, Theme.Text, 0.5f), Alpha),
                new RectangleF(tx, r.Y, r.Right - tx - Theme.SF(18), r.Height), StringAlignment.Near);
            // small down arrow
            float ax = r.Right - Theme.SF(12), a = Theme.SF(3);
            using (var pen = new Pen(Theme.Muted, Theme.SF(1.4f)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(ax - a, cy - a / 2f), new PointF(ax, cy + a / 2f), new PointF(ax + a, cy - a / 2f) });
        }
    }

    /// <summary>Accent colors as a row of gradient dots (the picked one has a ring). Hover shows the name.</summary>
    public class AccentPicker : SkControl
    {
        int sel, hov = -1;
        readonly ToolTip tip = new ToolTip();
        public event EventHandler Changed;
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                value = Math.Max(0, Math.Min(Theme.Accents.Length - 1, value));
                if (sel == value) return;
                sel = value;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                var h = Changed; if (h != null) h(this, EventArgs.Empty);
            }
        }

        float Cell { get { return Width / (float)Theme.Accents.Length; } }
        int At(Point p) { int i = (int)(p.X / Cell); return i >= 0 && i < Theme.Accents.Length ? i : -1; }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Locked && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) { SelectedIndex = sel + (e.KeyCode == Keys.Right ? 1 : -1); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        protected override void OnKeyActivate() { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hov) { hov = i; Invalidate(); tip.SetToolTip(this, i >= 0 ? Theme.Accents[i].Name : null); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPress(Point p) { int i = At(p); if (i >= 0) SelectedIndex = i; }

        protected override void Draw(Graphics g)
        {
            float cell = Cell, d = Math.Min(cell - Theme.SF(8), Height - Theme.SF(10));
            for (int i = 0; i < Theme.Accents.Length; i++)
            {
                var a = Theme.Accents[i];
                var r = new RectangleF(i * cell + (cell - d) / 2f, (Height - d) / 2f, d, d);
                if (i == sel)
                {
                    var ring = r; ring.Inflate(Theme.SF(4), Theme.SF(4));
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(ring, a.A, a.B, 35f))
                    using (var pen = new Pen(b, Theme.SF(2f))) Theme.DrawDot(g, pen, ring);
                }
                else if (i == hov && !Locked)
                {
                    var ring = r; ring.Inflate(Theme.SF(3), Theme.SF(3));
                    using (var pen = new Pen(Theme.Muted, 1f)) Theme.DrawDot(g, pen, ring);
                }
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Fade(a.A, Alpha), Theme.Fade(a.B, Alpha), 35f)) Theme.FillDot(g, b, r);
                using (var b = Segmented.Gloss(r, 50 * Alpha)) Theme.FillDot(g, b, r);
            }
        }
    }
}
