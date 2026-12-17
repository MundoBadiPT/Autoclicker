using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Macro health (Macro tab > the chart button): a reliability score from the macro's recent runs, the steps that
    /// fail most, and smart waits. Plus drifting pictures: a picture found only just, again and again, gets its new
    /// look offered in its menu.
    /// </summary>
    partial class MainForm
    {
        /// <summary>Runs of a macro looked at for its health.</summary>
        const int HealthRuns = 20;

        /// <summary>Puts what the run learned about the macro's health on its history row.</summary>
        static void AddHealth(RunRecord rr, ClickEngine.RunHealth h)
        {
            if (h == null) return;
            var I = System.Globalization.CultureInfo.InvariantCulture;
            rr.HasHealth = true;
            rr.EndStep = h.EndStep >= 0 ? h.EndStep + 1 : 0;
            if (h.Fails != null)
                rr.Fails = string.Join(" ", h.Fails.Select((c, i) => new { c, i }).Where(x => x.c > 0).Select(x => (x.i + 1).ToString(I) + "x" + x.c.ToString(I)));
            rr.Waits = string.Join(" ", h.Waits.Select(w =>
            {
                int ready = w.Samples - w.Never;
                long avg = ready > 0 ? w.ReadySum / ready : 0;
                return string.Join(":", new[] { w.Index + 1, w.WaitMs, w.Samples, w.Never, (int)avg, w.ReadyMax }.Select(v => v.ToString(I)));
            }));
        }

        static bool EndedInError(RunRecord r) { return r.Ended == "Error" || r.Ended == "Crash guard"; }

        /// <summary>The macro's recent runs that saved their health, newest first.</summary>
        List<RunRecord> HealthOf(string session, string macro)
        {
            if (histAll == null) histAll = History.Load();
            return histAll.Where(r => r.HasHealth && string.Equals(r.Session, session ?? "", StringComparison.OrdinalIgnoreCase)
                                      && string.Equals(r.What, macro, StringComparison.Ordinal))
                          .OrderByDescending(r => r.When).Take(HealthRuns).ToList();
        }

        /// <summary>How many of a macro's recent runs went clean (no failed step, no error), and out of how many.</summary>
        int CleanRuns(string session, string macro, out int runs)
        {
            var list = HealthOf(session, macro);
            runs = list.Count;
            return list.Count(r => r.FailCounts().Count == 0 && !EndedInError(r));
        }

        /// <summary>Opens Macro health for the macro you're editing.</summary>
        void ShowHealth()
        {
            if (ClickEngine.IsRunning) { Flash("Health is ready when the run ends"); return; }
            string macro = cfg.SlotNames[cfg.CurSlot];
            var runs = HealthOf(currentSession, macro);
            var steps = cfg.Steps;
            Func<int, string> slotName = k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))];
            Func<int, string> label = n =>
            {
                if (n < 1 || n > steps.Count) return "(this step isn't there anymore)";
                var st = steps[n - 1];
                string d = StepText.Describe(st, slotName);
                return string.IsNullOrEmpty(st.Note) ? d : st.Note + ": " + d;
            };

            // steps that fail: failed steps, plus the step a run ended on with an error
            int clean = 0;
            var fails = new Dictionary<int, HealthForm.FailRow>();
            Func<int, HealthForm.FailRow> row = n =>
            {
                HealthForm.FailRow f;
                if (!fails.TryGetValue(n, out f)) fails[n] = f = new HealthForm.FailRow { Step = n, Label = label(n), Tip = FailTip(n, steps) };
                return f;
            };
            foreach (var r in runs)
            {
                var fc = r.FailCounts();
                bool err = EndedInError(r);
                if (fc.Count == 0 && !err) { clean++; continue; }
                foreach (var kv in fc) { var f = row(kv.Key); f.Fails += kv.Value; f.Runs++; }
                if (err && r.EndStep > 0)
                {
                    var f = row(r.EndStep);
                    f.Fails++;
                    if (!fc.ContainsKey(r.EndStep)) f.Runs++;
                    if (f.Tip.Length == 0 || f.Tip.StartsWith("It went wrong")) f.Tip = "The run ended in " + (r.Ended == "Error" ? "an error" : "the crash guard") + " here. Settings > Open logs has the details.";
                }
            }

            // smart waits: only samples from when the step was the same Wait it is now
            var waits = new List<HealthForm.WaitRow>();
            foreach (var g in runs.SelectMany(r => r.WaitSamples()).GroupBy(v => v[0]))
            {
                int n = g.Key;
                if (n < 1 || n > steps.Count) continue;
                var st = steps[n - 1];
                if (st.Kind != StepKind.Wait || st.Ms2 > st.Ms) continue;
                var same = g.Where(v => v[1] == st.Ms).ToList();
                if (same.Count == 0) continue;
                int times = same.Sum(v => v[2]), late = same.Sum(v => v[3]);
                long readyN = same.Sum(v => (long)(v[2] - v[3]));
                long avg = readyN > 0 ? same.Sum(v => (long)v[4] * (v[2] - v[3])) / readyN : 0;
                int max = same.Max(v => v[5]);
                int suggest = 0;
                if (times >= HealthForm.HealthMin && late == 0)
                {
                    int s = (int)Math.Ceiling((max * 1.25 + 200) / 100.0) * 100;   // the longest it took, plus a safe margin
                    if (s <= st.Ms * 0.8 && st.Ms - s >= 300) suggest = s;
                }
                waits.Add(new HealthForm.WaitRow { Step = n, Label = label(n), WaitMs = st.Ms, AvgMs = (int)avg, MaxMs = max, Times = times, Late = late, SuggestMs = suggest });
            }

            bool hasTiming = ClickEngine.LastTiming != null && timingSlot >= 0;
            using (var f = new HealthForm(macro, runs.Count, clean, fails.Values.ToList(), waits, hasTiming) { TopMost = TopMost })
            {
                int goTo = -1, shortenAt = -1, shortenMs = 0;
                bool timing = false;
                f.GoToStep = i => goTo = i;
                f.ShortenWait = (i, ms) => { shortenAt = i; shortenMs = ms; };
                f.ShowTiming = () => timing = true;
                f.ShowDialog(this);
                if (goTo >= 0 && goTo < cfg.Steps.Count) { SelectTab(TabKeys); stepList.ScrollTo(goTo); stepList.SetSelection(new List<int> { goTo }); }
                if (shortenAt >= 0) ShortenWaitStep(shortenAt, shortenMs);
                if (timing) BeginInvoke(new Action(ShowTiming));
            }
        }

        static string FailTip(int n, List<MacroStep> steps)
        {
            if (n < 1 || n > steps.Count) return "";
            switch (steps[n - 1].Kind)
            {
                case StepKind.WaitImage: return "Its picture wasn't found in time. See What it saw in the picture's menu, or give it more time.";
                case StepKind.FindAny: return "None of its pictures showed up in time. See What it saw, or give it more time.";
                case StepKind.WaitWindow: return "The window didn't open in time. Check its name, or give it more time.";
                case StepKind.WaitColor: return "The color didn't show up in time. Check the spot and the color.";
                case StepKind.RunMacro: return "A step of the macro it plays failed. Open that macro's health.";
                case StepKind.Screenshot: return "The screenshot couldn't be saved.";
            }
            return "It went wrong and was skipped. Settings > Open logs has the details.";
        }

        void ShortenWaitStep(int i, int ms)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            if (st.Kind != StepKind.Wait || ms <= 0 || ms >= st.Ms) return;
            int was = st.Ms;
            st.Ms = ms;
            if (st.Ms2 > 0 && st.Ms2 <= was) st.Ms2 = 0;   // it wasn't a random wait (Ms2 only counts when bigger)
            SelectTab(TabKeys);
            RebuildSteps();
            stepList.ScrollTo(i);
            stepList.SetSelection(new List<int> { i });
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + " now waits " + TimingForm.Ms(ms) + " instead of " + TimingForm.Ms(was) + ". Ctrl+Z undoes it.", 4000);
            Log.Info("Smart wait: step " + (i + 1) + " shortened from " + was + " ms to " + ms + " ms");
        }

        // ---------------- drifting pictures ----------------

        /// <summary>The picture's new look, saved when it was found only just a few times in a row (null: none).</summary>
        static string DriftOf(Template t)
        {
            string f = ClickEngine.DriftFile(t.Name);
            try { return File.Exists(f) && (!File.Exists(t.Path) || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(t.Path)) ? f : null; }
            catch { return null; }
        }

        static string OldLookDir { get { return Path.Combine(ClickEngine.DriftDir, "Old looks"); } }

        /// <summary>The newest old look kept when the picture took its new one (null: none).</summary>
        static string OldLookOf(Template t)
        {
            try
            {
                if (!Directory.Exists(OldLookDir)) return null;
                string pre = Path.GetFileNameWithoutExtension(ClickEngine.DriftFile(t.Name)) + "  ";
                var f = new DirectoryInfo(OldLookDir).GetFiles("*.png").Where(x => x.Name.StartsWith(pre, StringComparison.OrdinalIgnoreCase))
                                                    .OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
                return f == null ? null : f.FullName;
            }
            catch { return null; }
        }

        /// <summary>Adds the drifting picture items to its menu.</summary>
        void AddDriftItems(ContextMenuStrip m, Template t)
        {
            if (t.IsColor) return;
            string fresh = DriftOf(t);
            if (fresh != null)
            {
                AddItem(m, "It looks a bit different lately: use its new look", () => UseNewLook(t, fresh), true);
                AddItem(m, "Keep its old look", () =>
                {
                    try { File.Delete(fresh); } catch { }
                    Flash("\"" + t.Name + "\" keeps its look");
                });
            }
            else if (OldLookOf(t) != null) AddItem(m, "Back to its old look", () => BackToOldLook(t));
        }

        void UseNewLook(Template t, string fresh)
        {
            if (ClickEngine.IsRunning) { Flash("Stop the run first"); return; }
            try
            {
                Directory.CreateDirectory(OldLookDir);
                if (File.Exists(t.Path))
                {
                    string keep = Path.Combine(OldLookDir, Path.GetFileNameWithoutExtension(ClickEngine.DriftFile(t.Name)) + "  "
                                  + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".png");
                    using (var fs = new FileStream(t.Path, FileMode.Open, FileAccess.Read)) using (var b = new Bitmap(fs)) b.Save(keep, System.Drawing.Imaging.ImageFormat.Png);
                    // keep the 5 newest old looks of each picture
                    string pre = Path.GetFileNameWithoutExtension(ClickEngine.DriftFile(t.Name)) + "  ";
                    foreach (var o in new DirectoryInfo(OldLookDir).GetFiles("*.png").Where(x => x.Name.StartsWith(pre, StringComparison.OrdinalIgnoreCase))
                                                                  .OrderByDescending(x => x.LastWriteTimeUtc).Skip(5))
                        try { o.Delete(); } catch { }
                }
                Bitmap look;
                using (var fs = new FileStream(fresh, FileMode.Open, FileAccess.Read)) using (var b = new Bitmap(fs)) look = new Bitmap(b);
                try { File.Delete(fresh); } catch { }
                ReplacePicture(t, look);   // saves it, refreshes the pictures and disposes the bitmap
                Log.Info("Picture took its new look (drifting): " + t.Name);
            }
            catch (Exception ex) { Flash("Couldn't change the picture: " + ex.Message); }
        }

        void BackToOldLook(Template t)
        {
            if (ClickEngine.IsRunning) { Flash("Stop the run first"); return; }
            string old = OldLookOf(t);
            if (old == null) return;
            try
            {
                Bitmap look;
                using (var fs = new FileStream(old, FileMode.Open, FileAccess.Read)) using (var b = new Bitmap(fs)) look = new Bitmap(b);
                ReplacePicture(t, look);
                try { File.Delete(old); } catch { }
                Flash("\"" + t.Name + "\" is back to its old look");
            }
            catch (Exception ex) { Flash("Couldn't change the picture: " + ex.Message); }
        }
    }
}
