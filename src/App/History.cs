using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>One finished run.</summary>
    class RunRecord
    {
        public DateTime When;       // when it started (local time)
        public string Session = ""; // session name ("" = not a saved session)
        public string What = "";    // mode, or the macro's name
        public long Ms;             // active time
        public long Actions, Finds;
        public string Ended = "";   // why it stopped
    }

    /// <summary>
    /// Run history in %APPDATA%\Autoclicker\history.csv: one line per run, newest last.
    /// Keeps the last 1,000 runs so the file stays small.
    /// </summary>
    static class History
    {
        public const int Keep = 1000;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly object gate = new object();

        public static string FilePath { get { return Path.Combine(Settings.Folder, "history.csv"); } }

        public static void Add(RunRecord r)
        {
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(Settings.Folder);
                    File.AppendAllText(FilePath, Line(r) + "\r\n", Encoding.UTF8);
                    // trim now and then (not on every run): rewrite with the newest runs only
                    var fi = new FileInfo(FilePath);
                    if (fi.Length > 160 * 1024)
                    {
                        var lines = File.ReadAllLines(FilePath, Encoding.UTF8).Where(l => l.Length > 0).ToList();
                        if (lines.Count > Keep) Settings.SafeWrite(FilePath, lines.Skip(lines.Count - Keep));
                    }
                }
                catch (Exception ex) { Log.Error(ex, "history"); }
            }
        }

        public static List<RunRecord> Load()
        {
            var list = new List<RunRecord>();
            lock (gate)
            {
                try
                {
                    if (!File.Exists(FilePath)) return list;
                    foreach (var l in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        var r = Parse(l);
                        if (r != null) list.Add(r);
                    }
                }
                catch (Exception ex) { Log.Error(ex, "history read"); }
            }
            return list.Count > Keep ? list.Skip(list.Count - Keep).ToList() : list;
        }

        /// <summary>A session got a new name: its runs follow it.</summary>
        public static void RenameSession(string from, string to)
        {
            lock (gate)
            {
                try
                {
                    if (!File.Exists(FilePath)) return;
                    var rows = File.ReadAllLines(FilePath, Encoding.UTF8).Select(Parse).Where(r => r != null).ToList();
                    if (!rows.Any(r => string.Equals(r.Session, from, StringComparison.OrdinalIgnoreCase))) return;
                    foreach (var r in rows) if (string.Equals(r.Session, from, StringComparison.OrdinalIgnoreCase)) r.Session = to;
                    Settings.SafeWrite(FilePath, rows.Select(Line));
                }
                catch (Exception ex) { Log.Error(ex, "history rename"); }
            }
        }

        public static void Clear()
        {
            lock (gate) { try { File.Delete(FilePath); } catch { } }
        }

        /// <summary>A spreadsheet-friendly copy (with a header row).</summary>
        public static void Export(IEnumerable<RunRecord> rows, string path)
        {
            var sb = new StringBuilder("Started,Session,What,Seconds,Actions,Images found,Ended by\r\n");
            foreach (var r in rows)
                sb.Append(Csv(r.When.ToString("yyyy-MM-dd HH:mm:ss", Inv))).Append(',').Append(Csv(r.Session, true)).Append(',').Append(Csv(r.What, true)).Append(',')
                  .Append((r.Ms / 1000).ToString(Inv)).Append(',').Append(r.Actions.ToString(Inv)).Append(',').Append(r.Finds.ToString(Inv)).Append(',')
                  .Append(Csv(r.Ended, true)).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static string Line(RunRecord r)
        {
            return string.Join(",", new[] {
                r.When.ToString("yyyy-MM-ddTHH:mm:ss", Inv), Csv(r.Session), Csv(r.What),
                r.Ms.ToString(Inv), r.Actions.ToString(Inv), r.Finds.ToString(Inv), Csv(r.Ended) });
        }

        static RunRecord Parse(string line)
        {
            var f = Split(line);
            if (f.Count < 7) return null;
            DateTime when; long ms, act, fnd;
            if (!DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm:ss", Inv, DateTimeStyles.None, out when)) return null;
            long.TryParse(f[3], NumberStyles.Integer, Inv, out ms);
            long.TryParse(f[4], NumberStyles.Integer, Inv, out act);
            long.TryParse(f[5], NumberStyles.Integer, Inv, out fnd);
            return new RunRecord { When = when, Session = f[1], What = f[2], Ms = ms, Actions = act, Finds = fnd, Ended = f[6] };
        }

        static string Csv(string s, bool forSpreadsheet = false)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            // in an exported file, a leading = + - @ would make spreadsheets run it as a formula
            if (forSpreadsheet && s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return s.IndexOfAny(new[] { ',', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        static List<string> Split(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') q = false;
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == ',') { list.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            list.Add(sb.ToString());
            return list;
        }
    }
}
