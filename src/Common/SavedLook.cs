using System;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace AC
{
    /// <summary>
    /// The app's look (theme, light mode, accent, own theme, icon colors) as saved in settings.ini.
    /// The app and Setup both use it, so the installer looks like the app. No settings yet (first install): the base theme.
    /// </summary>
    static class SavedLook
    {
        public const int LightTheme = 5;                    // Frost: pairs with a dark pick for light times
        public const int IconMatch = -1, IconOwn = 100;     // app icon colors: follow the accent / your own two colors

        /// <summary>The theme to show right now: your pick, or its light/dark pair when light mode follows Windows or the time of day.</summary>
        public static int Effective(int themeIdx, int themeAuto)
        {
            // a light pick is used for light times (and Aurora for dark); a dark pick pairs with Frost
            bool pickLight = Theme.Get(themeIdx).Light;
            int dark = pickLight ? 0 : themeIdx, light = pickLight ? themeIdx : LightTheme;
            if (themeAuto == 1) return WindowsIsLight() ? light : dark;
            if (themeAuto == 2) { int h = DateTime.Now.Hour; return h >= 7 && h < 19 ? light : dark; }
            return themeIdx;
        }

        public static bool WindowsIsLight()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v != 0;
                }
            }
            catch { return false; }
        }

        /// <summary>The two colors to draw the app icon in, or null to follow the accent.</summary>
        public static Color[] IconColors(int pick, Color top, Color bottom)
        {
            if (pick == IconOwn) return new[] { top, bottom };
            if (pick >= 0 && pick < Theme.Accents.Length) return new[] { Theme.Accents[pick].A, Theme.Accents[pick].B };
            return null;
        }

        public static bool ParseHexPair(string v, out Color a, out Color b)
        {
            a = b = Color.Empty;
            var parts = (v ?? "").Split(',');
            if (parts.Length != 2 || parts[0].Length != 6 || parts[1].Length != 6) return false;
            int x, y;
            if (!int.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out x) ||
                !int.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out y)) return false;
            a = Color.FromArgb(x | unchecked((int)0xFF000000));
            b = Color.FromArgb(y | unchecked((int)0xFF000000));
            return true;
        }

        /// <summary>
        /// Uses the look saved by the app (for Setup and the uninstaller). Returns false when there are no settings
        /// (first install): then it's the base theme with its own accent.
        /// </summary>
        public static bool ApplySaved()
        {
            Theme.Custom = null;
            Theme.UseTheme(0);
            Theme.UseAccent(Theme.Get(0).Accent);
            Theme.IconColors = null;
            string ini;
            try
            {
                ini = Path.Combine(AppInfo.DataDir, "settings.ini");
                if (!File.Exists(ini)) return false;
            }
            catch { return false; }
            try
            {
                int theme = 0, accent = Theme.Get(0).Accent, auto = 0, iconPick = IconMatch, n;
                bool useOwn = false;
                CustomTheme own = null;
                Color top = Color.FromArgb(124, 92, 255), bottom = Color.FromArgb(34, 193, 238);
                foreach (var line in File.ReadAllLines(ini))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    bool isInt = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                    switch (k)
                    {
                        case "theme": if (isInt) theme = Math.Max(0, Math.Min(Theme.Themes.Length - 1, n)); break;
                        case "accent": if (isInt) accent = Math.Max(0, Math.Min(Theme.Accents.Length - 1, n)); break;
                        case "themeAuto": if (isInt) auto = Math.Max(0, Math.Min(2, n)); break;
                        case "useOwnTheme": useOwn = v == "1"; break;
                        case "ownTheme": own = CustomTheme.Parse(v); break;
                        case "iconPick": if (isInt && (n == IconMatch || n == IconOwn || (n >= 0 && n < Theme.Accents.Length))) iconPick = n; break;
                        case "iconColors": { Color a, b; if (ParseHexPair(v, out a, out b)) { top = a; bottom = b; } } break;
                    }
                }
                if (own != null) Theme.Custom = own.Build();
                if (useOwn && own != null) theme = Theme.CustomIndex;
                Theme.UseTheme(Effective(theme, auto));
                Theme.UseAccent(accent);
                Theme.IconColors = IconColors(iconPick, top, bottom);
                return true;
            }
            catch
            {
                Theme.Custom = null;
                Theme.UseTheme(0);
                Theme.UseAccent(Theme.Get(0).Accent);
                Theme.IconColors = null;
                return false;
            }
        }
    }
}
