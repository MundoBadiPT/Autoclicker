using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AC
{
    class ClickPoint
    {
        public int X, Y;
        public int Button;   // 0 left, 1 right, 2 middle (click and drag)
        public int ExtraMs;  // extra wait after clicking this point (the least, when WaitMax is bigger)
        public string Name = "";   // "" = "Point N"
        public int Times = 1;      // clicks each time the sequence gets here (a group: plays this many times each round)
        public int Style;          // 0 a normal click (the Click tab's Double click counts), 1 double click, 2 hold
        public int HoldMs = 500;   // Style 2: how long the button (or key) stays down. A drag: how long the drag takes
        public bool Off;           // skipped, but kept
        // ---- v1.38: more kinds of points and smarter rounds ----
        public int Kind;           // 0 click, 1 press a key, 2 drag to X2,Y2, 3 scroll, 4 a group (the points below it, up to the next group), 5 type text, 6 play another sequence
        public int Vk, Mods;       // Kind 1: the key, with 1 Ctrl, 2 Shift, 4 Alt, 8 Win
        public int X2, Y2;         // Kind 2: where the drag ends
        public int Count = 3;      // Kind 3: scroll ticks, down (above 0) or up (below 0)
        public int WaitMax;        // bigger than ExtraMs: each wait is a random time between the two
        public int Every = 1;      // only on every Nth round (rounds N, 2N, 3N...)
        public int Chance = 100;   // only this % of the time
        public int Spread;         // clicks a random spot up to this many pixels away
        public int ColorMode;      // 0 off, 1 wait until the spot is Color, 2 wait until it changes from Color, 3 only if it is Color now, 4 only if it isn't (a group: 1 and 2 play it again and again until then)
        public int Color;          // RGB
        public int ColorWait = 5000;   // give up after this long (0 = wait forever)
        public int ColorMiss;      // when it gives up: 0 skip the point, 1 click anyway, 2 stop the run, 3 start the next round
        public int ColorTol = 36;  // how close a color counts as the same (0-255 per channel)
        public bool Folded;        // a group: its points are folded away in the list
        public string Pic = "";    // its snapshot (PointPics), "" = none
        public bool Grouped;       // in the group above it (the points right under a group that have this set)
        // ---- v1.53 ----
        public int EverySec;       // own clock: at most once every so many seconds (0 = off)
        public string Text = "";   // Kind 5: what it types. Kind 6: the name of the sequence it plays
        // ---- v1.54 ---- (a group also uses Vk and Mods: the key it holds down while it plays)
        public int When;           // 0 every round, in its turn, 1 once at the start, 2 once at the end, 3 alongside: over and over, at the same time as the rest
        public int Play;           // a group: 0 all its points, 1 all of them shuffled, 2 one at random, 3 the next one each time
        public int Find;           // look for its picture first and click there: 0 off, up to this many px around the spot, -1 the whole screen
        public int FindWait = 2000;    // ... keep looking this long (ms)
        public int FindMiss;       // ... when it isn't there: 0 skip the point, 1 click the old spot
        public bool EyeOn;         // the color to watch is at EyeX, EyeY instead of at the point
        public int EyeX, EyeY;
        // ---- v2.1 ----
        public string Beat = "";   // its lane on the beat grid (see Beats), "" = nothing on it

        public bool IsGroup { get { return Kind == 4; } }
        /// <summary>It's at a spot on screen (a group, a key, a text or another sequence isn't).</summary>
        public bool HasSpot { get { return Kind == 0 || Kind == 2 || Kind == 3; } }
        /// <summary>Where it watches for its color.</summary>
        public System.Drawing.Point Eye { get { return EyeOn || IsGroup ? new System.Drawing.Point(EyeX, EyeY) : new System.Drawing.Point(X, Y); } }
        /// <summary>It looks for its picture before it clicks.</summary>
        public bool Finds { get { return Find != 0 && HasSpot && !string.IsNullOrEmpty(Pic); } }
        /// <summary>A group that holds a key down while it plays.</summary>
        public bool Holds { get { return IsGroup && (Vk > 0 || Mods != 0); } }

        public ClickPoint Clone()
        {
            return (ClickPoint)MemberwiseClone();
        }

        /// <summary>
        /// Saved as x,y,button,wait (all that versions before 1.17 read) then times,style,hold,off,name (1.17),
        /// then kind,vk,mods,x2,y2,count,waitMax,every,chance,spread,colorMode,color,colorWait,colorMiss,colorTol,realOff,folded,pic,grouped (1.38),
        /// then everySec,text,kind,off (1.53; kinds older versions don't know are a key point that's off for them),
        /// then when,play,find,findWait,findMiss,eyeOn,eyeX,eyeY,colorMode,off (1.54; start, end and alongside parts are off for older versions),
        /// then the lane on the beat grid (2.1).
        /// Older versions ignore the rest, so a session saved here still opens there. Points they can't do
        /// (keys, drags, scrolls, groups) are saved as off for them, and the real on/off comes later.
        /// </summary>
        public string Save()
        {
            bool ultra = When != 0 || Play != 0 || Find != 0 || EyeOn || ColorMode > 2 || (IsGroup && ColorMode > 0) || !string.IsNullOrEmpty(Beat);
            int offBefore = Off || When != 0 ? 1 : 0;   // versions before 1.54 would play it in its turn, every round
            bool oldOff = offBefore == 1 || Kind != 0;
            var s = X + "," + Y + "," + Button + "," + ExtraMs + "," + Times + "," + Style + "," + HoldMs + "," + (oldOff ? 1 : 0) + ","
                + Convert.ToBase64String(Encoding.UTF8.GetBytes(Name ?? ""));
            bool plain = Kind == 0 && WaitMax <= ExtraMs && Every <= 1 && Chance >= 100 && Spread == 0 && ColorMode == 0 && string.IsNullOrEmpty(Pic) && !Grouped && EverySec == 0 && !ultra;
            if (plain) return s;   // nothing new: keep the line as short as before
            bool newKind = Kind > 4;
            s += "," + (newKind ? 1 : Kind) + "," + Vk + "," + Mods + "," + X2 + "," + Y2 + "," + Count + "," + WaitMax + "," + Every + "," + Chance + "," + Spread
                + "," + (ColorMode > 2 || EyeOn || IsGroup ? 0 : ColorMode) + "," + Color + "," + ColorWait + "," + ColorMiss + "," + ColorTol + "," + (offBefore == 1 || newKind ? 1 : 0) + "," + (Folded ? 1 : 0)
                + "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Pic ?? "")) + "," + (Grouped ? 1 : 0);
            if (!newKind && EverySec == 0 && !ultra) return s;
            s += "," + EverySec + "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Text ?? "")) + "," + Kind + "," + offBefore;
            if (!ultra) return s;
            return s + "," + When + "," + Play + "," + Find + "," + FindWait + "," + FindMiss + "," + (EyeOn ? 1 : 0) + "," + EyeX + "," + EyeY + "," + ColorMode + "," + (Off ? 1 : 0)
                + (string.IsNullOrEmpty(Beat) ? "" : "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Beat)));
        }
    }

    /// <summary>A saved sequence in the session's library: its name, points and round settings.</summary>
    class SavedSeq
    {
        public string Name = "";
        public List<ClickPoint> Points = new List<ClickPoint>();
        public int GapMs, Order;
        public double Speed = 1;
        public SeqMore More = new SeqMore();

        public SavedSeq Clone()
        {
            return new SavedSeq { Name = Name, Points = Points.Select(p => p.Clone()).ToList(), GapMs = GapMs, Order = Order, Speed = Speed, More = More.Clone() };
        }

        /// <summary>One "|" entry: name (base64) ~ gap ~ order ~ speed ~ points (base64 of the points line), then how it plays (2.1).</summary>
        public string Save()
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Name ?? "")) + "~" + GapMs + "~" + Order + "~" + Speed.ToString(CultureInfo.InvariantCulture)
                + "~" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Settings.PointsText(Points)))
                + (More.IsPlain ? "" : "~" + More.Save());
        }

        public static SavedSeq Parse(string e)
        {
            var f = e.Split('~');
            if (f.Length < 5) return null;
            try
            {
                var q = new SavedSeq { Name = Encoding.UTF8.GetString(Convert.FromBase64String(f[0])).Replace("\n", " ").Trim() };
                int n; double d;
                if (int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) q.GapMs = Math.Max(0, Math.Min(3600000, n));
                if (int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) q.Order = Math.Max(0, Math.Min(3, n));
                if (double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out d)) q.Speed = Math.Max(0.1, Math.Min(10, d));
                q.Points = Settings.ParsePoints(Encoding.UTF8.GetString(Convert.FromBase64String(f[4])));
                if (f.Length > 5) q.More = SeqMore.Parse(f[5]);
                if (q.Name.Length == 0) q.Name = "Sequence";
                return q;
            }
            catch { return null; }
        }
    }

    enum StepKind { Press = 0, Hold = 1, Down = 2, Up = 3, Type = 4, Wait = 5, Click = 6, Move = 7, Scroll = 8, Drag = 9, Repeat = 10, WaitColor = 11, WaitImage = 12, If = 13, Counter = 14, FindAny = 15, RunMacro = 16, SetVar = 17, ReadNumber = 18, WaitWindow = 19,
        Block = 20, Branch = 21, End = 22, Jump = 23, Call = 24,   // logic blocks (see Logic.cs)
        Screenshot = 25 }   // saves the screen to the Screenshots folder (Text = name, Button 0 the screen, 1 the window in front)

    /// <summary>One picture's own Find image options. Defaults do what older versions did.</summary>
    class PicOpt
    {
        public int SpotX = -1, SpotY = -1;  // where in the picture to click, in its pixels (-1 = the center)
        public int Action;                  // 0 as the Click tab says, 1 left, 2 right, 3 double, 4 just move there, 5 press a key
        public int Vk;                      // Action 5: the key
        public int Level = -1;              // match level for this picture (-1 = the tab's)
        public int CooldownMs;              // after clicking it, ignore it this long
        public int StableMs;                // it must stay on screen this long before it's clicked
        public System.Drawing.Rectangle Area;   // its own part of the screen to look in (empty = where the tab looks)
        public bool AnySize;                // also finds it drawn 80% to 125% of its size (game UI scale, other screens)

        public bool IsDefault { get { return SpotX < 0 && Action == 0 && Level < 0 && CooldownMs == 0 && StableMs == 0 && Area.IsEmpty && !AnySize; } }
        public PicOpt Clone() { return (PicOpt)MemberwiseClone(); }

        public string Save(string name)
        {
            var I = CultureInfo.InvariantCulture;
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(name)) + "," + SpotX.ToString(I) + "," + SpotY.ToString(I) + "," + Action.ToString(I) + ","
                 + Vk.ToString(I) + "," + Level.ToString(I) + "," + CooldownMs.ToString(I) + "," + StableMs.ToString(I)
                 + (Area.IsEmpty && !AnySize ? "" : "," + Area.X.ToString(I) + "," + Area.Y.ToString(I) + "," + Area.Width.ToString(I) + "," + Area.Height.ToString(I))   // older versions read the first 8
                 + (AnySize ? ",1" : "");
        }

        public static bool TryParse(string s, out string name, out PicOpt o)
        {
            name = null; o = null;
            try
            {
                var f = s.Split(',');
                if (f.Length < 8) return false;
                var I = CultureInfo.InvariantCulture;
                name = Encoding.UTF8.GetString(Convert.FromBase64String(f[0]));
                o = new PicOpt
                {
                    SpotX = int.Parse(f[1], I), SpotY = int.Parse(f[2], I), Action = Math.Max(0, Math.Min(5, int.Parse(f[3], I))),
                    Vk = int.Parse(f[4], I), Level = Math.Max(-1, Math.Min(2, int.Parse(f[5], I))),
                    CooldownMs = Math.Max(0, int.Parse(f[6], I)), StableMs = Math.Max(0, int.Parse(f[7], I))
                };
                int aw, ah, ax, ay;
                if (f.Length >= 12 && int.TryParse(f[8], NumberStyles.Integer, I, out ax) && int.TryParse(f[9], NumberStyles.Integer, I, out ay)
                    && int.TryParse(f[10], NumberStyles.Integer, I, out aw) && int.TryParse(f[11], NumberStyles.Integer, I, out ah) && aw > 0 && ah > 0)
                    o.Area = new System.Drawing.Rectangle(ax, ay, aw, ah);
                o.AnySize = f.Length >= 13 && f[12] == "1";
                return name.Length > 0;
            }
            catch { return false; }
        }
    }

    /// <summary>Find any: one of its pictures, and the step to go to when that one shows up (0 = carry on).</summary>
    class Branch
    {
        public string Name = "";
        public int Target;        // step number (1 = first), 0 = the next step
        public string Goto = "";  // the note of that step (follows it when steps move)
        public Branch Clone() { return new Branch { Name = Name, Target = Target, Goto = Goto }; }
    }

    /// <summary>One step of a keyboard macro.</summary>
    class MacroStep
    {
        public StepKind Kind;
        public int Vk;          // key (Press / Hold / Down / Up)
        public int Mods;        // 1 Ctrl, 2 Shift, 4 Alt, 8 Win
        public int Ms;          // Hold / Wait length, Click hold (0 = normal), Drag length, Wait-for-color time limit (0 = no limit)
        public int Button;      // Click / Drag: 0 left, 1 right, 2 middle.  Scroll: 0 down, 1 up.  Wait for color: 0 becomes, 1 changes from
        public string Text = "";
        public bool At;         // Click: at a spot (X, Y) instead of the mouse.  Move / Drag / Wait for color: spot is set
        public int X, Y, X2, Y2;  // spot (Drag: from X,Y to X2,Y2)
        public int Count;       // Scroll: ticks.  Repeat: times in total
        public int Target;      // Repeat: go back to this step number (1 = first)
        public int Color;       // Wait for color / If color: RGB
        public int Ms2;         // Wait: random up to this (when bigger than Ms)
        /// <summary>Turned off: the run skips it (kept in the list). Else / End rows of a block are never off
        /// (only the block's first row has a switch), so an old "off" on them is ignored.</summary>
        public bool Off { get { return off && HasSwitch; } set { off = value; } }
        bool off;
        /// <summary>It can be turned off on its own (not an Else / End row of a block).</summary>
        public bool HasSwitch { get { return Kind != StepKind.Branch && Kind != StepKind.End; } }
        public string Note = "";  // short label shown on the step
        /// <summary>While a recording is turned into steps: the look under this click (1 and up), 0 = none. Not saved.</summary>
        public int RecLook;
        public string Goto = "";  // Repeat / If / Counter: the note of the step to go to (follows it when steps move)
        // Wait for image: Text = image name, Button 0 appears / 1 disappears, Count 1 = click it when found, Ms = time limit
        // If: Button 0 image is on screen / 1 image isn't / 2 pixel is color / 3 pixel isn't, Target = go to step, image in Text or pixel in X,Y,Color
        // Find any: Text = its pictures (see Branches), Count 1 = click the one found, Ms = give up after (0 = never)
        // Run macro: Count = which macro (0 = Macro 1), played once from the top, then the next step
        // Set: Text = "gold = gold + 10" (see Vars).  If with Button 4: Text = a condition like "hp < 30"
        // Read number: X,Y,X2,Y2 = screen area (At = set), Text = variable name, Button 0 first number / 1 "45/150" as a percent
        // Window: Text = its title (or part of it) or program name, Button 0 wait for it / 1 wait, then bring it to the front / 2 bring it to the front if it's open, Ms = time limit

        public MacroStep Clone()
        {
            return new MacroStep { Kind = Kind, Vk = Vk, Mods = Mods, Ms = Ms, Button = Button, Text = Text, At = At,
                X = X, Y = Y, X2 = X2, Y2 = Y2, Count = Count, Target = Target, Color = Color, Ms2 = Ms2, Off = Off, Note = Note, Goto = Goto };
        }

        public bool NeedsKey { get { return Kind == StepKind.Press || Kind == StepKind.Hold || Kind == StepKind.Down || Kind == StepKind.Up; } }
        public bool NeedsSpot { get { return Kind == StepKind.Move || Kind == StepKind.Drag || Kind == StepKind.WaitColor || Kind == StepKind.ReadNumber || (Kind == StepKind.If && (Button == 2 || Button == 3)); } }
        /// <summary>If step that checks variables ("hp &lt; 30") instead of the screen.</summary>
        public bool IsMathIf { get { return Kind == StepKind.If && Button == 4; } }
        public bool NeedsImage { get { return Kind == StepKind.WaitImage || (Kind == StepKind.If && Button < 2); } }
        /// <summary>Find any: its pictures with where each one goes. Stored in Text, one per line: name, tab, step, tab, note.</summary>
        public List<Branch> Branches()
        {
            var list = new List<Branch>();
            if (Kind != StepKind.FindAny || string.IsNullOrEmpty(Text)) return list;
            foreach (var line in Text.Split('\n'))
            {
                var f = line.Split('\t');
                if (f[0].Trim().Length == 0) continue;
                int t = 0;
                if (f.Length > 1) int.TryParse(f[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out t);
                list.Add(new Branch { Name = f[0].Trim(), Target = Math.Max(0, t), Goto = f.Length > 2 ? f[2] : "" });
            }
            return list;
        }

        public void SetBranches(IEnumerable<Branch> list)
        {
            Text = string.Join("\n", list.Where(b => !string.IsNullOrEmpty(b.Name))
                .Select(b => b.Name + "\t" + b.Target.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + (b.Goto ?? "").Replace("\t", " ").Replace("\n", " ")));
        }

        /// <summary>The pictures this step looks for (none for steps that don't use pictures).</summary>
        public IEnumerable<string> Pictures()
        {
            if (NeedsImage) return string.IsNullOrEmpty(Text) ? new string[0] : new[] { Text };
            if (Kind == StepKind.FindAny) return Branches().Select(b => b.Name);
            if (Logic.HasCond(this)) return Logic.CondPictures(Text);
            if (Places.HasLook(this)) return Logic.CondPictures(Goto);
            if (Kind == StepKind.Branch && Button == (int)BranchType.Case && X == 1) return string.IsNullOrEmpty(Text) ? new string[0] : new[] { Text };
            if (ClicksPicture) return new[] { Text };
            return new string[0];
        }

        /// <summary>A Click recorded by meaning: it clicks its picture (Text) near its spot, or the spot when it isn't seen.
        /// Older versions just click the spot.</summary>
        public bool ClicksPicture { get { return Kind == StepKind.Click && At && !string.IsNullOrEmpty(Text); } }

        public bool UsesPictures { get { return NeedsImage || Kind == StepKind.FindAny || ClicksPicture || ((Logic.HasCond(this) || Kind == StepKind.Branch || Places.HasLook(this)) && Pictures().Any()); } }

        /// <summary>Steps that go to another step: Repeat, If, Counter.</summary>
        public bool IsJump { get { return Kind == StepKind.Repeat || Kind == StepKind.If || Kind == StepKind.Counter; } }

        /// <summary>The step with this note (first one), or -1.</summary>
        public static int FindNote(IList<MacroStep> steps, string note)
        {
            if (string.IsNullOrEmpty(note)) return -1;
            for (int i = 0; i < steps.Count; i++)
                if (string.Equals(steps[i].Note, note, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>
        /// Jumps that name a step (by its note) get that step's current number. Call after steps were added,
        /// removed or moved, and before a run. A jump whose note is gone keeps its number.
        /// </summary>
        public static void ResolveJumps(IList<MacroStep> steps)
        {
            foreach (var st in steps)
            {
                if (st.Kind == StepKind.FindAny)
                {
                    var bs = st.Branches();
                    bool ch = false;
                    foreach (var b in bs)
                    {
                        if (string.IsNullOrEmpty(b.Goto)) continue;
                        int k = FindNote(steps, b.Goto);
                        if (k >= 0 && b.Target != k + 1) { b.Target = k + 1; ch = true; }
                    }
                    if (ch) st.SetBranches(bs);
                    continue;
                }
                if (!st.IsJump || string.IsNullOrEmpty(st.Goto)) continue;
                int i = FindNote(steps, st.Goto);
                if (i >= 0) st.Target = i + 1;
            }
        }

        /// <summary>Jumps remember the note of the step they point to, so they follow it when steps move.</summary>
        public static void BindJumps(IList<MacroStep> steps)
        {
            foreach (var st in steps)
            {
                if (st.Kind == StepKind.FindAny)
                {
                    var bs = st.Branches();
                    foreach (var b in bs) b.Goto = b.Target >= 1 && b.Target <= steps.Count ? steps[b.Target - 1].Note ?? "" : "";
                    st.SetBranches(bs);
                    continue;
                }
                if (!st.IsJump) continue;
                st.Goto = st.Target >= 1 && st.Target <= steps.Count ? steps[st.Target - 1].Note ?? "" : "";
            }
        }

        /// <summary>A step's note was renamed: jumps that named it follow the new name.</summary>
        public static void RenameNote(IList<MacroStep> steps, string from, string to)
        {
            if (string.IsNullOrEmpty(from)) return;
            foreach (var st in steps)
            {
                if (st.IsJump && string.Equals(st.Goto, from, StringComparison.OrdinalIgnoreCase)) st.Goto = to ?? "";
                if (st.Kind == StepKind.FindAny)
                {
                    var bs = st.Branches();
                    foreach (var b in bs) if (string.Equals(b.Goto, from, StringComparison.OrdinalIgnoreCase)) b.Goto = to ?? "";
                    st.SetBranches(bs);
                }
            }
        }

        public static string ModsText(int mods)
        {
            var parts = new List<string>();
            if ((mods & 1) != 0) parts.Add("Ctrl");
            if ((mods & 2) != 0) parts.Add("Shift");
            if ((mods & 4) != 0) parts.Add("Alt");
            if ((mods & 8) != 0) parts.Add("Win");
            return string.Join(" + ", parts);
        }

        public static string KeyText(int vk, int mods)
        {
            if (vk <= 0) return "Pick a key";
            string m = ModsText(mods);
            return (m.Length > 0 ? m + " + " : "") + Settings.KeyName(vk);
        }
    }

    /// <summary>
    /// A macro that starts by itself: when a window opens, a picture shows up on screen, or at a time of day.
    /// It fires once each time it becomes true (the window has to close, or the picture go away, before it fires again).
    /// </summary>
    class SlotTrigger
    {
        public int Kind;          // 0 none, 1 window opens, 2 picture appears, 3 at a time of day
        public string Value = ""; // window title / app, picture name, or "18:00"
        public bool IsNone { get { return Kind == 0 || string.IsNullOrWhiteSpace(Value); } }
        public SlotTrigger Clone() { return new SlotTrigger { Kind = Kind, Value = Value }; }
        public string Save() { return Kind + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Value ?? "")); }
        public static SlotTrigger Parse(string v)
        {
            var t = new SlotTrigger();
            try
            {
                int bar = v.IndexOf('|');
                int k;
                if (bar > 0 && int.TryParse(v.Substring(0, bar), NumberStyles.Integer, CultureInfo.InvariantCulture, out k))
                {
                    t.Kind = Math.Max(0, Math.Min(3, k));
                    t.Value = Encoding.UTF8.GetString(Convert.FromBase64String(v.Substring(bar + 1)));
                }
            }
            catch { t = new SlotTrigger(); }
            return t;
        }
        public string Text()
        {
            if (IsNone) return "Off";
            return Kind == 1 ? "When \"" + Value + "\" opens" : Kind == 2 ? "When \"" + Value + "\" shows up" : "Every day at " + Value;
        }
    }

    /// <summary>A macro's own run limits. 0 = no limit. The Click tab's limits still count: whichever comes first stops the run.</summary>
    class SlotLimit
    {
        public int Rounds;      // stop after this many rounds
        public double Minutes;  // stop after running this long
        public int Finds;       // stop after this many pictures were found
        public bool IsNone { get { return Rounds <= 0 && Minutes <= 0 && Finds <= 0; } }
        public SlotLimit Clone() { return (SlotLimit)MemberwiseClone(); }

        public string Save()
        {
            var I = CultureInfo.InvariantCulture;
            return Rounds.ToString(I) + "," + Minutes.ToString(I) + "," + Finds.ToString(I);
        }

        public static SlotLimit Parse(string v)
        {
            var l = new SlotLimit();
            var f = (v ?? "").Split(',');
            var I = CultureInfo.InvariantCulture;
            int n; double d;
            if (f.Length > 0 && int.TryParse(f[0], NumberStyles.Integer, I, out n)) l.Rounds = Math.Max(0, Math.Min(10000000, n));
            if (f.Length > 1 && double.TryParse(f[1], NumberStyles.Float, I, out d)) l.Minutes = Math.Max(0, Math.Min(10080, d));
            if (f.Length > 2 && int.TryParse(f[2], NumberStyles.Integer, I, out n)) l.Finds = Math.Max(0, Math.Min(10000000, n));
            return l;
        }

        /// <summary>"stops after 5 rounds or 10 min", "" when there are none.</summary>
        public string Text()
        {
            var parts = new List<string>();
            var c = CultureInfo.CurrentCulture;
            if (Rounds > 0) parts.Add(Rounds.ToString("#,##0", c) + (Rounds == 1 ? " round" : " rounds"));
            if (Minutes > 0) parts.Add(Minutes.ToString("0.#", c) + " min");
            if (Finds > 0) parts.Add(Finds.ToString("#,##0", c) + (Finds == 1 ? " picture found" : " pictures found"));
            return parts.Count == 0 ? "" : "stops after " + string.Join(" or ", parts);
        }
    }

    /// <summary>One entry of the playlist: a session, run for some minutes (0 = until it stops by itself).</summary>
    class PlayItem
    {
        public string Name = "";
        public double Minutes;

        public static List<PlayItem> ParseAll(string v)
        {
            var list = new List<PlayItem>();
            foreach (var part in (v ?? "").Split('|'))
            {
                var f = part.Split(':');
                if (f.Length < 2) continue;
                try
                {
                    string name = Encoding.UTF8.GetString(Convert.FromBase64String(f[0]));
                    double m;
                    double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out m);
                    if (name.Length > 0) list.Add(new PlayItem { Name = name, Minutes = Math.Max(0, Math.Min(1440, m)) });
                }
                catch { }
            }
            return list.Take(30).ToList();
        }

        public static string SaveAll(List<PlayItem> items)
        {
            return string.Join("|", items.Select(i => Convert.ToBase64String(Encoding.UTF8.GetBytes(i.Name)) + ":" + i.Minutes.ToString(CultureInfo.InvariantCulture)));
        }
    }

    class SessionInfo
    {
        public string Name, Path, Summary, Notes = "";
        public bool ScheduleOn;
        public string ScheduleAt = "";
        public int ScheduleDays;
        public string AutoApp;          // process name this session auto-loads with (null = none)
        public DateTime Modified;
        public bool Fav;                // starred: pinned at the top of the list
        public string Tag = "";         // the game it's for (typed by you), "" = none
        public int Mode;
        public string Facts = "";       // "Sequence · 5 points · 10 per second"
        /// <summary>The game chip it goes under: its tag, else the app it auto-loads with.</summary>
        public string Game { get { return Tag.Length > 0 ? Tag : AutoApp ?? ""; } }
    }

    /// <summary>
    /// App settings and named sessions under %APPDATA%\Autoclicker.
    /// A session holds only the clicking setup; app preferences stay in settings.ini.
    /// </summary>
    class Settings
    {
        // ---- session (the clicking setup) ----
        public int Mode = 0;          // 0 follow mouse, 1 fixed spot, 2 sequence, 3 find image
        public int X = -1, Y = -1;
        public int Unit = 0;          // 0 clicks per second, 1 ms delay
        public double Speed = 10;
        public bool SpeedRangeOn = false;        // random speed: each click picks between Speed and SpeedTo
        public double SpeedTo = 8;
        public int Button = 0;
        public bool Double = false;
        public bool LimitOn = false;
        public double Limit = 100;
        public List<ClickPoint> Points = new List<ClickPoint>();
        public int SeqGapMs;        // pause after each round of the sequence
        public bool SeqShuffle;     // a new random order every round (kept for older versions: SeqOrder == 1)
        /// <summary>The order of a round: 0 in order, 1 shuffle, 2 ping-pong (forward, then back), 3 reverse.</summary>
        public int SeqOrder;
        /// <summary>The whole sequence faster or slower (2 = twice as fast), without changing its waits.</summary>
        public double SeqSpeed = 1;
        public SeqMore SeqMore = new SeqMore();   // on the beat, how it waits, its combo key
        /// <summary>The name of the sequence you're using now (its points are Points).</summary>
        public string SeqName = "Main";
        /// <summary>The session's other saved sequences (the library). The one in use isn't in here.</summary>
        public List<SavedSeq> SeqLib = new List<SavedSeq>();
        /// <summary>Which Click tab cards are folded up: 1 click style, 2 start and stop, 4 humanize, 8 game window.</summary>
        public int ClickFolds = 15;
        public int ImgLevel = 1;                 // 0 exact, 1 close, 2 loose
        public bool ImgOnce = true;              // click once per appearance (else keep clicking)
        public bool ImgReturn = true;            // put the mouse back after clicking
        public bool ImgUseArea = false;
        public System.Drawing.Rectangle ImgArea = System.Drawing.Rectangle.Empty;
        public List<string> ImgDisabled = new List<string>();   // legacy: names turned OFF
        public List<string> ImgEnabled = new List<string>();    // names turned ON (new per-session model)
        public bool ImgEnabledSet;                              // true once ImgEnabled is authoritative
        public string ImgGroup = "";                            // selected folder view ("" = All)
        /// <summary>Where Find image looks: "all", "box" (ImgArea), "window" (the window in front) or "screen:N" (Windows' screen number).</summary>
        public string ImgLook = "";
        public List<string> ImgOrder = new List<string>();      // picture names in search order (the first found wins); others follow
        public int ImgScan = 1;                                  // how often to look: 0 fast, 1 normal, 2 light
        public int ImgAfterMs;                                   // wait after clicking a found picture (Click once)
        public bool ImgAll;                                      // click every copy of a found picture, not just the first
        public Dictionary<string, PicOpt> ImgOpts = new Dictionary<string, PicOpt>(StringComparer.OrdinalIgnoreCase);   // per picture (by name)

        public PicOpt Opt(string name) { PicOpt o; return ImgOpts.TryGetValue(name ?? "", out o) ? o : new PicOpt(); }

        public void SetOpt(string name, PicOpt o)
        {
            if (o == null || o.IsDefault) ImgOpts.Remove(name);
            else ImgOpts[name] = o;
        }
        public static readonly int[] ImgScanMs = { 15, 60, 250 };

        public bool IsImgOn(string name) { return ImgEnabledSet ? ImgEnabled.Contains(name) : !ImgDisabled.Contains(name); }

        public void SetImgOn(string name, bool on)
        {
            ImgEnabledSet = true;
            ImgEnabled.Remove(name);
            if (on) ImgEnabled.Add(name);
        }

        /// <summary>One-time switch from the old "disabled list" to the new "enabled list", given every known image name.</summary>
        public void MigrateImgEnabled(IEnumerable<string> allNames)
        {
            if (ImgEnabledSet) return;
            ImgEnabled = allNames.Where(n => !ImgDisabled.Contains(n)).Distinct().ToList();
            ImgEnabledSet = true;
        }
        public bool HoldOn = false;              // hold-click mode
        public double HoldSec = 1;
        public double StartDelaySec = 0;         // extra countdown before starting
        public bool RunForOn = false;
        public double RunForMin = 30;
        public ClickExtras Click = new ClickExtras();   // Click mode: area, rhythm, key, color, run while held
        public bool StopAtOn = false;
        public string StopAt = "18:00";
        public bool HumanOn = false;             // humanize
        public double HumanPct = 15;
        public double HumanPx = 3;
        public int Glide;                        // how the mouse moves to a spot: 0 jumps there, 1 quick, 2 natural, 3 slow (a curved, eased path)
        /// <summary>The screens when the spots were set: "x,y,w,h|..." (primary first). Empty = not known yet.</summary>
        public string ScrLayout = "";
        // macro slots: each session has a library of macros, each with a name and an optional hotkey.
        // Versions before 1.35 read the first 8 (OldSlotCount); later ones are only written when used.
        public const int SlotCount = 30, OldSlotCount = 8;
        public List<MacroStep>[] Slots = Enumerable.Range(0, SlotCount).Select(i => new List<MacroStep>()).ToArray();
        public string[] SlotNames = Enumerable.Range(1, SlotCount).Select(i => "Macro " + i).ToArray();
        public int[] SlotKeys = new int[SlotCount];
        /// <summary>Each macro's variables and the values they start each run with: "hp=100;bag=0".</summary>
        public string[] SlotVars = Enumerable.Repeat("", SlotCount).ToArray();
        /// <summary>Each macro's own run limits (0 = none): stop after this many rounds, minutes or pictures found.</summary>
        public SlotLimit[] SlotLimits = Enumerable.Range(0, SlotCount).Select(i => new SlotLimit()).ToArray();
        /// <summary>Each macro's note (what it does, shown on hover) and tag (a word to group and find it, like "Farming").</summary>
        public string[] SlotNotes = Enumerable.Repeat("", SlotCount).ToArray(), SlotTags = Enumerable.Repeat("", SlotCount).ToArray();
        /// <summary>Starred macros: at the top of the macro list.</summary>
        public bool[] SlotFavs = new bool[SlotCount];
        public const int SlotNoteMax = 200, SlotTagMax = 24;
        /// <summary>Each macro's start-by-itself trigger (empty = none). See <see cref="SlotTrigger"/>.</summary>
        public SlotTrigger[] SlotTrigs = Enumerable.Range(0, SlotCount).Select(i => new SlotTrigger()).ToArray();
        /// <summary>Stuck watchdog: when the screen doesn't change for StuckMin minutes during a run, play macro StuckSlot, then go on.</summary>
        public bool StuckOn;
        public int StuckMin = 5, StuckSlot = -1;

        /// <summary>A macro slot that holds nothing of yours (no steps, name, hotkey, note...): not written to the file.</summary>
        public bool SlotUnused(int i)
        {
            return Slots[i].Count == 0 && SlotKeys[i] == 0 && SlotNames[i] == "Macro " + (i + 1) && string.IsNullOrEmpty(SlotVars[i])
                && SlotLimits[i].IsNone && SlotNotes[i].Length == 0 && SlotTags[i].Length == 0 && !SlotFavs[i] && string.IsNullOrEmpty(FlowPos[i]) && string.IsNullOrEmpty(FlowMeta[i]) && SlotTrigs[i].IsNone;
        }
        /// <summary>Circuit tab: blocks placed by hand in each macro's graph ("count|step:x,y;...", empty = automatic).</summary>
        public string[] FlowPos = Enumerable.Repeat("", SlotCount).ToArray();
        /// <summary>Circuit tab: each macro graph's folded blocks, frames and top-to-bottom places ("count|f=..|v=..|g=..").</summary>
        public string[] FlowMeta = Enumerable.Repeat("", SlotCount).ToArray();
        /// <summary>Circuit tab view: mini map, small blocks, top to bottom, snap to the grid.</summary>
        public bool FlowMini = true, FlowCompact, FlowVertical, FlowSnap = true, FlowPics = true, FlowReplay = true, FlowScreen = true, FlowFilm = true, FlowChart = true;
        public int CurSlot;
        public string Vars0 { get { return SlotVars[CurSlot] ?? ""; } set { SlotVars[CurSlot] = value ?? ""; } }
        /// <summary>The macro being edited and played with Start (the current slot).</summary>
        public List<MacroStep> Steps
        {
            get { return Slots[CurSlot]; }
            set { Slots[CurSlot] = value ?? new List<MacroStep>(); }
        }
        public string Notes = "";                 // session notes
        public bool Fav;                          // (session files) starred in the list
        public string Tag = "";                   // (session files) the game it's for
        public int SesSort;                       // Sessions list order: 0 recent, 1 A to Z, 2 most used
        public bool SesAutoSave;                  // keep the loaded session saved as you change things
        public string CurSession = "";            // the session loaded or saved last (shown in "Now using")
        public List<PlayItem> Playlist = new List<PlayItem>();   // sessions run one after another
        public double PlayGapSec = 5;             // wait between them
        public double PlayRounds = 1;             // times through the list (0 = until you stop it)
        public bool BreakOn;                      // human breaks
        public double BreakEveryMin = 60, BreakForMin = 3;
        public bool FollowWin;                    // spots follow the game window
        public bool BgClicks;                     // clicks and keys go to the game window, the mouse stays free
        // the size the game was drawn at when each picture was captured: "w720" (the linked window was 720 pixels high)
        // or "s1080" (the main screen was). Pictures are resized by the run when it's drawn at another size now.
        public Dictionary<string, string> PicRefs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string WinApp = "";                // its program name
        public System.Drawing.Rectangle WinRect;                 // its inside area when the spots were set
        public bool ScheduleOn;                   // (session files) start at a time
        public string ScheduleAt = "";            // "HH:mm"
        public int ScheduleDays;                  // 0 every day, 1 weekdays, 2 weekends
        public bool StopImgOn;                    // stop the run when a picture appears
        public string StopImg = "";
        public double MacroGapMs = 0;
        public double MacroSpeed = 1;
        public bool PauseAway, Overlay = true;   // PauseAway: only click while the same window stays in front (off: it works everywhere)
        public int OverlayPos = 1;          // 0 top left, 1 top middle, 2 top right
        public int Accent;                  // accent colors
        public const int IconMatch = SavedLook.IconMatch, IconOwn = SavedLook.IconOwn;
        public int IconPick = IconMatch;    // app icon colors: IconMatch follows the theme, 0+ an accent preset, IconOwn your own two colors
        public System.Drawing.Color IconTop = System.Drawing.Color.FromArgb(124, 92, 255), IconBottom = System.Drawing.Color.FromArgb(34, 193, 238);
        public int ThemeIdx;                // whole-app theme
        public int Look;                    // which design these settings have seen (2: the one of 2.0)
        public string LastVersion = "";
        public bool Loaded;                 // the settings file existed

        // ---- app preferences ----
        public int HkStart = 0x75, HkFixed = 0x76, HkAdd = 0x77, HkPause = 0x78;   // F6, F7, F8, F9
        public bool RecordMouse = true;
        public bool Mini;
        public int MiniX = int.MinValue, MiniY = int.MinValue;
        public bool SoundFound = false, SoundDone = false;
        public bool AutoLoad = true;
        public bool AutoUpdate = true;
        public int UpdateEvery;                   // 0 every 30 min, 1 hourly, 2 daily, 3 never
        public bool StopGameClosed;               // stop when the window it started in closes
        public int ThemeAuto;                     // 0 my pick, 1 follow Windows light/dark, 2 light by day (7:00-19:00)
        public string LastUpdateCheck = "";       // UTC time of the last update check
        public int UiZoom = 100;                  // app size (zoom) in percent: Ctrl + scroll or Settings
        public const int ZoomMin = 70, ZoomMax = 250;
        public bool PauseOnTouch = true;          // pause while you use the mouse yourself
        public int HkRecord;                      // quick-record hotkey (0 = none)
        public int HkPicture;                     // capture a picture around the mouse (0 = none)
        public int PicBox = 1;                    // its box: 0 small, 1 medium, 2 large
        public static readonly int[] PicBoxPx = { 48, 96, 160 };
        public int HkSession;                     // load the next saved session (0 = none)
        public string SkipVersion = "";
        public bool BgCheck = true;               // the scheduled task checks for updates while the app is closed
        public string BgNotified = "";           // the version the background check already showed a notification for
        public long StatClicks, StatMs, StatFinds, StatRuns;
        public string StatSince = "";
        public bool OnTop = true;
        public bool Background = true;
        public bool HideWhileClicking = false;
        public bool TrayTipShown = false;
        public bool TutorialSeen = false;
        public int Tours = 0;   // guided tours: 1 Macro invite shown, 2 Image invite shown, 4 Macro tour finished, 8 Image tour finished
        public bool Failsafe = true;
        public bool PointPictures = true;   // take a small picture of each new sequence point's spot
        public bool KeepAwake = true;    // the PC doesn't sleep (and the screen stays on) while a run is going
        public bool MissShots = true;    // a picture wasn't found in time: save what the screen looked like (Misses folder)
        public int OnBattery;            // a laptop unplugged during a run: 0 keep going, 1 pause until it's plugged in, 2 stop
        public bool LowBatteryStop = true;   // stop a run when the battery gets low (10%)
        public bool AutoBackup = true;   // a backup zip in the Backups folder once a day (the last 7 are kept)
        public string LastAutoBackup = "";   // UTC time of the last daily backup
        public bool RapidGuard = true;   // crash guard for very fast runs
        public int Tab = 0;
        public int WinX = int.MinValue, WinY = int.MinValue;
        public int WinW, WinH;                    // window size in unscaled pixels (0 = normal size)
        public bool WinMax;                       // maximized

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Folder
        {
            get { return AppInfo.DataDir; }
        }
        public static string SessionsDir { get { return Path.Combine(Folder, "Sessions"); } }
        /// <summary>Deleted sessions wait here for 30 days (a folder old versions don't look in).</summary>
        public static string BinDir { get { return Path.Combine(SessionsDir, "Recently deleted"); } }
        static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        public static Settings Load()
        {
            var s = early;
            early = null;
            return s ?? LoadFrom(FilePath);
        }

        static Settings early;
        /// <summary>The settings, before the window exists (for the theme and the size). The window's own Load gets the same ones.</summary>
        public static Settings LoadEarly() { return early = LoadFrom(FilePath); }

        public static Settings LoadFrom(string path)
        {
            var s = new Settings();
            bool own = path == FilePath;
            try
            {
                // a file emptied by a crash or power cut: use the copy kept by the last good save
                if (!HasContent(path) && HasContent(path + ".bak")) { Log.Info("Loaded the backup of " + Path.GetFileName(path)); path += ".bak"; }
                if (File.Exists(path)) { s.Parse(File.ReadAllLines(path, Encoding.UTF8)); s.Loaded = true; }
            }
            catch { }
            if (own) s.NewLook();
            return s;
        }

        /// <summary>2.0 comes in Royal. Whoever picked a theme keeps it, only the old standard one makes place (it's still in the list).</summary>
        void NewLook()
        {
            if (Look >= 3) return;
            // a test version of 2.0 kept the icon purple by itself: it follows the theme again
            if (Look == 2 && IconPick == 0) IconPick = IconMatch;
            bool seen = Look == 2;
            Look = 3;
            if (seen || ThemeIdx != 0 || Accent != 0) return;
            ThemeIdx = SavedLook.Standard;
            Accent = Theme.Get(ThemeIdx).Accent;
        }

        static bool HasContent(string path)
        {
            try { return File.Exists(path) && File.ReadAllText(path, Encoding.UTF8).IndexOf('=') >= 0; }
            catch { return false; }
        }

        /// <summary>
        /// Writes the whole file or nothing: the lines go to a temporary file first, which then replaces the old one.
        /// A crash or power cut in the middle can't leave a half-written or empty file. With <paramref name="keepBackup"/>,
        /// the previous version stays next to it as .bak.
        /// </summary>
        public static void SafeWrite(string path, IEnumerable<string> lines, bool keepBackup = false)
        {
            string tmp = path + ".tmp";
            File.WriteAllLines(tmp, lines, Encoding.UTF8);
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, keepBackup ? path + ".bak" : null, true); }
            catch (IOException)
            {
                File.Copy(tmp, path, true);   // some drives don't support Replace
                File.Delete(tmp);
            }
        }

        /// <summary>A setup from text lines (used for the built-in starter sessions).</summary>
        public static Settings FromLines(IEnumerable<string> lines)
        {
            var s = new Settings();
            s.Parse(lines);
            return s;
        }

        bool sawUpdateEvery, sawZoom, sawSeqOrder;

        void Parse(IEnumerable<string> lines)
        {
            ParseLines(lines);
            if (!sawUpdateEvery && !AutoUpdate) UpdateEvery = 3;   // older setting "auto update off" = never
        }

        void ParseLines(IEnumerable<string> lines)
        {
            foreach (var line in lines)
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                int n; double d;
                bool isInt = int.TryParse(v, NumberStyles.Integer, Inv, out n);
                bool isDbl = double.TryParse(v, NumberStyles.Float, Inv, out d);
                // macro, macro2..macro8, slotName1..8, slotKey1..8
                int slot = SlotOf(k, "macro", true);
                if (slot >= 0) { Slots[slot] = ParseSteps(v); continue; }
                slot = SlotOf(k, "slotName", false);
                if (slot >= 0) { if (v.Length > 0) SlotNames[slot] = v.Length > 24 ? v.Substring(0, 24) : v; continue; }
                slot = SlotOf(k, "slotKey", false);
                if (slot >= 0) { if (isInt) SlotKeys[slot] = n; continue; }
                slot = SlotOf(k, "slotVars", false);
                if (slot >= 0) { SlotVars[slot] = v.Length > 2000 ? v.Substring(0, 2000) : v; continue; }
                slot = SlotOf(k, "slotLimits", false);
                if (slot >= 0) { SlotLimits[slot] = SlotLimit.Parse(v); continue; }
                slot = SlotOf(k, "slotNote", false);
                if (slot >= 0) { SlotNotes[slot] = v.Length > SlotNoteMax ? v.Substring(0, SlotNoteMax) : v; continue; }
                slot = SlotOf(k, "slotTag", false);
                if (slot >= 0) { SlotTags[slot] = v.Length > SlotTagMax ? v.Substring(0, SlotTagMax) : v; continue; }
                slot = SlotOf(k, "slotTrig", false);
                if (slot >= 0) { SlotTrigs[slot] = SlotTrigger.Parse(v); continue; }
                slot = SlotOf(k, "slotFav", false);
                if (slot >= 0) { SlotFavs[slot] = v == "1"; continue; }
                slot = SlotOf(k, "flowPos", false);
                if (slot >= 0) { FlowPos[slot] = v.Length > 20000 ? "" : v; continue; }
                slot = SlotOf(k, "flowMeta", false);
                if (slot >= 0) { FlowMeta[slot] = v.Length > 40000 ? "" : v; continue; }
                if (Click.Read(k, v)) continue;
                switch (k)
                {
                    case "mode": if (isInt) Mode = Math.Max(0, Math.Min(4, n)); break;
                    case "macroSlot": if (isInt) CurSlot = Math.Max(0, Math.Min(SlotCount - 1, n)); break;
                    case "notes": Notes = v.Length > 200 ? v.Substring(0, 200) : v; break;
                    case "fav": Fav = v == "1"; break;
                    case "tag": Tag = v.Length > 40 ? v.Substring(0, 40) : v; break;
                    case "sesSort": if (isInt) SesSort = Math.Max(0, Math.Min(2, n)); break;
                    case "sesAutoSave": SesAutoSave = v == "1"; break;
                    case "curSession": CurSession = v; break;
                    case "playlist": Playlist = PlayItem.ParseAll(v); break;
                    case "playGap": if (isDbl) PlayGapSec = Math.Max(0, Math.Min(3600, d)); break;
                    case "playRounds": if (isDbl) PlayRounds = Math.Max(0, Math.Min(999, Math.Round(d))); break;
                    case "stopImgOn": StopImgOn = v == "1"; break;
                    case "stopImg": StopImg = v; break;
                    case "updateEvery": if (isInt) { UpdateEvery = Math.Max(0, Math.Min(3, n)); sawUpdateEvery = true; } break;
                    case "stopWithWindow": StopGameClosed = v == "1"; break;
                    case "themeAuto": if (isInt) ThemeAuto = Math.Max(0, Math.Min(2, n)); break;
                    case "lastUpdateCheck": LastUpdateCheck = v; break;
                    case "uiZoom": if (isInt) { UiZoom = Math.Max(ZoomMin, Math.Min(ZoomMax, n)); sawZoom = true; } break;
                    case "uiScale": if (isInt && !sawZoom) UiZoom = new[] { 100, 115, 130 }[Math.Max(0, Math.Min(2, n))]; break;   // older Normal / Large / Larger
                    case "macroGap": if (isDbl && d >= 0) MacroGapMs = d; break;
                    case "macroSpeed": if (isDbl && d >= 0.1 && d <= 10) MacroSpeed = d; break;
                    // "pauseAway" and "stopGameClosed" (before 1.55.1) aren't read: they were on for everybody, and stopped runs on the desktop
                    case "onlyInFront": PauseAway = v == "1"; break;
                    case "flowMini": FlowMini = v == "1"; break;
                    case "flowCompact": FlowCompact = v == "1"; break;
                    case "flowVertical": FlowVertical = v == "1"; break;
                    case "flowSnap": FlowSnap = v == "1"; break;
                    case "flowPics": FlowPics = v == "1"; break;
                    case "flowChart": FlowChart = v == "1"; break;
                    case "flowFilm": FlowFilm = v == "1"; break;
                    case "flowReplay": FlowReplay = v == "1"; break;
                    case "flowScreen": FlowScreen = v == "1"; break;
                    case "overlay": Overlay = v == "1"; break;
                    case "overlayPos": if (isInt) OverlayPos = Math.Max(0, Math.Min(2, n)); break;
                    case "look": if (isInt) Look = n; break;
                    case "accent": if (isInt) Accent = Math.Max(0, Math.Min(Theme.Accents.Length - 1, n)); break;
                    case "iconPick": if (isInt && (n == IconMatch || n == IconOwn || (n >= 0 && n < Theme.Accents.Length))) IconPick = n; break;
                    case "iconColors": ParseIconColors(v); break;
                    case "theme": if (isInt) ThemeIdx = Math.Max(0, Math.Min(Theme.Themes.Length - 1, n)); break;
                    case "lastVersion": LastVersion = v; break;
                    case "imgLevel": if (isInt) ImgLevel = Math.Max(0, Math.Min(2, n)); break;
                    case "imgOnce": ImgOnce = v == "1"; break;
                    case "imgReturn": ImgReturn = v == "1"; break;
                    case "imgUseArea": ImgUseArea = v == "1"; break;
                    case "imgArea":
                    {
                        var f = v.Split(',');
                        int ax, ay, aw, ah;
                        if (f.Length == 4 && int.TryParse(f[0], NumberStyles.Integer, Inv, out ax) && int.TryParse(f[1], NumberStyles.Integer, Inv, out ay)
                            && int.TryParse(f[2], NumberStyles.Integer, Inv, out aw) && int.TryParse(f[3], NumberStyles.Integer, Inv, out ah))
                            ImgArea = new System.Drawing.Rectangle(ax, ay, aw, ah);
                        break;
                    }
                    case "imgOff": ImgDisabled = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList(); break;
                    case "imgOn": ImgEnabled = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList(); ImgEnabledSet = true; break;
                    case "imgGroup": ImgGroup = v; break;
                    case "imgEnSet": ImgEnabledSet = v == "1"; break;
                    case "imgLook": ImgLook = v; break;
                    case "imgOrder": ImgOrder = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList(); break;
                    case "imgScan": if (isInt) ImgScan = Math.Max(0, Math.Min(2, n)); break;
                    case "imgAfter": if (isInt) ImgAfterMs = Math.Max(0, Math.Min(600000, n)); break;
                    case "imgAll": ImgAll = v == "1"; break;
                    case "imgOpts":
                        ImgOpts.Clear();
                        foreach (var e in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string pn; PicOpt po;
                            if (PicOpt.TryParse(e, out pn, out po)) ImgOpts[pn] = po;
                        }
                        break;
                    case "x": if (isInt) X = n; break;
                    case "y": if (isInt) Y = n; break;
                    case "unit": if (isInt) Unit = n == 1 ? 1 : 0; break;
                    case "speed": if (isDbl && d > 0) Speed = d; break;
                    case "speedRangeOn": SpeedRangeOn = v == "1"; break;
                    case "speedTo": if (isDbl && d > 0) SpeedTo = d; break;
                    case "button": if (isInt) Button = Math.Max(0, Math.Min(2, n)); break;
                    case "double": Double = v == "1"; break;
                    case "limitOn": LimitOn = v == "1"; break;
                    case "limit": if (isDbl && d >= 1) Limit = d; break;
                    case "points": Points = ParsePoints(v); break;
                    case "seqGap": if (isInt) SeqGapMs = Math.Max(0, Math.Min(3600000, n)); break;
                    case "seqShuffle": SeqShuffle = v == "1"; if (!sawSeqOrder) SeqOrder = SeqShuffle ? 1 : 0; break;
                    case "seqOrder": if (isInt) { SeqOrder = Math.Max(0, Math.Min(3, n)); sawSeqOrder = true; SeqShuffle = SeqOrder == 1; } break;
                    case "seqSpeed": if (isDbl) SeqSpeed = Math.Max(0.1, Math.Min(10, d)); break;
                    case "seqMore": SeqMore = SeqMore.Parse(v); break;
                    case "seqName": SeqName = OneLine(v).Length > 0 ? OneLine(v) : "Main"; break;
                    case "seqLib":
                        SeqLib.Clear();
                        foreach (var e in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var sq = SavedSeq.Parse(e);
                            if (sq != null && SeqLib.Count < 50) SeqLib.Add(sq);
                        }
                        break;
                    case "holdOn": HoldOn = v == "1"; break;
                    case "holdSec": if (isDbl && d > 0) HoldSec = d; break;
                    case "startDelay": if (isDbl && d >= 0) StartDelaySec = d; break;
                    case "runForOn": RunForOn = v == "1"; break;
                    case "runForMin": if (isDbl && d > 0) RunForMin = d; break;
                    case "stopAtOn": StopAtOn = v == "1"; break;
                    case "stopAt": StopAt = v; break;
                    case "humanOn": HumanOn = v == "1"; break;
                    case "glide": if (isInt) Glide = Math.Max(0, Math.Min(3, n)); break;
                    case "screens": ScrLayout = v; break;
                    case "keepAwake": KeepAwake = v == "1"; break;
                    case "pointPics": PointPictures = v == "1"; break;
                    case "missShots": MissShots = v == "1"; break;
                    case "onBattery": if (isInt) OnBattery = Math.Max(0, Math.Min(2, n)); break;
                    case "lowBattery": LowBatteryStop = v == "1"; break;
                    case "stuckOn": StuckOn = v == "1"; break;
                    case "stuckMin": if (isInt) StuckMin = Math.Max(1, Math.Min(120, n)); break;
                    case "stuckSlot": if (isInt) StuckSlot = Math.Max(-1, Math.Min(SlotCount - 1, n)); break;
                    case "autoBackup": AutoBackup = v == "1"; break;
                    case "lastAutoBackup": LastAutoBackup = v; break;
                    case "breakOn": BreakOn = v == "1"; break;
                    case "breakEvery": if (isDbl && d >= 1 && d <= 1440) BreakEveryMin = d; break;
                    case "breakFor": if (isDbl && d >= 0.25 && d <= 240) BreakForMin = d; break;
                    case "followWin": FollowWin = v == "1"; break;
                    case "bgClicks": BgClicks = v == "1"; break;
                    case "picRefs":
                        PicRefs.Clear();
                        foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int c = part.LastIndexOf(':');
                            if (c <= 0) continue;
                            try { PicRefs[Encoding.UTF8.GetString(Convert.FromBase64String(part.Substring(0, c)))] = part.Substring(c + 1); } catch { }
                        }
                        break;
                    case "winApp": WinApp = v; break;
                    case "winRect":
                    {
                        var r = v.Split(',');
                        int a1, a2, a3, a4;
                        if (r.Length == 4 && int.TryParse(r[0], NumberStyles.Integer, Inv, out a1) && int.TryParse(r[1], NumberStyles.Integer, Inv, out a2)
                            && int.TryParse(r[2], NumberStyles.Integer, Inv, out a3) && int.TryParse(r[3], NumberStyles.Integer, Inv, out a4) && a3 > 0 && a4 > 0)
                            WinRect = new System.Drawing.Rectangle(a1, a2, a3, a4);
                        break;
                    }
                    case "scheduleOn": ScheduleOn = v == "1"; break;
                    case "scheduleAt": ScheduleAt = v; break;
                    case "scheduleDays": if (isInt) ScheduleDays = Math.Max(0, Math.Min(2, n)); break;
                    case "pauseOnTouch": PauseOnTouch = v == "1"; break;
                    case "hkRecord": if (isInt) HkRecord = n; break;
                    case "hkPicture": if (isInt) HkPicture = n; break;
                    case "picBox": if (isInt) PicBox = Math.Max(0, Math.Min(2, n)); break;
                    case "hkSession": if (isInt) HkSession = n; break;
                    case "humanPct": if (isDbl && d >= 0) HumanPct = d; break;
                    case "humanPx": if (isDbl && d >= 0) HumanPx = d; break;
                    case "hkStart": if (isInt) HkStart = n; break;
                    case "hkFixed": if (isInt) HkFixed = n; break;
                    case "hkAdd": if (isInt) HkAdd = n; break;
                    case "hkPause": if (isInt) HkPause = n; break;
                    case "recordMouse": RecordMouse = v == "1"; break;
                    case "mini": Mini = v == "1"; break;
                    case "miniX": if (isInt) MiniX = n; break;
                    case "miniY": if (isInt) MiniY = n; break;
                    case "soundFound": SoundFound = v == "1"; break;
                    case "soundDone": SoundDone = v == "1"; break;
                    case "autoLoad": AutoLoad = v == "1"; break;
                    case "autoUpdate": AutoUpdate = v == "1"; break;
                    case "skipVersion": SkipVersion = v; break;
                    case "bgCheck": BgCheck = v == "1"; break;
                    case "bgNotified": BgNotified = v; break;
                    case "statClicks": { long l; if (long.TryParse(v, NumberStyles.Integer, Inv, out l)) StatClicks = l; break; }
                    case "statMs": { long l; if (long.TryParse(v, NumberStyles.Integer, Inv, out l)) StatMs = l; break; }
                    case "statFinds": { long l; if (long.TryParse(v, NumberStyles.Integer, Inv, out l)) StatFinds = l; break; }
                    case "statRuns": { long l; if (long.TryParse(v, NumberStyles.Integer, Inv, out l)) StatRuns = l; break; }
                    case "statSince": StatSince = v; break;
                    case "onTop": OnTop = v == "1"; break;
                    case "clickFolds": if (isInt) ClickFolds = n & 0xFFFF; break;
                    case "background": Background = v == "1"; break;
                    case "hideWhileClicking": HideWhileClicking = v == "1"; break;
                    case "trayTip": TrayTipShown = v == "1"; break;
                    case "tutorialSeen": TutorialSeen = v == "1"; break;
                    case "tours": if (isInt) Tours = n & 0xFF; break;
                    case "failsafe": Failsafe = v == "1"; break;
                    case "rapidGuard": RapidGuard = v == "1"; break;
                    case "openTab": if (isInt) Tab = Math.Max(0, Math.Min(7, n)); break;
                    case "tab": if (isInt) Tab = n == 7 ? 4 : n >= 4 && n < 7 ? n + 1 : Math.Max(0, Math.Min(3, n)); break;   // before 2.0 Circuit was the last tab (as Beta)
                    case "winX": if (isInt) WinX = n; break;
                    case "winW": if (isInt) WinW = Math.Max(0, Math.Min(20000, n)); break;
                    case "winH": if (isInt) WinH = Math.Max(0, Math.Min(20000, n)); break;
                    case "winMax": WinMax = v == "1"; break;
                    case "winY": if (isInt) WinY = n; break;
                }
            }
        }

        /// <summary>"macro3" -> 2. With <paramref name="bareIsFirst"/>, "macro" alone is the first slot. -1 if it isn't one.</summary>
        static int SlotOf(string key, string prefix, bool bareIsFirst)
        {
            if (!key.StartsWith(prefix, StringComparison.Ordinal)) return -1;
            string rest = key.Substring(prefix.Length);
            if (rest.Length == 0) return bareIsFirst ? 0 : -1;
            int n;
            if (rest.Length > 2 || !int.TryParse(rest, NumberStyles.None, Inv, out n) || n < 1 || n > SlotCount) return -1;
            if (bareIsFirst && n == 1) return -1;   // the first macro is saved as "macro"
            return n - 1;
        }

        public static List<ClickPoint> ParsePoints(string v)
        {
            var list = new List<ClickPoint>();
            foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split(',');
                int x, y, b = 0, ms = 0, times = 1, style = 0, hold = 500, off = 0;
                if (f.Length < 2 || !int.TryParse(f[0], NumberStyles.Integer, Inv, out x) || !int.TryParse(f[1], NumberStyles.Integer, Inv, out y)) continue;
                if (f.Length > 2) int.TryParse(f[2], NumberStyles.Integer, Inv, out b);
                if (f.Length > 3) int.TryParse(f[3], NumberStyles.Integer, Inv, out ms);
                if (f.Length > 4 && !int.TryParse(f[4], NumberStyles.Integer, Inv, out times)) times = 1;
                if (f.Length > 5) int.TryParse(f[5], NumberStyles.Integer, Inv, out style);
                if (f.Length > 6 && !int.TryParse(f[6], NumberStyles.Integer, Inv, out hold)) hold = 500;
                if (f.Length > 7) int.TryParse(f[7], NumberStyles.Integer, Inv, out off);
                var p = new ClickPoint
                {
                    X = x, Y = y, Button = Math.Max(0, Math.Min(2, b)), ExtraMs = Math.Max(0, Math.Min(3600000, ms)),
                    Times = Math.Max(1, Math.Min(100, times)), Style = Math.Max(0, Math.Min(2, style)), HoldMs = Math.Max(10, Math.Min(600000, hold)),
                    Off = off == 1, Name = B64(f, 8)
                };
                if (f.Length > 25)
                {
                    Func<int, int, int> num = (i, dflt) => { int n; return f.Length > i && int.TryParse(f[i], NumberStyles.Integer, Inv, out n) ? n : dflt; };
                    p.Kind = Math.Max(0, Math.Min(4, num(9, 0)));
                    p.Vk = Math.Max(0, Math.Min(255, num(10, 0)));
                    p.Mods = num(11, 0) & 15;
                    p.X2 = num(12, 0); p.Y2 = num(13, 0);
                    p.Count = Math.Max(-100, Math.Min(100, num(14, 3)));
                    if (p.Count == 0) p.Count = 3;
                    p.WaitMax = Math.Max(0, Math.Min(3600000, num(15, 0)));
                    p.Every = Math.Max(1, Math.Min(10000, num(16, 1)));
                    p.Chance = Math.Max(1, Math.Min(100, num(17, 100)));
                    p.Spread = Math.Max(0, Math.Min(500, num(18, 0)));
                    p.ColorMode = Math.Max(0, Math.Min(2, num(19, 0)));
                    p.Color = num(20, 0) & 0xFFFFFF;
                    p.ColorWait = Math.Max(0, Math.Min(3600000, num(21, 5000)));
                    p.ColorMiss = Math.Max(0, Math.Min(3, num(22, 0)));
                    p.ColorTol = Math.Max(0, Math.Min(255, num(23, 36)));
                    p.Off = num(24, 0) == 1;
                    p.Folded = num(25, 0) == 1;
                    p.Pic = B64(f, 26);
                    if (f.Length > 31)
                    {
                        p.EverySec = Math.Max(0, Math.Min(86400, num(28, 0)));
                        p.Text = B64(f, 29);
                        p.Kind = Math.Max(0, Math.Min(6, num(30, 0)));
                        p.Off = num(31, 0) == 1;
                    }
                    if (f.Length > 41)
                    {
                        p.When = Math.Max(0, Math.Min(3, num(32, 0)));
                        p.Play = p.Kind == 4 ? Math.Max(0, Math.Min(3, num(33, 0))) : 0;
                        p.Find = Math.Max(-1, Math.Min(5000, num(34, 0)));
                        p.FindWait = Math.Max(0, Math.Min(3600000, num(35, 2000)));
                        p.FindMiss = Math.Max(0, Math.Min(1, num(36, 0)));
                        p.EyeOn = num(37, 0) == 1;
                        p.EyeX = num(38, 0); p.EyeY = num(39, 0);
                        p.ColorMode = Math.Max(0, Math.Min(4, num(40, 0)));
                        p.Off = num(41, 0) == 1;
                        p.Beat = Beats.Tidy(B64(f, 42));
                    }
                    p.Grouped = num(27, 0) == 1 && p.Kind != 4;
                    if (p.Kind == 4) p.Times = Math.Max(1, Math.Min(1000, times));
                }
                list.Add(p);
            }
            return list;
        }

        /// <summary>The points as one line (the "points=" value).</summary>
        public static string PointsText(IEnumerable<ClickPoint> pts) { return string.Join(";", pts.Select(p => p.Save())); }

        public static List<MacroStep> ParseSteps(string v)
        {
            var list = new List<MacroStep>();
            foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split(',');
                if (f.Length < 6) continue;
                int k, vk, mods, ms, btn;
                if (!int.TryParse(f[0], NumberStyles.Integer, Inv, out k) || k < 0 || k > (int)StepKind.Screenshot) continue;
                int.TryParse(f[1], NumberStyles.Integer, Inv, out vk);
                int.TryParse(f[2], NumberStyles.Integer, Inv, out mods);
                int.TryParse(f[3], NumberStyles.Integer, Inv, out ms);
                int.TryParse(f[4], NumberStyles.Integer, Inv, out btn);
                string text = "";
                try { text = Encoding.UTF8.GetString(Convert.FromBase64String(f[5])); } catch { }
                var st = new MacroStep { Kind = (StepKind)k, Vk = vk, Mods = mods & 15, Ms = Math.Max(0, ms), Button = Math.Max(0, Math.Min(2, btn)), Text = text };
                // newer fields (v1.6): at,x,y,x2,y2,count,target,color
                Func<int, int> F = i => { int r; return f.Length > i && int.TryParse(f[i], NumberStyles.Integer, Inv, out r) ? r : 0; };
                st.At = F(6) != 0; st.X = F(7); st.Y = F(8); st.X2 = F(9); st.Y2 = F(10);
                st.Count = Math.Max(0, F(11)); st.Target = Math.Max(0, F(12)); st.Color = F(13) & 0xFFFFFF;
                st.Ms2 = Math.Max(0, F(14));
                // newer fields (v1.13): flags (1 = off), note
                st.Off = (F(15) & 1) != 0;
                st.Note = B64(f, 16);
                st.Goto = B64(f, 17);
                if (st.Kind == StepKind.Hold && f.Length < 16) st.Ms2 = 0;   // older files: a Hold never had a random length
                if (st.Kind == StepKind.If) st.Button = Math.Max(0, Math.Min(4, btn));
                if (st.Kind == StepKind.ReadNumber) st.Button = btn == 1 ? 1 : 0;
                if (st.Kind == StepKind.Counter) st.Button = btn == 1 ? 1 : 0;
                if (st.Kind == StepKind.RunMacro) st.Count = Math.Min(SlotCount - 1, st.Count);
                if (st.Kind == StepKind.Block) st.Button = Math.Max(0, Math.Min((int)Logic.LastBlockType, btn));
                if (st.Kind == StepKind.Branch) st.Button = Math.Max(0, Math.Min(5, btn));
                if (st.Kind == StepKind.Jump) st.Button = Math.Max(0, Math.Min(4, btn));
                list.Add(st);
            }
            MacroStep.ResolveJumps(list);
            return list;
        }

        public const int NoteMax = 40;

        static string B64(string[] f, int i)
        {
            if (f.Length <= i || f[i].Length == 0) return "";
            try { return OneLine(Encoding.UTF8.GetString(Convert.FromBase64String(f[i]))); } catch { return ""; }
        }

        const string CodePrefix = "AUTOCLICKER-MACRO-1:";

        /// <summary>A macro as one line of text, to paste in Discord or anywhere. Pictures aren't included.</summary>
        public static string MacroCode(List<MacroStep> steps, double gap, double speed)
        {
            string body = "macro=" + StepsText(steps) + "\nmacroGap=" + gap.ToString(Inv) + "\nmacroSpeed=" + speed.ToString(Inv);
            using (var ms = new MemoryStream())
            {
                using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress, true))
                {
                    var b = Encoding.UTF8.GetBytes(body);
                    z.Write(b, 0, b.Length);
                }
                return CodePrefix + Convert.ToBase64String(ms.ToArray());
            }
        }

        /// <summary>Reads a macro code. False if the text isn't one.</summary>
        public static bool TryMacroCode(string text, out List<MacroStep> steps, out double gap, out double speed)
        {
            steps = null; gap = 0; speed = 1;
            if (text == null) return false;
            text = text.Trim();
            int at = text.IndexOf(CodePrefix, StringComparison.Ordinal);
            if (at < 0) return false;
            string b64 = new string(text.Substring(at + CodePrefix.Length).TakeWhile(c => char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=').ToArray());
            if (b64.Length == 0 || b64.Length > 2000000) return false;
            try
            {
                using (var ms = new MemoryStream(Convert.FromBase64String(b64)))
                using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
                using (var limited = new MemoryStream())
                {
                    var buf = new byte[8192];
                    int n;
                    while ((n = z.Read(buf, 0, buf.Length)) > 0)
                    {
                        limited.Write(buf, 0, n);
                        if (limited.Length > 4 * 1024 * 1024) return false;
                    }
                    var tmp = new Settings();
                    tmp.Parse(Encoding.UTF8.GetString(limited.ToArray()).Split('\n'));
                    steps = tmp.Steps.Take(500).ToList();
                    gap = tmp.MacroGapMs;
                    speed = tmp.MacroSpeed;
                    return steps.Count > 0;
                }
            }
            catch { return false; }
        }

        /// <summary>The theme to show right now: your pick, or Light when Windows is light / it's daytime.</summary>
        public int EffectiveTheme() { return SavedLook.Effective(ThemeIdx, ThemeAuto); }

        public const int LightTheme = SavedLook.LightTheme;

        public static bool WindowsIsLight() { return SavedLook.WindowsIsLight(); }

        static string OneLine(string t) { return (t ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); }

        public static string StepsText(List<MacroStep> steps)
        {
            return string.Join(";", steps.Select(st => (int)st.Kind + "," + st.Vk + "," + st.Mods + "," + st.Ms + "," + st.Button + ","
                + Convert.ToBase64String(Encoding.UTF8.GetBytes(st.Text ?? "")) + ","
                + (st.At ? 1 : 0) + "," + st.X + "," + st.Y + "," + st.X2 + "," + st.Y2 + "," + st.Count + "," + st.Target + "," + st.Color + "," + st.Ms2
                + "," + (st.Off ? 1 : 0) + "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(st.Note ?? ""))
                + "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(st.IsJump || Places.HasLook(st) ? st.Goto ?? "" : ""))));
        }

        /// <summary>The clicking setup as file lines (no notes, links or app preferences).</summary>
        public List<string> SessionLines()
        {
            var lines = new List<string>
            {
                "mode=" + Mode, "x=" + X, "y=" + Y, "unit=" + Unit,
                "speed=" + Speed.ToString(Inv), "speedRangeOn=" + (SpeedRangeOn ? 1 : 0), "speedTo=" + SpeedTo.ToString(Inv), "button=" + Button,
                "double=" + (Double ? 1 : 0), "limitOn=" + (LimitOn ? 1 : 0),
                "limit=" + Limit.ToString(Inv),
                "points=" + string.Join(";", Points.Select(p => p.Save())),
                "seqGap=" + SeqGapMs.ToString(Inv), "seqShuffle=" + (SeqOrder == 1 ? 1 : 0),
                "seqOrder=" + SeqOrder, "seqSpeed=" + SeqSpeed.ToString(Inv), "seqMore=" + SeqMore.Save(), "seqName=" + OneLine(SeqName),
                "seqLib=" + string.Join("|", SeqLib.Select(q => q.Save())),
                "imgLevel=" + ImgLevel, "imgOnce=" + (ImgOnce ? 1 : 0), "imgReturn=" + (ImgReturn ? 1 : 0),
                "imgUseArea=" + (ImgUseArea ? 1 : 0),
                "imgArea=" + ImgArea.X + "," + ImgArea.Y + "," + ImgArea.Width + "," + ImgArea.Height,
                "imgOn=" + string.Join("|", ImgEnabled), "imgEnSet=" + (ImgEnabledSet ? 1 : 0),
                "imgGroup=" + ImgGroup, "imgOff=" + string.Join("|", ImgDisabled),
                "imgLook=" + ImgLook, "imgOrder=" + string.Join("|", ImgOrder), "imgScan=" + ImgScan, "imgAfter=" + ImgAfterMs, "imgAll=" + (ImgAll ? 1 : 0),
                "imgOpts=" + string.Join("|", ImgOpts.Select(kv => kv.Value.Save(kv.Key))),
                "holdOn=" + (HoldOn ? 1 : 0), "holdSec=" + HoldSec.ToString(Inv),
                "startDelay=" + StartDelaySec.ToString(Inv),
                "runForOn=" + (RunForOn ? 1 : 0), "runForMin=" + RunForMin.ToString(Inv),
                "stopAtOn=" + (StopAtOn ? 1 : 0), "stopAt=" + StopAt,
                "humanOn=" + (HumanOn ? 1 : 0), "humanPct=" + HumanPct.ToString(Inv), "humanPx=" + HumanPx.ToString(Inv), "glide=" + Glide,
                "screens=" + OneLine(ScrLayout),
                "breakOn=" + (BreakOn ? 1 : 0), "breakEvery=" + BreakEveryMin.ToString(Inv), "breakFor=" + BreakForMin.ToString(Inv),
                "followWin=" + (FollowWin ? 1 : 0), "bgClicks=" + (BgClicks ? 1 : 0),
                "picRefs=" + string.Join("|", PicRefs.Select(kv => Convert.ToBase64String(Encoding.UTF8.GetBytes(kv.Key)) + ":" + kv.Value)), "winApp=" + OneLine(WinApp),
                "winRect=" + WinRect.X.ToString(Inv) + "," + WinRect.Y.ToString(Inv) + "," + WinRect.Width.ToString(Inv) + "," + WinRect.Height.ToString(Inv),
                "macroSlot=" + CurSlot,
                "stopImgOn=" + (StopImgOn ? 1 : 0), "stopImg=" + OneLine(StopImg),
                "macroGap=" + MacroGapMs.ToString(Inv), "macroSpeed=" + MacroSpeed.ToString(Inv),
                "stuckOn=" + (StuckOn ? 1 : 0), "stuckMin=" + StuckMin, "stuckSlot=" + StuckSlot
            };
            lines.AddRange(Click.Lines());
            for (int i = 0; i < SlotCount; i++)
            {
                if (i >= OldSlotCount && SlotUnused(i)) continue;   // the library only keeps what you use
                lines.Add((i == 0 ? "macro" : "macro" + (i + 1)) + "=" + StepsText(Slots[i]));
                lines.Add("slotName" + (i + 1) + "=" + OneLine(SlotNames[i]));
                lines.Add("slotKey" + (i + 1) + "=" + SlotKeys[i]);
                if (!string.IsNullOrEmpty(SlotVars[i])) lines.Add("slotVars" + (i + 1) + "=" + OneLine(SlotVars[i]));
                if (!SlotLimits[i].IsNone) lines.Add("slotLimits" + (i + 1) + "=" + SlotLimits[i].Save());
                if (SlotNotes[i].Length > 0) lines.Add("slotNote" + (i + 1) + "=" + OneLine(SlotNotes[i]));
                if (SlotTags[i].Length > 0) lines.Add("slotTag" + (i + 1) + "=" + OneLine(SlotTags[i]));
                if (SlotFavs[i]) lines.Add("slotFav" + (i + 1) + "=1");
                if (!SlotTrigs[i].IsNone) lines.Add("slotTrig" + (i + 1) + "=" + SlotTrigs[i].Save());
                if (!string.IsNullOrEmpty(FlowPos[i])) lines.Add("flowPos" + (i + 1) + "=" + OneLine(FlowPos[i]));
                if (!string.IsNullOrEmpty(FlowMeta[i])) lines.Add("flowMeta" + (i + 1) + "=" + OneLine(FlowMeta[i]));
            }
            return lines;
        }

        /// <summary>Set after restoring a backup: nothing may overwrite the restored settings before the restart.</summary>
        public static bool Frozen;

        /// <summary>The two colors to draw the app icon in, or null to follow the accent.</summary>
        public System.Drawing.Color[] IconColors() { return SavedLook.IconColors(IconPick, IconTop, IconBottom); }

        static string HexColor(System.Drawing.Color c) { return c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }

        void ParseIconColors(string v)
        {
            System.Drawing.Color a, b;
            if (SavedLook.ParseHexPair(v, out a, out b)) { IconTop = a; IconBottom = b; }
        }

        public void Save()
        {
            if (Frozen) return;
            try
            {
                Directory.CreateDirectory(Folder);
                var lines = SessionLines();
                lines.AddRange(new[]
                {
                    "onTop=" + (OnTop ? 1 : 0), "background=" + (Background ? 1 : 0), "clickFolds=" + ClickFolds,
                    "hideWhileClicking=" + (HideWhileClicking ? 1 : 0), "trayTip=" + (TrayTipShown ? 1 : 0), "tutorialSeen=" + (TutorialSeen ? 1 : 0), "tours=" + Tours, "failsafe=" + (Failsafe ? 1 : 0), "keepAwake=" + (KeepAwake ? 1 : 0), "pointPics=" + (PointPictures ? 1 : 0), "missShots=" + (MissShots ? 1 : 0), "onBattery=" + OnBattery, "lowBattery=" + (LowBatteryStop ? 1 : 0), "autoBackup=" + (AutoBackup ? 1 : 0), "lastAutoBackup=" + LastAutoBackup, "rapidGuard=" + (RapidGuard ? 1 : 0),
                    "openTab=" + Tab, "winX=" + WinX, "winY=" + WinY, "winW=" + WinW, "winH=" + WinH, "winMax=" + (WinMax ? 1 : 0),
                    "hkStart=" + HkStart, "hkFixed=" + HkFixed, "hkAdd=" + HkAdd, "hkPause=" + HkPause, "hkRecord=" + HkRecord, "hkSession=" + HkSession, "hkPicture=" + HkPicture, "picBox=" + PicBox, "sesSort=" + SesSort, "sesAutoSave=" + (SesAutoSave ? 1 : 0), "curSession=" + OneLine(CurSession), "playlist=" + PlayItem.SaveAll(Playlist), "playGap=" + PlayGapSec.ToString(Inv), "playRounds=" + PlayRounds.ToString(Inv), "pauseOnTouch=" + (PauseOnTouch ? 1 : 0),
                    
                    "onlyInFront=" + (PauseAway ? 1 : 0), "flowMini=" + (FlowMini ? 1 : 0), "flowCompact=" + (FlowCompact ? 1 : 0), "flowVertical=" + (FlowVertical ? 1 : 0), "flowSnap=" + (FlowSnap ? 1 : 0), "flowPics=" + (FlowPics ? 1 : 0), "flowReplay=" + (FlowReplay ? 1 : 0), "flowScreen=" + (FlowScreen ? 1 : 0), "flowFilm=" + (FlowFilm ? 1 : 0), "flowChart=" + (FlowChart ? 1 : 0), "overlay=" + (Overlay ? 1 : 0), "overlayPos=" + OverlayPos, "look=" + Look, "accent=" + Accent, "iconPick=" + IconPick, "iconColors=" + HexColor(IconTop) + "," + HexColor(IconBottom), "theme=" + ThemeIdx,
                    "lastVersion=" + LastVersion,
                    "recordMouse=" + (RecordMouse ? 1 : 0), "mini=" + (Mini ? 1 : 0), "miniX=" + MiniX, "miniY=" + MiniY,
                    "soundFound=" + (SoundFound ? 1 : 0), "soundDone=" + (SoundDone ? 1 : 0), "autoLoad=" + (AutoLoad ? 1 : 0), "autoUpdate=" + (UpdateEvery != 3 ? 1 : 0), "updateEvery=" + UpdateEvery, "skipVersion=" + SkipVersion, "bgCheck=" + (BgCheck ? 1 : 0), "bgNotified=" + BgNotified,
                    "stopWithWindow=" + (StopGameClosed ? 1 : 0), "themeAuto=" + ThemeAuto, "uiZoom=" + UiZoom, "lastUpdateCheck=" + LastUpdateCheck,
                    "statClicks=" + StatClicks, "statMs=" + StatMs, "statFinds=" + StatFinds, "statRuns=" + StatRuns,
                    "statSince=" + StatSince
                });
                SafeWrite(FilePath, lines, true);
            }
            catch { }
        }

        // ---------------- Sessions ----------------

        public static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c.ToString(), "");
            name = name.Trim('.', ' ');
            return name.Length > 60 ? name.Substring(0, 60) : name;
        }

        public static string SessionPath(string name) { return Path.Combine(SessionsDir, name + ".ini"); }

        public void SaveSession(string name)
        {
            Directory.CreateDirectory(SessionsDir);
            string path = SessionPath(name);
            var lines = SessionLines();
            lines.AddRange(MetaLines(path));   // keep its notes, schedule, link, star and game when overwriting
            SafeWrite(path, lines);
        }

        /// <summary>Lines about a session rather than its setup: kept when it's saved over.</summary>
        static readonly string[] MetaKeys = { "notes=", "scheduleOn=", "scheduleAt=", "scheduleDays=", "autoApp=", "fav=", "tag=" };

        static bool IsMeta(string line) { return MetaKeys.Any(k => line.StartsWith(k, StringComparison.Ordinal)); }

        static List<string> MetaLines(string path)
        {
            try { return File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).Where(IsMeta).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        /// <summary>Sets one line like "fav=1" in a session file (empty or null value = removes it).</summary>
        public static void SetMeta(string path, string key, string value)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => !l.StartsWith(key + "=", StringComparison.Ordinal)).ToList();
            if (!string.IsNullOrEmpty(value)) lines.Add(key + "=" + OneLine(value));
            SafeWrite(path, lines);
        }

        static string ReadAutoApp(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                foreach (var l in File.ReadAllLines(path, Encoding.UTF8))
                    if (l.StartsWith("autoApp=")) { string v = l.Substring(8).Trim(); return v.Length > 0 ? v : null; }
            }
            catch { }
            return null;
        }

        /// <summary>Link a session to an app (process name), or unlink with null. A process links to one session only.</summary>
        /// <summary>Writes a session's schedule (time "HH:mm", empty = none).</summary>
        public static void SetSchedule(string path, bool on, string at, int days)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => !l.StartsWith("scheduleOn=") && !l.StartsWith("scheduleAt=") && !l.StartsWith("scheduleDays=")).ToList();
            if (!string.IsNullOrEmpty(at)) lines.AddRange(new[] { "scheduleOn=" + (on ? 1 : 0), "scheduleAt=" + at, "scheduleDays=" + days });
            SafeWrite(path, lines);
        }

        /// <summary>Writes a session's notes (empty = none).</summary>
        public static void SetNotes(string path, string notes)
        {
            notes = OneLine(notes);
            if (notes.Length > 200) notes = notes.Substring(0, 200);
            var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => !l.StartsWith("notes=")).ToList();
            if (notes.Length > 0) lines.Add("notes=" + notes);
            SafeWrite(path, lines);
        }

        public static void SetAutoApp(string path, string app)
        {
            if (!string.IsNullOrEmpty(app))
                foreach (var other in ListSessions())
                    if (other.Path != path && string.Equals(other.AutoApp, app, StringComparison.OrdinalIgnoreCase))
                        SetAutoApp(other.Path, null);
            var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => !l.StartsWith("autoApp=")).ToList();
            if (!string.IsNullOrEmpty(app)) lines.Add("autoApp=" + app);
            SafeWrite(path, lines);
        }

        // ---------------- Export / import (one file, images included) ----------------

        public const string ExportExt = ".acsession";

        /// <summary>Writes the session plus the pictures it uses (enabled images) into one shareable file.</summary>
        public static void Export(string sessionPath, string dest, IEnumerable<Template> images)
        {
            var lines = new List<string> { "# " + AppInfo.Name + " session" };
            lines.AddRange(File.ReadAllLines(sessionPath, Encoding.UTF8).Where(l => !l.StartsWith("autoApp=") && !l.StartsWith("fav=")));
            var s = LoadFrom(sessionPath);
            foreach (var t in images)
            {
                bool usedByMacro = s.Slots.Any(sl => sl.Any(st => st.Pictures().Contains(t.Name))) || (s.StopImgOn && s.StopImg == t.Name);
                if ((!s.IsImgOn(t.Name) && !usedByMacro) || !File.Exists(t.Path)) continue;
                string ext = System.IO.Path.GetExtension(t.Path).ToLowerInvariant();
                lines.Add("image:" + t.Name + ext + "=" + Convert.ToBase64String(File.ReadAllBytes(t.Path)));
            }
            File.WriteAllLines(dest, lines, Encoding.UTF8);
        }

        /// <summary>Imports an exported file. Returns the new session name. Pictures go to the images folder (existing ones are kept).</summary>
        public static string Import(string file, string imagesFolder, out int imagesAdded) { return Import(file, imagesFolder, out imagesAdded, null); }

        /// <summary>Imports an exported file as this session name (replacing it), or as a new one when <paramref name="asName"/> is null.</summary>
        public static string Import(string file, string imagesFolder, out int imagesAdded, string asName)
        {
            imagesAdded = 0;
            var all = File.ReadAllLines(file, Encoding.UTF8);
            var setup = new List<string>();
            foreach (var l in all)
            {
                if (l.StartsWith("#")) continue;
                if (l.StartsWith("image:"))
                {
                    int eq = l.IndexOf('=');
                    if (eq < 0) continue;
                    string fname = CleanName(l.Substring(6, eq - 6));
                    if (fname.Length == 0) continue;
                    string dest = System.IO.Path.Combine(imagesFolder, fname);
                    if (File.Exists(dest)) continue;
                    try
                    {
                        Directory.CreateDirectory(imagesFolder);
                        File.WriteAllBytes(dest, Convert.FromBase64String(l.Substring(eq + 1)));
                        imagesAdded++;
                    }
                    catch { }
                    continue;
                }
                if (l.StartsWith("autoApp=") || l.StartsWith("fav=")) continue;
                // picture sizes: keep the size each was captured at, but not the file times of the PC it came from
                if (l.StartsWith("picRefs=")) { setup.Add(System.Text.RegularExpressions.Regex.Replace(l, @";\d+", "")); continue; }
                setup.Add(l);
            }
            if (!setup.Any(l => l.StartsWith("mode="))) throw new Exception("That file isn't a " + AppInfo.Name + " session.");
            string baseName = CleanName(System.IO.Path.GetFileNameWithoutExtension(file));
            if (baseName.Length == 0) baseName = "Imported";
            string name = baseName;
            if (!string.IsNullOrEmpty(asName))
            {
                name = asName;
                // an update keeps what you set on it: its game link, star and schedule
                var keep = MetaLines(SessionPath(name)).Where(l => l.StartsWith("autoApp=") || l.StartsWith("fav=") || l.StartsWith("schedule")).ToList();
                setup.AddRange(keep);
            }
            else for (int i = 2; File.Exists(SessionPath(name)); i++) name = baseName + " (" + i + ")";
            Directory.CreateDirectory(SessionsDir);
            SafeWrite(SessionPath(name), setup);
            return name;
        }

        public static List<SessionInfo> ListSessions()
        {
            var list = new List<SessionInfo>();
            try
            {
                if (!Directory.Exists(SessionsDir)) return list;
                foreach (var f in Directory.GetFiles(SessionsDir, "*.ini"))
                {
                    var s = LoadFrom(f);
                    list.Add(new SessionInfo
                    {
                        Name = Path.GetFileNameWithoutExtension(f),
                        Path = f,
                        Summary = s.Summary(),
                        Notes = s.Notes,
                        ScheduleOn = s.ScheduleOn, ScheduleAt = s.ScheduleAt, ScheduleDays = s.ScheduleDays,
                        AutoApp = ReadAutoApp(f),
                        Modified = File.GetLastWriteTime(f),
                        Fav = s.Fav, Tag = s.Tag, Mode = s.Mode, Facts = SessionText.Facts(s)
                    });
                }
            }
            catch { }
            return list.OrderByDescending(x => x.Modified).ToList();
        }

        public void CopySessionFrom(Settings s)
        {
            Mode = s.Mode; X = s.X; Y = s.Y; Unit = s.Unit; Speed = s.Speed; Button = s.Button;
            SpeedRangeOn = s.SpeedRangeOn; SpeedTo = s.SpeedTo;
            Double = s.Double; LimitOn = s.LimitOn; Limit = s.Limit;
            Points = s.Points.Select(p => p.Clone()).ToList();
            SeqGapMs = s.SeqGapMs; SeqShuffle = s.SeqShuffle; SeqOrder = s.SeqOrder; SeqSpeed = s.SeqSpeed; SeqMore = s.SeqMore.Clone(); SeqName = s.SeqName;
            SeqLib = s.SeqLib.Select(q => q.Clone()).ToList();
            ImgLevel = s.ImgLevel; ImgOnce = s.ImgOnce; ImgReturn = s.ImgReturn;
            ImgUseArea = s.ImgUseArea; ImgArea = s.ImgArea;
            ImgDisabled = s.ImgDisabled.ToList(); ImgEnabled = s.ImgEnabled.ToList(); ImgEnabledSet = s.ImgEnabledSet; ImgGroup = s.ImgGroup;
            ImgLook = s.ImgLook; ImgOrder = s.ImgOrder.ToList(); ImgScan = s.ImgScan; ImgAfterMs = s.ImgAfterMs; ImgAll = s.ImgAll;
            ImgOpts = new Dictionary<string, PicOpt>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in s.ImgOpts) ImgOpts[kv.Key] = kv.Value.Clone();
            HoldOn = s.HoldOn; HoldSec = s.HoldSec; StartDelaySec = s.StartDelaySec;
            Click = s.Click.Clone();
            RunForOn = s.RunForOn; RunForMin = s.RunForMin; StopAtOn = s.StopAtOn; StopAt = s.StopAt;
            HumanOn = s.HumanOn; HumanPct = s.HumanPct; HumanPx = s.HumanPx; Glide = s.Glide; ScrLayout = s.ScrLayout;
            BreakOn = s.BreakOn; BreakEveryMin = s.BreakEveryMin; BreakForMin = s.BreakForMin;
            FollowWin = s.FollowWin; BgClicks = s.BgClicks; PicRefs = new Dictionary<string, string>(s.PicRefs, StringComparer.OrdinalIgnoreCase); WinApp = s.WinApp; WinRect = s.WinRect;
            for (int i = 0; i < SlotCount; i++) { Slots[i] = s.Slots[i].Select(x => x.Clone()).ToList(); SlotNames[i] = s.SlotNames[i]; SlotKeys[i] = s.SlotKeys[i]; SlotVars[i] = s.SlotVars[i]; SlotLimits[i] = s.SlotLimits[i].Clone(); SlotNotes[i] = s.SlotNotes[i]; SlotTags[i] = s.SlotTags[i]; SlotFavs[i] = s.SlotFavs[i]; FlowPos[i] = s.FlowPos[i]; FlowMeta[i] = s.FlowMeta[i]; SlotTrigs[i] = s.SlotTrigs[i].Clone(); }
            StuckOn = s.StuckOn; StuckMin = s.StuckMin; StuckSlot = s.StuckSlot;
            CurSlot = s.CurSlot; MacroGapMs = s.MacroGapMs; MacroSpeed = s.MacroSpeed;
            StopImgOn = s.StopImgOn; StopImg = s.StopImg;
        }

        public string SpeedText()
        {
            var cc = CultureInfo.CurrentCulture;
            return Unit == 0 ? Speed.ToString("0.#", cc) + " per second" : "every " + Speed.ToString("#,##0", cc) + " ms";
        }

        public string Summary()
        {
            string m = Mode == 4 ? SlotNames[CurSlot] + ", " + Steps.Count + (Steps.Count == 1 ? " step" : " steps")
                     : Mode == 3 ? "Find image"
                     : Mode == 2 ? "Sequence, " + Points.Count + (Points.Count == 1 ? " point" : " points")
                     : Mode == 1 ? (Click.HasArea ? "Area" : "Fixed spot") : "Follow mouse";
            return Mode == 4 ? m : m + "  ·  " + SpeedText();
        }

        /// <summary>Key name for display ("F6", "5", "Num 3", ...).</summary>
        public static string KeyName(int vk)
        {
            if (vk <= 0) return "None";
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            switch (vk)
            {
                case 0x04: return "Middle click";
                case 0x05: return "Mouse 4";
                case 0x06: return "Mouse 5";
                case 0x13: return "Pause";
                case 0x91: return "Scroll Lock";
                case 0x2D: return "Insert";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0xC0: return "`";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "Print Screen";
                case 0x2E: return "Delete";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0xA0: return "Shift";
                case 0xA1: return "Right Shift";
                case 0xA2: return "Ctrl";
                case 0xA3: return "Right Ctrl";
                case 0xA4: return "Alt";
                case 0xA5: return "Right Alt";
                case 0x5B: case 0x5C: return "Win";
                case 0x5D: return "Menu";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6E: return "Num .";
                case 0x6F: return "Num /";
                case 0x90: return "Num Lock";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                case 0xE2: return "<";
            }
            return ((System.Windows.Forms.Keys)vk).ToString();
        }
    }
}
