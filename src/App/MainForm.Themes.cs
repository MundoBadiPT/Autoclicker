using System;
using System.Windows.Forms;

namespace AC
{
    partial class MainForm
    {
        ThemeDrop themeDrop;

        /// <summary>Drops the theme table under the Settings theme button.</summary>
        void ShowThemeTable()
        {
            if (DropGuard.JustClosed(themeDrop)) return;   // the click that closed it: stay closed
            var list = new ThemeTable(cfg.ThemeIdx, Math.Max(themeDrop.Width, Theme.S(456)));
            list.Picked += k => BeginInvoke(new Action(() => PickTheme(k)));
            themeDrop.Open = true;
            var dd = ThemeTable.ShowUnder(themeDrop, list);
            dd.Closed += (s, e) => themeDrop.Open = false;
        }

        /// <summary>The title bar's theme chip: the same table, with a way to the rest of the look settings.</summary>
        void ShowThemeMenu()
        {
            if (DropGuard.JustClosed(themeChip)) return;
            var list = new ThemeTable(cfg.ThemeIdx, Theme.S(456), "Accent, light mode and app size...");
            list.Picked += k => BeginInvoke(new Action(() => PickTheme(k)));
            list.Footer += () => BeginInvoke(new Action(() => SelectTab(TabSettings)));
            ThemeTable.ShowUnder(themeChip, list);
        }

        /// <summary>Uses a theme picked in either table.</summary>
        void PickTheme(int k)
        {
            themeDrop.SelectedIndex = k;
            ApplyTheme(k);
        }
    }
}
