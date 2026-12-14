using System;
using System.Linq;

namespace AC
{
    partial class MainForm
    {
        // (the details view comes next; for now the row's button opens its menu)
        void OpenSessionDetails(SessionInfo info)
        {
            var row = sessionList.Rows.OfType<SessionRow>().FirstOrDefault(r => r.Info.Path == info.Path);
            if (row != null) ShowSessionMenu(row);
        }
        void RefreshSessionDetails() { }
        void CloseSessionDetails() { }
        void SessionRenamed(string from, string to) { }

        bool DeleteSessionFile(SessionInfo info)
        {
            if (ChoiceForm.Ask(this, "Delete \"" + info.Name + "\"?", "It can't be brought back.", -1, "Delete", "Cancel") != 0) return false;
            try { System.IO.File.Delete(info.Path); }
            catch (Exception ex) { Flash("Couldn't delete: " + ex.Message); return false; }
            Flash("Deleted \"" + info.Name + "\"");
            return true;
        }
    }
}
