using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>
    /// The last 10 saved versions of each macro, per session ("Macro history" folder, one small text file per macro).
    /// A version is kept when the session is saved or loaded, a run starts, you switch macros, or the app closes,
    /// and only when the steps changed since the last one.
    /// </summary>
    static class MacroHistory
    {
        public const int Keep = 10;

        public class Version
        {
            public DateTime When;
            public string Name = "";
            public string Raw = "";
            public List<MacroStep> Steps { get { return Settings.ParseSteps(Raw); } }
            public int Count { get { return Raw.Length == 0 ? 0 : Raw.Split(';').Length; } }
        }

        static string Dir { get { return Path.Combine(AppInfo.DataDir, "Macro history"); } }

        static string FileFor(string session, int slot)
        {
            string s = Settings.CleanName(string.IsNullOrEmpty(session) ? "Unsaved" : session);
            if (s.Length == 0) s = "Unsaved";
            return Path.Combine(Dir, s + " - macro " + (slot + 1) + ".txt");
        }

        /// <summary>Keeps this version of a macro, unless it's empty or the same as the newest one kept.</summary>
        public static void Save(string session, int slot, string name, List<MacroStep> steps)
        {
            try
            {
                if (steps == null || steps.Count == 0) return;
                string raw = Settings.StepsText(steps);
                string path = FileFor(session, slot);
                var lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 0).ToList() : new List<string>();
                var last = lines.Count > 0 ? Parse(lines[lines.Count - 1]) : null;
                if (last != null && last.Raw == raw) return;
                lines.Add(DateTime.Now.ToString("o", CultureInfo.InvariantCulture) + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(name ?? "")) + "\t" + raw);
                if (lines.Count > Keep) lines = lines.Skip(lines.Count - Keep).ToList();
                Directory.CreateDirectory(Dir);
                Settings.SafeWrite(path, lines);
            }
            catch (Exception ex) { Log.Error(ex, "macro history"); }
        }

        /// <summary>The kept versions of a macro, newest first.</summary>
        public static List<Version> Load(string session, int slot)
        {
            try
            {
                string path = FileFor(session, slot);
                if (!File.Exists(path)) return new List<Version>();
                return File.ReadAllLines(path, Encoding.UTF8).Select(Parse).Where(v => v != null).Reverse().ToList();
            }
            catch { return new List<Version>(); }
        }

        static Version Parse(string line)
        {
            var f = line.Split('\t');
            if (f.Length < 3) return null;
            DateTime when;
            if (!DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out when)) return null;
            string name = "";
            try { name = Encoding.UTF8.GetString(Convert.FromBase64String(f[1])); } catch { }
            return new Version { When = when, Name = name, Raw = f[2] };
        }

        /// <summary>"Today 18:20", "Yesterday 09:05", "12 Dec 14:30".</summary>
        public static string WhenText(DateTime t)
        {
            var cc = CultureInfo.CurrentCulture;
            string time = t.ToString("t", cc);
            if (t.Date == DateTime.Today) return "Today " + time;
            if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday " + time;
            return t.ToString("d MMM", cc) + " " + time;
        }
    }
}
