using System;
using System.Windows.Forms;

namespace AC
{
    partial class MainForm
    {
        PillButton btnOwnTheme;

        /// <summary>Opens the theme maker, starting from your own theme or the current one.</summary>
        void ShowThemeMaker(CustomTheme start = null)
        {
            if (start == null) start = cfg.OwnTheme ?? CustomTheme.From(Theme.ThemeIndex == Theme.CustomIndex ? 0 : Theme.ThemeIndex);
            using (var f = new ThemeMakerForm(start))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Result == null) return;
                SetOwnTheme(f.Result);
            }
        }

        /// <summary>Saves your own theme and switches to it.</summary>
        void SetOwnTheme(CustomTheme t)
        {
            cfg.OwnTheme = t;
            Theme.Custom = t.Build();
            UpdateOwnThemeButton();
            UseOwnTheme(true);
            Flash("Using your theme: " + Theme.Custom.Name);
        }

        /// <summary>Switches to your own theme (it comes with its accent).</summary>
        void UseOwnTheme(bool rebuilt = false)
        {
            if (Theme.Custom == null) { ShowThemeMaker(); return; }
            if (themePick.SelectedIndex != Theme.CustomIndex) { themePick.SelectedIndex = Theme.CustomIndex; return; }   // Changed applies it
            ApplyTheme(Theme.CustomIndex);
            if (rebuilt && Theme.ThemeIndex == Theme.CustomIndex) SwitchTheme(Theme.CustomIndex);   // same index, new colors
        }

        /// <summary>A theme code from the clipboard: opens it in the maker so you can look before using it.</summary>
        void PasteTheme()
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch { }
            var t = CustomTheme.Parse(text);
            if (t == null) { Flash("Copy a theme code first (it starts with \"" + CustomTheme.Prefix + "\")."); return; }
            ShowThemeMaker(t);
        }

        void UpdateOwnThemeButton()
        {
            if (btnOwnTheme == null) return;
            btnOwnTheme.Text = Theme.Custom == null ? "Make your own..." : "Edit " + Theme.Custom.Name + "...";
            btnOwnTheme.Invalidate();
        }
    }
}
