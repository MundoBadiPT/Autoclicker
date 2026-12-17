using System;
using System.Globalization;
using System.Linq;

namespace AC
{
    /// <summary>What a step does, in a few words ("press Ctrl + C", "wait 500 ms"), for the dry run, the timing report and the debugger.</summary>
    static class StepText
    {
        static string GotoText(MacroStep st) { return string.IsNullOrEmpty(st.Goto) ? "" : " (" + st.Goto + ")"; }

        public static string Describe(MacroStep st, Func<int, string> slotName)
        {
            if (Logic.IsLogic(st.Kind)) return Logic.Describe(st);
            string what;
            switch (st.Kind)
            {
                case StepKind.Press: what = "press " + MacroStep.KeyText(st.Vk, st.Mods); break;
                case StepKind.Hold: what = "hold " + MacroStep.KeyText(st.Vk, st.Mods) + " for " + (st.Ms / 1000.0).ToString("0.##", CultureInfo.CurrentCulture)
                    + (st.Ms2 > st.Ms ? " to " + (st.Ms2 / 1000.0).ToString("0.##", CultureInfo.CurrentCulture) : "") + " s"; break;
                case StepKind.Down: what = "press and keep " + MacroStep.KeyText(st.Vk, st.Mods) + " down"; break;
                case StepKind.Up: what = "let go of " + MacroStep.KeyText(st.Vk, st.Mods); break;
                case StepKind.Type: what = "type \"" + (st.Text ?? "") + "\""; break;
                case StepKind.Wait: what = "wait " + (st.Ms2 > st.Ms ? st.Ms + " to " + st.Ms2 : st.Ms.ToString()) + " ms"; break;
                case StepKind.Click: what = new[] { "left", "right", "middle" }[Math.Max(0, Math.Min(2, st.Button))] + " click" + (st.ClicksPicture ? " on \"" + st.Text + "\" (near " + st.X + ", " + st.Y + ")" : st.At ? " at " + st.X + ", " + st.Y : " where the mouse is"); break;
                case StepKind.Move: what = st.At ? "move the mouse to " + st.X + ", " + st.Y : "move the mouse (no spot yet)"; break;
                case StepKind.Scroll: what = "scroll " + (st.Button == 1 ? "up " : "down ") + st.Count; break;
                case StepKind.Drag: what = st.At ? "drag from " + st.X + ", " + st.Y + " to " + st.X2 + ", " + st.Y2 : "drag (no spots yet)"; break;
                case StepKind.Repeat: what = "go back to step " + st.Target + GotoText(st) + " (" + st.Count + " times in total)"; break;
                case StepKind.WaitColor: what = "wait for the color at " + st.X + ", " + st.Y + (st.Button == 1 ? " to change" : ""); break;
                case StepKind.WaitImage: what = "wait for \"" + st.Text + "\""; break;
                case StepKind.If: what = "check " + (st.IsMathIf ? st.Text : st.Button < 2 ? "\"" + st.Text + "\"" : "the pixel at " + st.X + ", " + st.Y) + ", maybe jump to step " + st.Target + GotoText(st); break;
                case StepKind.Counter: what = "count to " + st.Count + ", then " + (st.Button == 0 ? "stop" : "go to step " + st.Target + GotoText(st)); break;
                case StepKind.FindAny: what = "wait for any of " + string.Join(", ", st.Pictures().Select(p => "\"" + p + "\"")); break;
                case StepKind.RunMacro: what = "play " + slotName(st.Count) + " once"; break;
                case StepKind.SetVar: what = "set " + st.Text; break;
                case StepKind.ReadNumber: what = "read a number into " + st.Text; break;
                case StepKind.Screenshot: what = "save a screenshot of the " + (st.Button == 1 ? "window in front" : "screen") + (string.IsNullOrEmpty(st.Text) ? "" : " as \"" + st.Text + "\""); break;
                case StepKind.WaitWindow: what = st.Button == 2 ? "bring \"" + st.Text + "\" to the front" : "wait for the window \"" + st.Text + "\"" + (st.Button == 1 ? ", then bring it to the front" : ""); break;
                default: what = st.Kind.ToString(); break;
            }
            return what;
        }
    }
}
