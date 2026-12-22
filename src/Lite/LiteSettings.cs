using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AC.Lite
{
    /// <summary>What you picked, kept in %APPDATA%\Autoclicker Lite\settings.ini.</summary>
    sealed class LiteSettings
    {
        public const int DefaultKey = 0x75;   // F6, like the full app

        public int Count = 10, Per;                  // clicks per 0 second, 1 minute, 2 hour
        public int Button;                           // see LiteRun
        public bool Spot; public int SpotX, SpotY;
        public bool Limit; public int LimitClicks = 100;
        public int Key = DefaultKey;
        public bool OnTop = true;
        public int X = int.MinValue, Y = int.MinValue;   // where the window was

        public static readonly int[] MaxCount = { 100, 6000, 10000 };
        public const int MaxClicks = 1000000;
        static readonly double[] UnitMs = { 1000, 60000, 3600000 };

        public double Interval { get { return UnitMs[Per] / Count; } }

        static string File_ { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LiteInfo.Name, "settings.ini"); } }

        public static LiteSettings Load()
        {
            var s = new LiteSettings();
            try
            {
                if (File.Exists(File_))
                    foreach (var line in File.ReadAllLines(File_))
                    {
                        int eq = line.IndexOf('='), n;
                        if (eq > 0 && int.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                            s.Set(line.Substring(0, eq).Trim(), n);
                    }
            }
            catch { }   // can't read it: the defaults
            s.Count = Clamp(s.Count, 1, MaxCount[s.Per]);
            return s;
        }

        void Set(string key, int n)
        {
            switch (key)
            {
                case "count": Count = n; break;
                case "per": Per = Clamp(n, 0, 2); break;
                case "button": Button = Clamp(n, 0, 3); break;
                case "spot": Spot = n == 1; break;
                case "spotX": SpotX = n; break;
                case "spotY": SpotY = n; break;
                case "limit": Limit = n == 1; break;
                case "limitClicks": LimitClicks = Clamp(n, 1, MaxClicks); break;
                case "key": if (HotKey.Allowed(n)) Key = n; break;
                case "onTop": OnTop = n == 1; break;
                case "x": X = n; break;
                case "y": Y = n; break;
            }
        }

        public void Save()
        {
            var b = new StringBuilder();
            Action<string, int> add = (k, v) => b.Append(k).Append('=').Append(v.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            add("count", Count); add("per", Per); add("button", Button);
            add("spot", Spot ? 1 : 0); add("spotX", SpotX); add("spotY", SpotY);
            add("limit", Limit ? 1 : 0); add("limitClicks", LimitClicks);
            add("key", Key); add("onTop", OnTop ? 1 : 0); add("x", X); add("y", Y);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File_));
                File.WriteAllText(File_, b.ToString());
            }
            catch { }   // read-only profile: it just won't remember
        }

        public static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }
    }
}
