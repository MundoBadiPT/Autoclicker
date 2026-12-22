using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AC
{
    /// <summary>Where the beat grid is right now (for the window: the line that moves over it).</summary>
    class BeatNow
    {
        public int Pattern, Bar, Step;      // which pattern, its place in the song, the step in it
        public int At;                      // Environment.TickCount when the step began
        public double StepMs;               // how long it takes
        public int[] Rows = new int[0];     // what plays on it
    }

    /// <summary>The grid as it plays, a copy that never changes: the window puts a new one in its place while you edit.</summary>
    class BeatSheet
    {
        public readonly SeqMore More;
        readonly Dictionary<int, string> lanes = new Dictionary<int, string>();   // the rows that play, and their lanes
        public BeatSheet(SeqMore more, List<ClickPoint> pts)
        {
            More = more.Clone();
            for (int i = 0; i < pts.Count; i++) if (SeqModel.Plays(pts, i) && !string.IsNullOrEmpty(pts[i].Beat)) lanes[i] = pts[i].Beat;
        }
        public string Lane(int row) { string s; return lanes.TryGetValue(row, out s) ? s : ""; }
    }

    static partial class ClickEngine
    {
        static volatile BeatNow beatNow;
        /// <summary>The step that plays now, null when nothing plays on the beat.</summary>
        public static BeatNow Beat { get { return beatNow; } }

        static volatile BeatSheet beatSheet;   // null = as it was when the run began
        static volatile bool beatLive;
        /// <summary>You changed the grid while it plays: the next step already plays the new one.</summary>
        public static void ChangeBeat(SeqMore more, List<ClickPoint> pts) { if (beatLive && running) beatSheet = new BeatSheet(more, pts); }

        // ---- combos: another sequence, once, on top of the one that runs ----

        class Combo { public string Name; public SeqItem Item; }
        static volatile Combo comboNext;
        static volatile string comboNow;
        /// <summary>The combo that plays right now, on top of the sequence (null = none).</summary>
        public static string ComboName { get { return running ? comboNow : null; } }

        /// <summary>Plays a sequence once on top of the one that runs. False if no sequence runs, or a combo already does.</summary>
        public static bool PlayCombo(SavedSeq q)
        {
            var j = liveJob;
            if (!running || j == null || j.Mode != 2 || j.SeqTest || comboNow != null || comboNext != null) return false;
            var it = SeqModel.Nested(q);
            if (it.Sub.All(b => b.Items.Count == 0)) return false;
            comboNext = new Combo { Name = q.Name, Item = it };
            return true;
        }

        sealed partial class SeqPlayer
        {
            /// <summary>Something the grid holds down: a key or a mouse button, until a step.</summary>
            sealed class Down
            {
                public SeqTrack Track;
                public ClickPoint P;
                public Size Off;
                public long Until;
                public bool Mouse { get { return P.Kind == 0; } }
            }

            readonly List<Down> down = new List<Down>();

            void Push(Down d)
            {
                if (job.Rehearse) return;
                if (!d.Mouse) { if (d.P.Mods != 0) ModKeys(d.P.Mods, false); if (d.P.Vk > 0) Key(d.P.Vk, false); return; }
                uint a, b;
                Buttons(d.P.Button, out a, out b);
                SendMouse(a, 0, 0);
            }

            void Lift(Down d)
            {
                if (job.Rehearse) return;
                if (!d.Mouse) { if (d.P.Vk > 0) Key(d.P.Vk, true); if (d.P.Mods != 0) ModKeys(d.P.Mods, true); return; }
                uint a, b;
                Buttons(d.P.Button, out a, out b);
                SendMouse(b, 0, 0);
            }

            void LiftWhere(Func<Down, bool> which)
            {
                for (int i = down.Count - 1; i >= 0; i--) if (which(down[i])) { var d = down[i]; down.RemoveAt(i); Lift(d); }
            }

            /// <summary>
            /// Plays the grid. Every step starts on time, counted from the first one, so it never drifts away from the
            /// game's rhythm: when something took longer than a step, the steps it covered are left out.
            /// live: the grid you see, so changes to it count at once. times: how often the song plays (0 = until the run ends).
            /// </summary>
            IEnumerable<double> BeatSteps(SeqTrack t, List<SeqItem> items, SeqMore more, bool live, int times)
            {
                double due = Math.Max(t.Next, Now - 1);
                bool any = false;
                long n = 0;                       // steps so far
                t.OnGrid = true;
                if (live && Mine) beatLive = true;
                Func<SeqItem, string> own = it => it.P.Beat ?? "";
                try
                {
                    for (int song = 1; running && (times == 0 || song <= times); song++)
                    {
                        for (int bar = 0; running; bar++)
                        {
                            var sheet = live ? beatSheet : null;
                            var m = sheet != null ? sheet.More : more;
                            if (bar >= m.Song.Length) break;
                            int pattern = m.Song[bar] - 'A';
                            for (int s = 0; running; s++, n++)
                            {
                                sheet = live ? beatSheet : null;
                                if (sheet != null) m = sheet.More;
                                if (s >= m.Steps) break;
                                double step = Math.Max(Beats.MinStep / 4, m.StepMs / speed);
                                LiftWhere(d => d.Track == t && d.Until <= n);
                                var on = items.Where(it => At(sheet, it, own, pattern, s)).ToList();
                                if (Now - due >= step)
                                {
                                    foreach (var it in on) Note(it, x => x.Late++);   // too late for this one: the next step is already due
                                    due += step;
                                    continue;
                                }
                                if (live && Mine) beatNow = new BeatNow { Pattern = pattern, Bar = bar, Step = s, At = Environment.TickCount, StepMs = step, Rows = on.Select(it => it.Index).ToArray() };
                                foreach (var it in on)
                                {
                                    if (!running) break;
                                    int len = Beats.Length(sheet != null ? sheet.Lane(it.Index) : own(it), pattern, m.Steps, s);
                                    any = true;
                                    PlayHit(t, it, song, step, Math.Max(1, on.Count), len, n);
                                }
                                due += step;
                                // Humanize: a bit late at times, but the beat itself stays where it is
                                t.Next = due + Math.Max(0, VaryExact(step) - step) * 0.5;
                                yield return t.Next;
                            }
                        }
                        if (!running) yield break;
                        if (live)
                        {
                            Interlocked.Increment(ref rounds);
                            if (job.MaxRounds > 0 && ClickEngine.Rounds >= job.MaxRounds) { End(EndReason.Limit); yield break; }
                            if (job.SeqGapMs > 0) { due += job.SeqGapMs / speed; LiftWhere(d => d.Track == t); t.Next = due; yield return due; }
                        }
                    }
                    t.Did = any;
                }
                finally
                {
                    t.OnGrid = false;
                    LiftWhere(d => d.Track == t);
                    if (live && Mine) { beatNow = null; beatLive = false; }
                }
            }

            static bool At(BeatSheet sheet, SeqItem it, Func<SeqItem, string> own, int pattern, int step)
            {
                return Beats.At(sheet != null ? sheet.Lane(it.Index) : own(it), pattern, step) == 'x';
            }

            /// <summary>One hit on the grid. It has a share of the step (when several play on it) and never waits for anything.</summary>
            void PlayHit(SeqTrack t, SeqItem it, long round, double step, int share, int len, long n)
            {
                var p = it.P;
                if ((p.Every > 1 && round % p.Every != 0) || !Due(p.EverySec, it.LastAt)) return;
                if (!Lucky(p.Chance) || (p.ColorMode > 0 && !Sees(p))) { Note(it, x => x.Skips++); return; }
                if (p.Kind == 6)
                {
                    if (it.Sub == null || it.Playing) { Note(it, x => x.Skips++); return; }   // it's still at it
                    it.Playing = true;
                    var one = it;
                    Add(false, x => Once(x, one), t);
                    Note(it, x => x.Plays++);
                    return;
                }
                var off = Size.Empty;
                if (p.Finds && !job.Rehearse)
                {
                    Point? got = Look(it) == null ? null : FindIt(it);
                    if (got.HasValue) off = new Size(got.Value);
                    else { Note(it, x => x.Misses++); if (p.FindMiss == 0) return; }
                }
                if (t.Main && Mine) current = it.Index;
                it.LastAt = sw.Elapsed.TotalMilliseconds;
                double room = step / share;
                int settle0 = settle, hold0 = hold;
                settle = (int)Math.Min(30, room * 0.25);
                hold = (int)Math.Max(1, Math.Min(40, room * 0.35));
                keyHold = (int)Math.Max(1, Math.Min(40, room * 0.5));
                double began = Now;
                bool pointer = p.HasSpot, held = len > 1 && (p.Kind == 0 || p.Kind == 1);
                if (pointer) LiftWhere(d => d.Mouse);   // there's one mouse: what it holds is let go of first
                if (p.Kind == 1) LiftWhere(d => !d.Mouse && d.P.Vk == p.Vk);
                if (held)
                {
                    var d = new Down { Track = t, P = p, Off = off, Until = n + len };
                    if (d.Mouse && !job.Rehearse) { var at = SpreadSpot(p, p.X, p.Y); GoTo(Jitter(Follow(at.X, at.Y) + off)); }
                    Push(d);
                    down.Add(d);
                }
                else
                {
                    var q = p;
                    if (p.Kind == 2 || p.Style == 2) { q = p.Clone(); q.HoldMs = (int)Math.Max(p.Kind == 2 ? 80 : 10, p.Kind == 2 ? len * step * 0.8 * speed : Math.Min(p.HoldMs, room * 0.8)); }
                    Act(q, off);
                }
                settle = settle0; hold = hold0; keyHold = 40;
                if (!job.Rehearse) Interlocked.Increment(ref clicks);
                Note(it, x => { x.Plays++; x.TimeMs += Now - began; });
            }

            /// <summary>A sequence that a step of the grid starts: it plays once, next to the grid.</summary>
            IEnumerable<double> Once(SeqTrack t, SeqItem it)
            {
                try { foreach (var d in Nested(t, it, 1)) yield return d; }
                finally { it.Playing = false; }
            }

            // ---- a combo on top ----

            SeqTrack combo;
            double comboFrom;
            readonly List<ClickPoint> comboHeld = new List<ClickPoint>();   // groups that held a key when it began
            bool closing;                                                   // the run is over: nothing goes on after it

            /// <summary>A combo was asked for: it starts now, and everything else waits until it's done.</summary>
            void TakeCombo()
            {
                var c = comboNext;
                if (c == null || !Mine) return;
                comboNext = null;
                if (combo != null) return;
                comboNow = c.Name;
                comboFrom = Now;
                // it plays with nothing held down by the sequence under it
                LiftWhere(d => true);
                for (int i = held.Count - 1; i >= 0; i--) HoldKey(held[i], true);
                comboHeld.AddRange(held);
                held.Clear();
                combo = Add(false, x => Nested(x, c.Item, 1));
                combo.Combo = combo;
                combo.Next = Now;
            }

            /// <summary>The combo is over: the others go on where they were. The grid stays on its beat instead.</summary>
            void ComboDone()
            {
                double took = Now - comboFrom;
                foreach (var x in tracks) if (x.Combo == null) { x.Paused += took; if (!x.OnGrid) x.Next += took; }
                if (!closing) { held.AddRange(comboHeld); foreach (var g in comboHeld) HoldKey(g, false); }
                comboHeld.Clear();
                combo = null;
                if (Mine) comboNow = null;
            }

            // ---- smart waits ----

            /// <summary>
            /// The wait before this point, when the sequence follows the game. If its button isn't there right after the
            /// click before it, the button showing up is the sign to go on: sooner than the wait, or later when the game
            /// is slow. If it was there all along, that says nothing, so the wait stays as you set it.
            /// </summary>
            IEnumerable<double> Pace(SeqTrack t, SeqItem it)
            {
                double until = t.Next, from = Now;
                t.Owes = false;
                bool can = !job.Rehearse && it.P.HasSpot && it.PaceMiss < 2 && until - from > 40 && Look(it) != null;
                if (!can) { yield return until; yield break; }
                bool gone = !There(it);
                if (!gone)
                {
                    // there already. Look once more just before it's due: a menu may be closing over it
                    yield return until;
                    if (!running || There(it)) yield break;
                }
                double last = Math.Max(until, from) + Math.Max(2000, until - from);
                bool seen = false;
                while (running && Now < last)
                {
                    yield return Now + 25;
                    if (!There(it)) continue;
                    yield return Now + 30;   // it's still coming up: a moment for it to settle
                    seen = true;
                    break;
                }
                if (!running) yield break;
                double now = Now;
                if (seen)
                {
                    it.PaceMiss = 0;
                    Note(it, s => { if (now < until) { s.SavedMs += until - now; Interlocked.Add(ref savedMs, (long)(until - now)); } else s.WaitedMs += now - until; });
                }
                else { it.PaceMiss++; Note(it, s => { s.WaitedMs += now - until; }); }   // it never looked like its picture: twice in a row, and it's back to the clock
                t.Next = now;
            }

            /// <summary>Its button is where it should be, and looks like its picture.</summary>
            bool There(SeqItem it)
            {
                if (it.P.Finds) return FindOnce(it) != null;
                var pic = it.Look;
                var usual = Follow(it.P.X, it.P.Y);
                var r = new Rectangle(usual.X - pic.W / 2 - 4, usual.Y - pic.H / 2 - 4, pic.W + 8, pic.H + 8);
                r.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
                if (r.Width < pic.W || r.Height < pic.H) return false;
                if (finder == null) finder = new ImageFinder();
                Point hit; Template which;
                try { return finder.Find(new[] { pic }, r, LookLevel, Exclude, out hit, out which); }
                catch { return false; }   // the screen is locked
            }
        }

        static long savedMs;
        /// <summary>How much waiting the smart waits left out in this run.</summary>
        public static long SavedMs { get { return Interlocked.Read(ref savedMs); } }
    }
}
