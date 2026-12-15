using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// App size: Ctrl + scroll (or Ctrl +/-/0), the size box in Settings, or drag any edge of the window.
    /// Everything is resized in place (no restart): bounds, fonts and the few sizes controls keep themselves.
    /// </summary>
    partial class MainForm
    {
        const int ZoomStep = 5;
        Stepper stepZoom;
        ZoomBadge zoomBadge;
        readonly Timer zoomTimer = new Timer { Interval = 30 };
        readonly Timer zoomSave = new Timer { Interval = 700 };
        float zoomPending;          // scale waiting for zoomTimer (0 = none)
        bool sizing, zoomBusy;
        int wheelAcc;

        void InitZoom()
        {
            WheelRedirect.CtrlWheel = (c, delta) =>
            {
                if (c.FindForm() != this || !Visible) return false;
                wheelAcc += delta;
                int steps = wheelAcc / 120;
                if (steps == 0) return true;
                wheelAcc -= steps * 120;
                ZoomTo(SnapZoom(cfg.UiZoom) + steps * ZoomStep, Cursor.Position);
                return true;
            };
            zoomTimer.Tick += (s, e) =>
            {
                zoomTimer.Stop();
                if (zoomPending > 0) { float sc = zoomPending; zoomPending = 0; ApplyScale(sc, !sizing); }
            };
            zoomSave.Tick += (s, e) => { zoomSave.Stop(); cfg.Save(); };
        }

        static int SnapZoom(int pct) { return (int)Math.Round(pct / (double)ZoomStep) * ZoomStep; }

        /// <summary>Largest size that still fits on the screen the window is on.</summary>
        int MaxZoomHere()
        {
            var wa = Screen.FromControl(this).WorkingArea;
            double fit = Math.Min(wa.Width / (Theme.Dpi * W), wa.Height / (Theme.Dpi * H)) * 100;
            return Math.Max(100, Math.Min(Settings.ZoomMax, (int)Math.Floor(fit)));
        }

        int ClampZoom(int pct) { return Math.Max(Settings.ZoomMin, Math.Min(MaxZoomHere(), pct)); }

        /// <summary>The settings box and the keys use this (the window grows from its top left corner).</summary>
        void SetZoom(int pct) { ZoomTo(pct, null); }

        /// <summary>Changes the app size. around: a screen point that stays put (the mouse, for Ctrl + scroll).</summary>
        void ZoomTo(int pct, Point? around)
        {
            pct = ClampZoom(pct);
            ShowZoomBadge(pct);
            if (pct == cfg.UiZoom) { SyncZoomBox(); return; }   // already this size (or as big as fits on this screen)
            if (Tour.Current != null) { Flash("Finish the tour first, then change the size"); return; }
            float from = Theme.Scale, to = Theme.Dpi * pct / 100f;
            cfg.UiZoom = pct;
            if (around.HasValue && WindowState == FormWindowState.Normal)
            {
                // keep the spot under the mouse where it is
                var m = around.Value;
                float k = to / from;
                zoomAnchor = new Point(m.X - (int)Math.Round((m.X - Left) * k), m.Y - (int)Math.Round((m.Y - Top) * k));
            }
            else zoomAnchor = null;
            zoomPending = to;
            if (!zoomTimer.Enabled) zoomTimer.Start();
            zoomSave.Stop(); zoomSave.Start();
        }

        Point? zoomAnchor;

        void SyncZoomBox()
        {
            if (stepZoom == null || stepZoom.Value == cfg.UiZoom) return;
            bool was = applying;
            applying = true;
            stepZoom.Value = cfg.UiZoom;
            applying = was;
        }

        // ---------------- resizing everything ----------------

        sealed class Logical { public RectangleF R; public Rectangle Last; }
        static readonly ConditionalWeakTable<Control, Logical> logical = new ConditionalWeakTable<Control, Logical>();
        static readonly Dictionary<Type, FieldInfo[]> fontFields = new Dictionary<Type, FieldInfo[]>();

        /// <summary>Puts every control at the new scale. sizeWindow: also set the window's own size (not while you drag its edge).</summary>
        void ApplyScale(float to, bool sizeWindow)
        {
            float from = Theme.Scale;
            if (zoomBusy || Math.Abs(to - from) < 0.0005f) { if (sizeWindow) SnapWindow(); return; }
            zoomBusy = true;
            bool redraw = IsHandleCreated && Visible;
            if (redraw) SetRedraw(false);
            SuspendLayout();
            try
            {
                Theme.Scale = to;
                var all = new List<Control>();
                Collect(this, all);
                foreach (var c in all) c.SuspendLayout();
                foreach (var c in all) ScaleBounds(c, from, to);
                foreach (var c in all) ScaleFonts(c);
                foreach (var c in all) c.ResumeLayout(false);
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    var r = all[i] as IRescale;
                    if (r != null) r.Rescale(from, to);
                }
                // open side windows (step by step, macro as text, big map) follow too
                foreach (Form f in new List<Form>(System.Linq.Enumerable.OfType<Form>(Application.OpenForms)))
                    if (f.Visible && (f is DebugForm || f is MacroTextForm || f is MapForm)) ScaleSideWindow(f, from, to);
                var old = titleIcon;
                titleIcon = Theme.AppBitmap(Theme.S(20));
                if (old != null) old.Dispose();
                if (sizeWindow) SnapWindow();
                RelayoutAfterZoom();
                // the small window and the Settings box are made again at the new size next time
                if (mini != null && !mini.Visible) { mini.Dispose(); mini = null; }
                SyncZoomBox();
            }
            catch (Exception ex) { Log.Error(ex, "app size"); }
            finally
            {
                ResumeLayout(true);
                if (redraw)
                {
                    SetRedraw(true);
                    Invalidate(true);
                    Update();
                }
                zoomBusy = false;
            }
        }

        static void ScaleSideWindow(Form f, float from, float to)
        {
            try
            {
                f.SuspendLayout();
                var all = new List<Control>();
                Collect(f, all);
                foreach (var c in all) ScaleBounds(c, from, to);
                foreach (var c in all) ScaleFonts(c);
                f.ClientSize = new Size((int)Math.Round(f.ClientSize.Width * to / from), (int)Math.Round(f.ClientSize.Height * to / from));
                for (int i = all.Count - 1; i >= 0; i--) { var r = all[i] as IRescale; if (r != null) r.Rescale(from, to); }
                f.ResumeLayout(true);
                f.Invalidate(true);
            }
            catch (Exception ex) { Log.Error(ex, "app size: " + f.GetType().Name); }
        }

        void SetRedraw(bool on)
        {
            try { Native.SendMessage(Handle, 0x000B, on ? (IntPtr)1 : IntPtr.Zero, IntPtr.Zero); }   // WM_SETREDRAW
            catch { }
        }

        static void Collect(Control c, List<Control> all)
        {
            foreach (Control ch in c.Controls) { all.Add(ch); Collect(ch, all); }
        }

        /// <summary>
        /// Bounds are kept in unscaled pixels, so sizing up and down many times never drifts.
        /// If code moved the control since the last size change, its new place is taken as the truth.
        /// </summary>
        static void ScaleBounds(Control c, float from, float to)
        {
            var l = logical.GetValue(c, x => new Logical { Last = new Rectangle(int.MinValue, 0, 0, 0) });
            var b = c.Bounds;
            if (b != l.Last) l.R = new RectangleF(b.X / from, b.Y / from, b.Width / from, b.Height / from);
            var nb = new Rectangle((int)Math.Round(l.R.X * to), (int)Math.Round(l.R.Y * to),
                                   (int)Math.Round(l.R.Width * to), (int)Math.Round(l.R.Height * to));
            c.Bounds = nb;
            l.Last = c.Bounds;
        }

        /// <summary>Swaps every app font a control holds (its Font, and fields like TextFont) for the same font at the new size.</summary>
        static void ScaleFonts(Control c)
        {
            var f = Theme.Rescaled(c.Font);
            if (f != null && !ReferenceEquals(f, c.Font)) c.Font = f;
            foreach (var fi in FontFields(c.GetType()))
            {
                var nf = Theme.Rescaled(fi.GetValue(c) as Font);
                if (nf != null) fi.SetValue(c, nf);
            }
            var ts = c as ToolStrip;
            if (ts != null) foreach (ToolStripItem it in ts.Items) { var nf = Theme.Rescaled(it.Font); if (nf != null) it.Font = nf; }
        }

        static FieldInfo[] FontFields(Type t)
        {
            FieldInfo[] r;
            if (fontFields.TryGetValue(t, out r)) return r;
            var list = new List<FieldInfo>();
            for (var x = t; x != null && x != typeof(Control) && x != typeof(object); x = x.BaseType)
                foreach (var fi in x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (fi.FieldType == typeof(Font) && !fi.IsInitOnly) list.Add(fi);
            return fontFields[t] = list.ToArray();
        }

        /// <summary>Sets the window to exactly the size of the current scale (it keeps its top left, or the zoom anchor).</summary>
        void SnapWindow()
        {
            var size = new Size(Theme.S(W), Theme.S(H));
            var loc = zoomAnchor ?? Location;
            zoomAnchor = null;
            if (ClientSize != size) ClientSize = size;
            // keep the title bar on the screen
            var wa = Screen.FromPoint(new Point(loc.X + Width / 2, loc.Y + Theme.S(20))).WorkingArea;
            loc.X = Math.Max(wa.Left, Math.Min(wa.Right - Width, loc.X));
            loc.Y = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, loc.Y));
            if (Location != loc) Location = loc;
        }

        /// <summary>Lays out the parts whose place depends on what's in them.</summary>
        void RelayoutAfterZoom()
        {
            try { LayoutClickPage(); } catch (Exception ex) { Log.Error(ex, "zoom click"); }
            try { LayoutKeysPage(); } catch (Exception ex) { Log.Error(ex, "zoom keys"); }
            try { LayoutImagePage(); } catch (Exception ex) { Log.Error(ex, "zoom image"); }
            try { LayoutHistory(); } catch (Exception ex) { Log.Error(ex, "zoom history"); }
            try { UpdateIconRow(); } catch (Exception ex) { Log.Error(ex, "zoom icon row"); }   // its icon picture is made at a size
        }

        void ShowZoomBadge(int pct)
        {
            if (zoomBadge == null) return;
            zoomBadge.Show(pct);
        }

        // ---------------- dragging the window's edges ----------------

        const int WM_NCHITTEST = 0x84, WM_SIZING = 0x214, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;

        /// <summary>How close to the edge (in screen pixels) the resize cursor shows. Generous, so it's easy to hit.</summary>
        int EdgeBand { get { return Math.Max(6, Theme.S(7)); } }
        /// <summary>The bottom right corner is a bigger target (it has the grip).</summary>
        int CornerBand { get { return Math.Max(14, Theme.S(18)); } }

        /// <summary>Which edge (HT code) a client point is on, or 0.</summary>
        int EdgeAt(Point p)
        {
            if (WindowState != FormWindowState.Normal) return 0;
            int e = EdgeBand, w = ClientSize.Width, h = ClientSize.Height;
            if (p.X >= w - CornerBand && p.Y >= h - CornerBand) return 17;            // HTBOTTOMRIGHT
            bool l = p.X < e, r = p.X >= w - e, t = p.Y < Math.Max(4, e / 2), b = p.Y >= h - e;
            if (t && l) return 13; if (t && r) return 14; if (b && l) return 16; if (b && r) return 17;
            if (l) return 10; if (r) return 11; if (t) return 12; if (b) return 15;
            return 0;
        }

        /// <summary>For pages that touch the window's edge: let the window handle the edge, so it can be dragged.</summary>
        internal bool OnResizeEdge(Point screen) { return EdgeAt(PointToClient(screen)) != 0; }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_NCHITTEST:
                    base.WndProc(ref m);
                    if (m.Result == (IntPtr)1)   // HTCLIENT
                    {
                        long lp = m.LParam.ToInt64();
                        int hit = EdgeAt(PointToClient(new Point((short)(lp & 0xffff), (short)((lp >> 16) & 0xffff))));
                        if (hit != 0) m.Result = (IntPtr)hit;
                    }
                    return;
                case WM_ENTERSIZEMOVE:
                    sizing = true;
                    break;
                case WM_SIZING:
                    KeepShape(m.WParam.ToInt32(), m.LParam);
                    m.Result = (IntPtr)1;
                    return;
                case WM_EXITSIZEMOVE:
                    sizing = false;
                    base.WndProc(ref m);
                    FinishResize();
                    return;
            }
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>While you drag an edge: keep the window's shape, and between the smallest and largest size.</summary>
        void KeepShape(int edge, IntPtr lp)
        {
            var r = (RECT)Marshal.PtrToStructure(lp, typeof(RECT));
            float baseW = Theme.Dpi * W, baseH = Theme.Dpi * H;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            float k;
            if (edge == 1 || edge == 2) k = w / baseW;                    // left, right
            else if (edge == 3 || edge == 6) k = h / baseH;               // top, bottom
            else k = Math.Max(w / baseW, h / baseH);                      // corners: whichever you pulled further
            k = Math.Max(Settings.ZoomMin / 100f, Math.Min(MaxZoomHere() / 100f, k));
            int nw = (int)Math.Round(baseW * k), nh = (int)Math.Round(baseH * k);
            bool fromLeft = edge == 1 || edge == 4 || edge == 7, fromTop = edge == 3 || edge == 4 || edge == 5;
            if (fromLeft) r.Left = r.Right - nw; else r.Right = r.Left + nw;
            if (fromTop) r.Top = r.Bottom - nh; else r.Bottom = r.Top + nh;
            Marshal.StructureToPtr(r, lp, false);
            int pct = (int)Math.Round(k * 100);
            ShowZoomBadge(pct);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!sizing || zoomBusy || WindowState != FormWindowState.Normal) return;
            // live while dragging: lay the app out at the size the window has now
            zoomPending = ClientSize.Width / (float)W;
            if (!zoomTimer.Enabled) zoomTimer.Start();
        }

        void FinishResize()
        {
            int pct = ClampZoom((int)Math.Round(ClientSize.Width * 100f / (Theme.Dpi * W)));
            bool same = pct == cfg.UiZoom && Math.Abs(Theme.Scale - Theme.Dpi * pct / 100f) < 0.0005f && ClientSize == new Size(Theme.S(W), Theme.S(H));
            if (same && zoomPending == 0) return;   // just moved, not resized
            zoomTimer.Stop();
            zoomPending = 0;
            cfg.UiZoom = pct;
            ApplyScale(Theme.Dpi * pct / 100f, false);
            var size = new Size(Theme.S(W), Theme.S(H));
            if (ClientSize != size) ClientSize = size;
            ShowZoomBadge(pct);
            SyncZoomBox();
            cfg.Save();
        }

        void PaintGrip(Graphics g)
        {
            // a few dots in the bottom right corner: this is where you drag to resize
            float d = Theme.SF(2.2f), gap = Theme.SF(4.2f);
            float x0 = ClientSize.Width - Theme.SF(5), y0 = ClientSize.Height - Theme.SF(5);
            using (var b = new SolidBrush(Theme.Fade(Theme.Faint, 0.9f)))
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j <= i; j++)
                        g.FillRectangle(b, x0 - j * gap - d, y0 - (i - j) * gap - d, d, d);
        }

        /// <summary>Shows the size for a moment in the middle of the title bar.</summary>
        sealed class ZoomBadge : SkControl
        {
            readonly Timer hide = new Timer { Interval = 1400 };
            int pct;
            public ZoomBadge() { Visible = false; hide.Tick += (s, e) => { hide.Stop(); Visible = false; }; }
            protected override void Dispose(bool disposing) { if (disposing) { hide.Stop(); hide.Dispose(); } base.Dispose(disposing); }
            public override bool Clickable { get { return false; } }
            public void Show(int p)
            {
                pct = p;
                Visible = true;
                BringToFront();
                Invalidate();
                hide.Stop(); hide.Start();
            }
            protected override void Draw(Graphics g)
            {
                var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (var path = Theme.Round(r, r.Height / 2f))
                {
                    using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                    using (var pen = new Pen(Theme.Accent2, Theme.SF(1.2f))) g.DrawPath(pen, path);
                }
                Theme.DrawText(g, "Size " + pct + "%", Theme.F(12f, true), Theme.Text, r);
            }
        }
    }
}
