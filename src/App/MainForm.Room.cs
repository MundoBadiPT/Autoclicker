using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The window works like any Windows window: drag an edge or corner to any size, maximize it
    /// (button, double-click the title bar, Win + Up) and Snap it. A bigger window doesn't zoom:
    /// it gives more room. Lists (steps, points, pictures, sessions) get taller, cards get wider
    /// (up to a comfortable width, then the column stays centered). Ctrl + scroll is the zoom.
    /// </summary>
    partial class MainForm
    {
        /// <summary>Extra room beyond the normal 760 x 528 layout, in unscaled pixels.</summary>
        float roomW, roomH;
        /// <summary>The cards' column: its width and its left offset inside a page (unscaled).</summary>
        float colW = 472, colX;
        const float ColBase = 472, ColMax = 760, PageBase = 486, PageH = 408;
        readonly Dictionary<Control, float> grow = new Dictionary<Control, float>();
        readonly HashSet<Control> roomHooked = new HashSet<Control>();
        readonly List<Control> titleRight = new List<Control>();
        IconButton btnMax;
        bool roomBusy, roomQueued, inSizeMove;
        int roomRuns, roomRunsTick;

        static bool OnWindows { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }

        bool RoomActive { get { return roomW > 0.01f || roomH > 0.01f; } }

        /// <summary>Lists that take the extra height (each grows, with the cards around it).</summary>
        IEnumerable<Control> GrowLists()
        {
            return new Control[] { pointList, tileGrid, stepList, sessionList, plList, binList };
        }

        // ---------------- working out where things go ----------------

        /// <summary>Room, column and which cards grow, for the scale 'scale'. Call before placing.</summary>
        void PrepareRoom(float scale)
        {
            if (IsHandleCreated && WindowState == FormWindowState.Maximized)
            {
                roomW = Math.Max(0, ClientSize.Width / scale - W);
                roomH = Math.Max(0, ClientSize.Height / scale - H);
            }
            else if (IsHandleCreated)
            {
                // a zoom can't push the window past the screen: take room away first
                var wa = Screen.FromControl(this).WorkingArea;
                roomW = Math.Max(0, Math.Min(roomW, wa.Width / scale - W));
                roomH = Math.Max(0, Math.Min(roomH, wa.Height / scale - H));
            }
            colW = Math.Min(ColBase + roomW, ColMax);
            colX = (float)Math.Floor((ColBase + roomW - colW) / 2);
            grow.Clear();
            if (roomH <= 0.01f) return;
            foreach (var leaf in GrowLists())
            {
                if (leaf == null) continue;
                // the list grows, and so does every card it sits in, up to its page
                for (Control n = leaf; n != null && n.Parent != null; n = n.Parent)
                {
                    grow[n] = roomH;
                    var p = n.Parent;
                    if (Array.IndexOf(pages, p) >= 0) break;
                    if (p is Page && p.Parent is ScrollPanel) break;
                    if (!(p is Card)) break;
                }
            }
        }

        /// <summary>The place for a control given its own layout (unscaled), with the window's extra room.</summary>
        RectangleF RoomRect(Control c, RectangleF b)
        {
            var p = c.Parent;
            if (p == null) return b;
            if (p == this) return FormRoom(c, b);
            if (!RoomActive) return b;
            if (Array.IndexOf(pages, p) >= 0)
            {
                if (b.Width >= PageBase - 6)
                {
                    // a page-wide scroll area: as wide and tall as the page
                    b.Width += roomW;
                    if (b.Bottom >= PageH - 4) b.Height += roomH;
                    return b;
                }
                float k = colW / ColBase;
                b = new RectangleF(colX + b.X * k, b.Y, b.Width * k, b.Height);
                return Vertical(c, p, b, b.Bottom >= PageH - 4);
            }
            var sp = p is Page ? p.Parent as ScrollPanel : null;
            if (sp != null && sp.Parent != null && Array.IndexOf(pages, sp.Parent) >= 0)
            {
                float k = colW / ColBase;
                b = new RectangleF(b.X * k, b.Y, b.Width * k, b.Height);
                return Vertical(c, p, b, false);
            }
            if (p is Card)
            {
                var lp = Base(p);
                float bw = lp.W, aw = p.Width / Theme.Scale;
                if (lp.Has && Math.Abs(aw - bw) > 0.5f) b = StretchX(c, b, bw, aw, 16);
                return Vertical(c, p, b, false);
            }
            return b;
        }

        /// <summary>Title bar buttons stay on the right, the tabs follow the cards' column, pages fill the window.</summary>
        RectangleF FormRoom(Control c, RectangleF b)
        {
            if (!RoomActive) return b;
            if (titleRight.Contains(c)) { b.X += roomW; return b; }
            if (c == tabs) { float k = colW / ColBase; return new RectangleF(272 + colX, b.Y, b.Width * k, b.Height); }
            if (Array.IndexOf(pages, c) >= 0) { b.Width += roomW; b.Height += roomH; return b; }
            return b;
        }

        /// <summary>Wider card: things spread out across it. Small fixed things (switches, icons) keep their width.</summary>
        static RectangleF StretchX(Control c, RectangleF b, float bw, float aw, float m)
        {
            float k = (aw - 2 * m) / Math.Max(1f, bw - 2 * m);
            Func<float, float> map = x => x <= m ? x : (x >= bw - m ? x + (aw - bw) : m + (x - m) * k);
            float l = map(b.Left), r = map(b.Right);
            if (IsFixedW(c, b))
            {
                // small things side by side (like the undo / redo / find icons) move as one group, keeping their spacing
                float gl = b.Left, gr = b.Right;
                if (c.Parent != null)
                {
                    bool more = true;
                    while (more)
                    {
                        more = false;
                        foreach (Control s in c.Parent.Controls)
                        {
                            if (s == c) continue;
                            var sb = Base(s);
                            if (!sb.Has || !IsFixedW(s, new RectangleF(sb.X, sb.Y, sb.W, sb.H))) continue;
                            if (sb.Y >= b.Bottom || sb.Y + sb.H <= b.Top) continue;
                            if (sb.X + sb.W >= gl - 10 && sb.X + sb.W < gl + 1) { gl = sb.X; more = true; }
                            else if (sb.X <= gr + 10 && sb.X > gr - 1) { gr = sb.X + sb.W; more = true; }
                        }
                    }
                }
                float gw = gr - gl, ml = map(gl), mr = map(gr), gx;
                if (gr >= bw - m - 2) gx = mr - gw;
                else if (gl <= m + 2) gx = ml;
                else gx = (ml + mr) / 2 - gw / 2;
                l = gx + (b.Left - gl);
                r = l + b.Width;
            }
            return new RectangleF(l, b.Y, r - l, b.Height);
        }

        static bool IsFixedW(Control c, RectangleF b) { return c is ToggleSwitch || c is IconButton || b.Width <= 40; }

        /// <summary>A growing list makes its card taller: things under it move down, things beside it get taller too.</summary>
        RectangleF Vertical(Control c, Control p, RectangleF b, bool reachesBottom)
        {
            float g;
            if (grow.TryGetValue(c, out g)) { b.Height += g; return b; }
            float move = 0, stretch = 0;
            bool any = false;
            foreach (Control s in p.Controls)
            {
                if (s == c || !grow.TryGetValue(s, out g)) continue;
                var nb = Base(s);
                if (!nb.Has) continue;
                any = true;
                float nTop = nb.Y, nBottom = nb.Y + nb.H;
                if (b.Top >= nBottom - 1) move = Math.Max(move, g);
                else if (b.Top <= nTop + 1 && b.Bottom >= nBottom - 1) stretch = Math.Max(stretch, g);
            }
            if (!any && reachesBottom) stretch = roomH;
            b.Y += move;
            b.Height += stretch;
            return b;
        }

        /// <summary>Scroll pages: their content follows the column and grows with the lists in it.</summary>
        void PlaceScrollRooms()
        {
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] == null) continue;
                foreach (Control c in pages[i].Controls)
                {
                    var sp = c as ScrollPanel;
                    if (sp == null) continue;
                    float g = 0;
                    foreach (Control card in sp.Content.Controls) { float x; if (grow.TryGetValue(card, out x)) g = Math.Max(g, x); }
                    sp.SetRoom(RoomActive ? colX : 0, RoomActive ? colW : ColBase, g);
                }
            }
        }

        // ---------------- applying it ----------------

        /// <summary>Lays everything out for the window's current size (no zoom change).</summary>
        void ApplyRoom()
        {
            roomQueued = false;
            if (roomBusy || zoomBusy || pages == null || pages[0] == null) return;
            roomBusy = true;
            SuspendLayout();
            var all = new List<Control>();
            try
            {
                CollectRoom(this, all);
                foreach (var c in all) c.SuspendLayout();
                float s = Theme.Scale;
                foreach (var c in all) UpdateBase(c, s);
                PrepareRoom(s);
                foreach (var c in all) Place(c);
                PlaceScrollRooms();
                HookRoom(all);
            }
            catch (Exception ex) { Log.Error(ex, "window room"); }
            finally
            {
                foreach (var c in all) c.ResumeLayout(false);
                ResumeLayout(false);
                roomBusy = false;
            }
            Invalidate(true);
        }

        /// <summary>Everything placed by the room rules: the window's own controls and what's on pages and cards.</summary>
        static void CollectRoom(Control c, List<Control> all)
        {
            foreach (Control ch in c.Controls)
            {
                all.Add(ch);
                if (ch is Page || ch is Card) CollectRoom(ch, all);
                else if (ch is ScrollPanel) CollectRoom(((ScrollPanel)ch).Content, all);   // its content's place is the scroll panel's job
            }
        }

        /// <summary>When code lays out a page or card again, put the room back on top of it.</summary>
        void HookRoom(List<Control> all)
        {
            foreach (var c in all)
                if ((c is Page || c is Card) && roomHooked.Add(c)) c.Layout += (s, e) => QueueRoom();
            foreach (var p in pages) if (p != null && roomHooked.Add(p)) p.Layout += (s, e) => QueueRoom();
        }

        void QueueRoom()
        {
            if (roomBusy || zoomBusy || roomQueued || !IsHandleCreated) return;
            if (!RoomActive && !lastRoomActive) return;
            // never loop: at most a few rounds in a row
            int now = Environment.TickCount;
            if (now - roomRunsTick > 250) { roomRunsTick = now; roomRuns = 0; }
            if (++roomRuns > 6) return;
            roomQueued = true;
            BeginInvoke(new Action(() => { ApplyRoom(); lastRoomActive = RoomActive; }));
        }

        bool lastRoomActive;

        /// <summary>The window was resized (dragged, maximized, snapped): use the new room.</summary>
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (zoomBusy || roomBusy || pages == null || pages[0] == null || WindowState == FormWindowState.Minimized) return;
            float s = Theme.Scale;
            float rw = Math.Max(0, ClientSize.Width / s - W), rh = Math.Max(0, ClientSize.Height / s - H);
            if (Math.Abs(rw - roomW) < 0.01f && Math.Abs(rh - roomH) < 0.01f) return;
            roomW = rw; roomH = rh;
            ApplyRoom();
            lastRoomActive = RoomActive;
            if (btnMax != null) btnMax.Active = WindowState == FormWindowState.Maximized;
            if (!inSizeMove) SaveWindowSize();
        }

        void SaveWindowSize()
        {
            if (cfg == null) return;
            bool max = WindowState == FormWindowState.Maximized;
            if (!max)
            {
                cfg.WinW = (int)Math.Round(W + roomW);
                cfg.WinH = (int)Math.Round(H + roomH);
            }
            cfg.WinMax = max;
            zoomSave.Stop(); zoomSave.Start();
        }

        /// <summary>Before the window shows: the size you left it at.</summary>
        void RestoreWindowSize()
        {
            roomW = Math.Max(0, cfg.WinW - W);
            roomH = Math.Max(0, cfg.WinH - H);
            var wa = Screen.PrimaryScreen.WorkingArea;
            roomW = Math.Max(0, Math.Min(roomW, wa.Width / Theme.Scale - W));
            roomH = Math.Max(0, Math.Min(roomH, wa.Height / Theme.Scale - H));
            MinimumSize = new Size(Theme.S(W), Theme.S(H));
            Size = new Size(Theme.S(W + roomW), Theme.S(H + roomH));
            ApplyRoom();
            lastRoomActive = RoomActive;
        }

        void ToggleMaximize()
        {
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        // ---------------- the window frame ----------------

        const int WM_NCHITTEST = 0x84, WM_NCCALCSIZE = 0x83, WM_ENTERSIZEMOVE = 0x231, WM_EXITSIZEMOVE = 0x232;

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

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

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
                case WM_NCCALCSIZE:
                    // wParam 0 comes first, when the window is made: answer it too, or Windows keeps its own frame
                    if (OnWindows && m.WParam == IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
                    if (OnWindows && m.WParam != IntPtr.Zero)
                    {
                        // no frame: the whole window is ours. Maximized, keep to the screen's work area (not under the taskbar).
                        if (WindowState == FormWindowState.Maximized || IsZoomed(Handle))
                        {
                            var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                            var wa = Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)).WorkingArea;
                            r.Left = wa.Left; r.Top = wa.Top; r.Right = wa.Right; r.Bottom = wa.Bottom;
                            Marshal.StructureToPtr(r, m.LParam, false);
                        }
                        m.Result = IntPtr.Zero;
                        return;
                    }
                    break;
                case WM_ENTERSIZEMOVE:
                    inSizeMove = true;
                    break;
                case WM_EXITSIZEMOVE:
                    inSizeMove = false;
                    base.WndProc(ref m);
                    SaveWindowSize();
                    return;
            }
            base.WndProc(ref m);
        }

        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    }
}
