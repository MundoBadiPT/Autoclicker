using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AC
{
    /// <summary>
    /// Plain words about a session: its key facts for the list, and what differs between two setups
    /// ("Speed: 20 per second → 10 per second"), for the unsaved-changes note and "If you load it".
    /// </summary>
    static class SessionText
    {
        static readonly CultureInfo Cc = CultureInfo.CurrentCulture;

        /// <summary>The kind of run, for the colored icon: 0 Click (follow mouse, fixed spot), 1 Sequence, 2 Image, 3 Macro.</summary>
        public static int Kind(int mode) { return mode == 2 ? 1 : mode == 3 ? 2 : mode == 4 ? 3 : 0; }

        public static string KindName(int mode) { return new[] { "Click", "Sequence", "Image", "Macro" }[Kind(mode)]; }

        public static string KindGlyph(int mode) { return new[] { "cursor", "list", "image", "keyboard" }[Kind(mode)]; }

        /// <summary>Each kind keeps its color in every theme (violet, cyan, amber, pink).</summary>
        public static Color KindColor(int mode)
        {
            switch (Kind(mode))
            {
                case 1: return Color.FromArgb(47, 211, 240);
                case 2: return Color.FromArgb(245, 176, 65);
                case 3: return Color.FromArgb(244, 114, 182);
                default: return Color.FromArgb(169, 147, 255);
            }
        }

        public static string ModeName(int mode)
        {
            switch (mode)
            {
                case 1: return "Fixed spot";
                case 2: return "Sequence";
                case 3: return "Find image";
                case 4: return "Macro";
                default: return "Follow mouse";
            }
        }

        static string Plural(int n, string one, string many) { return n.ToString("#,##0", Cc) + " " + (n == 1 ? one : many); }

        static string PicturesText(Settings s)
        {
            if (!s.ImgEnabledSet) return "all pictures";
            if (s.ImgEnabled.Count == 0) return "no pictures";
            return Plural(s.ImgEnabled.Count, "picture", "pictures");
        }

        /// <summary>"Sequence · 5 points · 10 per second · stops after 30 min"</summary>
        public static string Facts(Settings s)
        {
            var parts = new List<string> { KindName(s.Mode) };
            if (s.Mode == 4)
            {
                parts.Add(s.SlotNames[s.CurSlot]);
                parts.Add(Plural(s.Steps.Count, "step", "steps"));
            }
            else
            {
                if (s.Mode == 3) parts.Add(PicturesText(s));
                else if (s.Mode == 2) parts.Add(Plural(SeqModel.PointCount(s.Points), "point", "points"));
                else if (s.Mode == 1) parts.Add(s.Click.HasArea ? "in an area" : "fixed spot");
                else parts.Add("follows the mouse");
                parts.Add(s.SpeedText());
            }
            string stop = StopText(s);
            if (stop != "none") parts.Add("stops " + stop);
            return string.Join("  ·  ", parts);
        }

        /// <summary>When a run ends by itself: "after 30 min", "after 500 clicks", "none".</summary>
        public static string StopText(Settings s)
        {
            var p = new List<string>();
            if (s.LimitOn) p.Add("after " + s.Limit.ToString("#,##0", Cc) + " clicks");
            if (s.RunForOn) p.Add("after " + s.RunForMin.ToString("0.#", Cc) + " min");
            if (s.StopAtOn && s.StopAt.Length > 0) p.Add("at " + s.StopAt);
            if (s.StopImgOn && s.StopImg.Length > 0) p.Add("when " + s.StopImg + " appears");
            return p.Count == 0 ? "none" : string.Join(", or ", p);
        }

        static string OnOff(bool on) { return on ? "on" : "off"; }

        public static string Names(IEnumerable<string> names)
        {
            var l = names.ToList();
            if (l.Count == 0) return "none";
            return l.Count <= 3 ? string.Join(", ", l) : string.Join(", ", l.Take(3)) + " +" + (l.Count - 3);
        }

        // ---- what differs between two setups ----

        class Group
        {
            public string Label;
            public Func<string, bool> Has;          // does this file key belong to the group?
            public Func<Settings, string> Say;      // the group's value in words
        }

        static bool Is(string k, params string[] keys) { return keys.Contains(k); }

        static int SlotOfKey(string k)
        {
            foreach (var pre in new[] { "slotName", "slotKey", "slotLimits", "slotVars", "slotNote", "slotTag", "slotFav", "slotTrig", "flowPos", "flowMeta", "macro" })
            {
                if (!k.StartsWith(pre, StringComparison.Ordinal)) continue;
                string rest = k.Substring(pre.Length);
                if (rest.Length == 0) return pre == "macro" ? 0 : -1;
                int n;
                if (int.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= Settings.SlotCount) return n - 1;
            }
            return -1;
        }

        static List<Group> Groups()
        {
            var g = new List<Group>
            {
                new Group { Label = "Mode", Has = k => k == "mode", Say = s => ModeName(s.Mode) },
                new Group { Label = "Speed", Has = k => Is(k, "speed", "unit", "speedRangeOn", "speedTo"),
                            Say = s => s.SpeedText() + (s.SpeedRangeOn ? " (random)" : "") },
                new Group { Label = "Click", Has = k => Is(k, "button", "double", "clickKey"),
                            Say = s => s.Click.HasKey ? "key " + Settings.KeyName(s.Click.KeyVk) : new[] { "Left", "Right", "Middle" }[Math.Max(0, Math.Min(2, s.Button))] + (s.Double ? ", double" : "") },
                new Group { Label = "Fixed spot", Has = k => Is(k, "x", "y"), Say = s => s.X < 0 ? "not set" : s.X + ", " + s.Y },
                new Group { Label = "Area", Has = k => k == "clickArea", Say = s => s.Click.HasArea ? s.Click.Area.Width + " x " + s.Click.Area.Height : "off" },
                new Group { Label = "Rhythm", Has = k => k == "clickRhythm", Say = s => new[] { "steady", "bursts", "warm up", "waves" }[s.Click.Rhythm] },
                new Group { Label = "Only click when", Has = k => k == "clickWatch", Say = s => new[] { "always", "color is there", "color appears", "color is gone" }[s.Click.Watch] },
                new Group { Label = "Start key", Has = k => k == "holdKey", Say = s => s.Click.HoldKey ? "hold" : "press" },
                new Group { Label = "Points", Has = k => Is(k, "points", "seqGap", "seqShuffle", "seqOrder", "seqSpeed", "seqName", "seqLib"),
                            Say = s => Plural(SeqModel.PointCount(s.Points), "point", "points") + (s.SeqShuffle ? ", shuffled" : "") },
                new Group { Label = "Pictures on", Has = k => Is(k, "imgOn", "imgEnSet", "imgOff", "imgGroup", "imgOrder"),
                            Say = s => s.ImgEnabledSet ? Names(s.ImgEnabled) : "all" },
                new Group { Label = "Image options", Has = k => k.StartsWith("img", StringComparison.Ordinal),
                            Say = s => new[] { "Exact", "Close", "Loose" }[Math.Max(0, Math.Min(2, s.ImgLevel))] + (s.ImgOnce ? ", once" : ", keeps clicking") },
                new Group { Label = "Stops", Has = k => Is(k, "limitOn", "limit", "runForOn", "runForMin", "stopAtOn", "stopAt", "stopImgOn", "stopImg"), Say = StopText },
                new Group { Label = "Hold", Has = k => Is(k, "holdOn", "holdSec"), Say = s => s.HoldOn ? s.HoldSec.ToString("0.#", Cc) + " s" : "off" },
                new Group { Label = "Start delay", Has = k => k == "startDelay", Say = s => s.StartDelaySec.ToString("0.#", Cc) + " s" },
                new Group { Label = "Human timing", Has = k => Is(k, "humanOn", "humanPct", "humanPx"),
                            Say = s => s.HumanOn ? s.HumanPct.ToString("0", Cc) + "%, " + s.HumanPx.ToString("0", Cc) + " px" : "off" },
                new Group { Label = "Mouse moves", Has = k => k == "glide", Say = s => new[] { "jump", "quick", "natural", "slow" }[Math.Max(0, Math.Min(3, s.Glide))] },
                new Group { Label = "Screens", Has = k => k == "screens", Say = s => s.ScrLayout.Length == 0 ? "not known" : Plural(s.ScrLayout.Split('|').Length, "screen", "screens") },
                new Group { Label = "Breaks", Has = k => Is(k, "breakOn", "breakEvery", "breakFor"),
                            Say = s => s.BreakOn ? s.BreakForMin.ToString("0.#", Cc) + " min every " + s.BreakEveryMin.ToString("0.#", Cc) + " min" : "off" },
                new Group { Label = "Background clicks", Has = k => k == "bgClicks", Say = s => s.BgClicks ? "on" : "off" },
                new Group { Label = "Follow window", Has = k => Is(k, "followWin", "winApp", "winRect"), Say = s => s.FollowWin ? (s.WinApp.Length > 0 ? s.WinApp : "on") : "off" },
                new Group { Label = "Macro used", Has = k => k == "macroSlot", Say = s => s.SlotNames[s.CurSlot] },
                new Group { Label = "Macro timing", Has = k => Is(k, "macroGap", "macroSpeed"),
                            Say = s => s.MacroGapMs.ToString("0", Cc) + " ms between, speed x" + s.MacroSpeed.ToString("0.##", Cc) },
            };
            for (int i = 0; i < Settings.SlotCount; i++)
            {
                int slot = i;
                g.Add(new Group
                {
                    Label = "Macro " + (i + 1),
                    Has = k => SlotOfKey(k) == slot,
                    Say = s => s.SlotNames[slot] + ", " + Plural(s.Slots[slot].Count, "step", "steps")
                });
            }
            return g;
        }

        static Dictionary<string, string> KeyValues(IEnumerable<string> lines)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var l in lines)
            {
                int i = l.IndexOf('=');
                if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
            }
            return d;
        }

        /// <summary>
        /// What changes going from <paramref name="from"/> to <paramref name="to"/>: (what, before, after).
        /// A change the words can't show (a point moved) has "changed" as its after and an empty before.
        /// </summary>
        public static List<string[]> Diff(Settings from, Settings to)
        {
            var a = KeyValues(from.SessionLines());
            var b = KeyValues(to.SessionLines());
            var changed = a.Keys.Union(b.Keys).Where(k =>
            {
                string x, y;
                a.TryGetValue(k, out x); b.TryGetValue(k, out y);
                return (x ?? "") != (y ?? "");
            }).ToList();
            var res = new List<string[]>();
            if (changed.Count == 0) return res;
            var left = new HashSet<string>(changed);
            foreach (var gr in Groups())
            {
                var mine = left.Where(gr.Has).ToList();
                if (mine.Count == 0) continue;
                foreach (var k in mine) left.Remove(k);
                string x = gr.Say(from), y = gr.Say(to);
                if (gr.Label.StartsWith("Macro ", StringComparison.Ordinal) && char.IsDigit(gr.Label[6])) gr.Label = "Macro";
                res.Add(x == y ? new[] { gr.Label, "", "changed" } : new[] { gr.Label, x, y });
            }
            if (left.Count > 0) res.Add(new[] { "Other settings", "", "changed" });
            return res;
        }

        /// <summary>"Speed 10 → 15 per second. Sell turned off." style one-liner of the first few changes.</summary>
        public static string DiffLine(List<string[]> d, int max = 3)
        {
            var parts = d.Take(max).Select(x => x[1].Length == 0 ? x[0] + " changed" : x[0] + ": " + x[1] + " → " + x[2]).ToList();
            if (d.Count > max) parts.Add(Plural(d.Count - max, "more change", "more changes"));
            return string.Join(". ", parts) + ".";
        }
    }
}
