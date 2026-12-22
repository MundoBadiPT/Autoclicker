using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // How a logic row looks: a colored square tag (IF, ELSE, LOOP, END), then the block's sentence ("hp is below 30"),
    // a time limit, and a fold button with how many steps it holds. End rows offer the branches the block can still get.
    partial class StepRow
    {
        // zones: 0 tag (change / menu), 15 the sentence (edit it), 13 the time limit, 14 fold, 20+ "+ Else if" buttons on End rows

        static readonly string[] BranchAdd = { "+ Else if", "+ Else", "+ Timed out", "+ If it fails", "+ Option", "+ Case" };

        string TagText
        {
            get
            {
                return Logic.Tag(S);
            }
        }

        Font TagFont { get { return Theme.F(10f, true); } }

        RectangleF TagRect
        {
            get
            {
                float w = TextRenderer.MeasureText(TagText, TagFont, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(16);
                return new RectangleF(Theme.SF(38), PillY, Math.Max(Theme.SF(40), Math.Min(Theme.SF(100), w)), Theme.SF(28));
            }
        }

        /// <summary>The row's words can be changed by clicking them.</summary>
        bool SentenceEditable
        {
            get
            {
                switch (S.Kind)
                {
                    case StepKind.Block: return Logic.BT(S) != BlockType.Random && Logic.BT(S) != BlockType.Try;
                    case StepKind.Branch:
                        var t = Logic.RT(S);
                        return t == BranchType.ElseIf || t == BranchType.Option || t == BranchType.Case;
                    case StepKind.Call: return true;
                }
                return false;
            }
        }

        /// <summary>While, Until, Wait until, Whenever and Choose-by-picture have a time limit (or how often they check).</summary>
        bool HasLimit
        {
            get
            {
                if (Places.IsMove(S) || Places.IsWay(S) || Places.IsLost(S) || Places.IsPlace(S)) return true;
                if (S.Kind != StepKind.Block) return false;
                var t = Logic.BT(S);
                return t == BlockType.While || t == BlockType.Until || t == BlockType.WaitUntil || t == BlockType.Whenever || (t == BlockType.Choose && S.X == 1);
            }
        }

        RectangleF FoldRect { get { return InsideCount >= 0 ? new RectangleF(DetailsEnd - Theme.SF(46), PillY, Theme.SF(46), Theme.SF(28)) : RectangleF.Empty; } }

        RectangleF LimitRect
        {
            get
            {
                if (!HasLimit) return RectangleF.Empty;
                float right = FoldRect.IsEmpty ? DetailsEnd : FoldRect.X - Theme.SF(4);
                return new RectangleF(right - Theme.SF(70), PillY, Theme.SF(70), Theme.SF(28));
            }
        }

        RectangleF SentenceRect
        {
            get
            {
                if (S.Kind == StepKind.End) return RectangleF.Empty;
                float x = TagRect.Right + Theme.SF(6);
                float right = !LimitRect.IsEmpty ? LimitRect.X - Theme.SF(4) : !FoldRect.IsEmpty ? FoldRect.X - Theme.SF(4) : DetailsEnd;
                return new RectangleF(x, PillY, Math.Max(Theme.SF(30), right - x), Theme.SF(28));
            }
        }

        /// <summary>End rows: the "+ Else if" style buttons, left to right.</summary>
        RectangleF AddRect(int k)
        {
            float x = TagRect.Right + Theme.SF(6);
            for (int i = 0; i < AddBranches.Count; i++)
            {
                float w = TextRenderer.MeasureText(BranchAdd[(int)AddBranches[i]], Theme.F(10.5f, true), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(16);
                if (x + w > DetailsEnd) return RectangleF.Empty;
                if (i == k) return new RectangleF(x, PillY, w, Theme.SF(28));
                x += w + Theme.SF(4);
            }
            return RectangleF.Empty;
        }

        int LogicZoneAt(Point p)
        {
            if (TagRect.Contains(p)) return 0;
            if (Icon(0).Contains(p)) return 8;
            if (Icon(1).Contains(p)) return 4;
            if (FoldRect.Contains(p)) return 14;
            if (LimitRect.Contains(p)) return 13;
            if (S.Kind == StepKind.End)
                for (int k = 0; k < AddBranches.Count; k++) if (AddRect(k).Contains(p)) return 20 + k;
            if (SentenceEditable && SentenceRect.Contains(p)) return 15;
            if (NoteTag.Contains(p)) return 9;
            if (InsertStrip.Contains(p)) return 12;
            return -1;
        }

        string LogicTip(int z)
        {
            if (Problem != null && (z < 0 || z == 0)) return Problem;
            switch (z)
            {
                case 0:
                    return S.Kind == StepKind.Block ? "Change the kind of block, fold it, or take it apart"
                         : S.Kind == StepKind.Jump ? "Change what it does (Break, Next lap, Stop, Restart, Return)"
                         : "Options for this " + Logic.Title(S);
                case 15:
                    if (Logic.HasCond(S)) return (S.Kind == StepKind.Branch ? "Else if " : Logic.BlockNames[(int)Logic.BT(S)] + " ") + Logic.RowText(S) + ".\nClick to change the check (no typing needed).";
                    if (Places.IsPlace(S)) return "A screen of your game. It's recognized when " + (string.IsNullOrWhiteSpace(S.Goto) ? "(nothing yet)" : Logic.DescribeText(S.Goto)) + ".\nThe steps inside are what to do there. Click for its name and how it's recognized.";
                    if (Places.IsPop(S)) return "A pop-up that can show up anywhere. It's there when " + (string.IsNullOrWhiteSpace(S.Goto) ? "(nothing yet)" : Logic.DescribeText(S.Goto)) + ".\nThe steps inside close it, then the macro goes on. Click for its name and how it's recognized.";
                    if (Places.IsMap(S)) return "Goes to the place whose turn it is and does its steps. Timed places come first when they're due.\nClick to open the map, and click a place there to set how often.";
                    if (Places.IsWay(S)) return "The steps that lead from one place to the other. Go to plays them when it needs this way.\nClick to open the map.";
                    if (Places.IsLost(S)) return "What to do when no place is recognized, like pressing Esc.";
                    if (Places.IsGo(S)) return "Finds its own way to this place from wherever it is. Click to pick another place.";
                    if (Places.IsHere(S)) return "Looks which place is on the screen and plays that place's steps.";
                    if (Logic.IsGroup(S)) return "The group's name. Click to rename it. Its steps run once, in order.";
                    if (S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Loop) return "How many times. Click to change.";
                    if (S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Action) return "The action's name. Call it from anywhere with a Call step.";
                    if (S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Idle) return "The steps inside run once you leave the mouse and keyboard alone this long.\nIf you touch them while the steps run, it stops and starts over when you're away again.\nClick to change the time.";
                    if (S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Choose) return "What it chooses by. Click to change.";
                    if (S.Kind == StepKind.Call) return "The action to run. Click to pick another.";
                    if (S.Kind == StepKind.Branch && Logic.RT(S) == BranchType.Option) return "How likely this option is, compared to the others. Click to change.";
                    if (S.Kind == StepKind.Branch && Logic.RT(S) == BranchType.Case) return "When it matches this, the steps below run. Click to change.";
                    return null;
                case 13:
                    if (Places.IsWay(S)) return "How long it may take to arrive once the steps are done, before it counts as failed. Click to change.";
                    if (Places.IsLost(S)) return "How long the screen must be unknown before these steps run. Click to change.";
                    if (Places.IsGo(S)) return "The longest the whole trip may take. After that the step fails (a Try catches it). Click to change.";
                    if (Places.IsMap(S)) return "The longest the trip to a place may take. Then it's the next place's turn. Click to change.";
                    if (Places.IsPlace(S)) return "How often Play the map comes here. Click to change.";
                    if (Places.IsHere(S)) return "The longest it looks for a place it knows. After that the step fails. Click to change.";
                    var t = Logic.BT(S);
                    return t == BlockType.Whenever ? "How often it checks. Click to change."
                         : t == BlockType.WaitUntil ? "The longest it waits. After that, Timed out runs. Click to change."
                         : t == BlockType.Choose ? "The longest it looks for a picture. Click to change."
                         : "Time limit: the loop stops after this long, even if the check says go on. Click to change.";
                case 14: return S.Y2 == 1 ? "Show the steps inside" : "Fold: hide the steps inside";
                case 4: return "More: fold, wrap, take apart, copy, delete";
                case 8: return S.Off ? "Turned off: the run skips the whole block. Click to turn it on." : "On. Click to turn it off (the run skips the whole block).";
                case 9: return "Click to edit the note";
                case 12: return "Insert a step below this one";
            }
            if (z >= 20 && z - 20 < AddBranches.Count)
            {
                switch (AddBranches[z - 20])
                {
                    case BranchType.ElseIf: return "Add another check: runs when the ones above were false and this one is true";
                    case BranchType.Else: return "Add steps that run when nothing above was true";
                    case BranchType.TimedOut: return "Add steps that run when the wait ran out of time";
                    case BranchType.IfFails: return "Add steps that run when a step above fails";
                    case BranchType.Option: return "Add another option to pick from";
                    case BranchType.Case: return "Add another case to choose";
                }
            }
            return z < 0 && !string.IsNullOrEmpty(S.Note) ? "Note: " + S.Note : null;
        }

        static Color TextOn(Color c)
        {
            double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return l > 0.6 ? Color.FromArgb(24, 24, 32) : Color.White;
        }

        void DrawLogic(Graphics g)
        {
            Color lc = LogicColor == Color.Empty ? Theme.Accent2 : LogicColor;
            float a = Alpha * (S.Off ? 0.5f : 1f);

            // the tag: a solid square of the block's color (End is quieter)
            var tr = TagRect;
            bool hot = zone == 0 && !Locked;
            if (S.Kind == StepKind.End)
            {
                using (var b = new SolidBrush(Theme.Fade(lc, (hot ? 0.36f : 0.24f) * a))) g.FillRectangle(b, tr);
                Theme.DrawText(g, TagText, TagFont, Theme.Fade(lc, a), tr);
            }
            else
            {
                using (var b = new SolidBrush(Theme.Fade(hot ? ControlPaint.Light(lc, 0.25f) : lc, a))) g.FillRectangle(b, tr);
                Theme.DrawText(g, TagText, TagFont, TextOn(lc), tr);
                if (S.Off)
                    using (var pen = new Pen(TextOn(lc), Theme.SF(1.2f)))
                        g.DrawLine(pen, tr.X + Theme.SF(6), tr.Y + tr.Height / 2f, tr.Right - Theme.SF(6), tr.Y + tr.Height / 2f);
            }
            if (Problem != null)
                using (var pen = new Pen(Theme.Danger1, Theme.SF(2))) g.DrawRectangle(pen, tr.X, tr.Y, tr.Width, tr.Height);

            if (S.Kind == StepKind.End)
            {
                if (AddBranches.Count == 0)
                {
                    var er = new RectangleF(tr.Right + Theme.SF(8), 0, Math.Max(1, DetailsEnd - tr.Right - Theme.SF(8)), Height);
                    Theme.DrawText(g, Sentence ?? "", Theme.F(10.5f), Theme.Fade(Theme.Faint, a), er, StringAlignment.Near);
                }
                for (int k = 0; k < AddBranches.Count; k++)
                {
                    var ar = AddRect(k);
                    if (ar.IsEmpty) break;
                    bool h = zone == 20 + k && !Locked;
                    using (var b = new SolidBrush(h ? Theme.Fade(lc, 0.3f) : Theme.Track)) g.FillRectangle(b, ar);
                    using (var pen = new Pen(Theme.Fade(lc, 0.55f * a), 1f)) g.DrawRectangle(pen, ar.X, ar.Y, ar.Width - 1, ar.Height - 1);
                    Theme.DrawText(g, BranchAdd[(int)AddBranches[k]], Theme.F(10.5f, true), Theme.Fade(h ? Theme.Text : lc, a), ar);
                }
                DrawNoteTag(g);
                return;
            }

            // the sentence
            var sr = SentenceRect;
            string words = Sentence ?? Logic.RowText(S);
            bool empty = string.IsNullOrWhiteSpace(words) && Logic.HasCond(S);
            if (empty) words = "Pick a check";
            if (SentenceEditable)
            {
                bool sh = zone == 15 && !Locked;
                using (var path = Theme.Round(sr, Theme.SF(8)))
                {
                    using (var b = new SolidBrush(sh ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                    if (empty) using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.6f), 1f)) g.DrawPath(pen, path);
                }
            }
            float chipW = 0;
            if (!string.IsNullOrEmpty(Chip))
            {
                // live: TRUE / FALSE / lap 2 of 5, at the right end of the sentence
                var cf = Theme.F(9.5f, true);
                chipW = TextRenderer.MeasureText(Chip, cf, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(12);
                var cr = new RectangleF(sr.Right - chipW - Theme.SF(4), sr.Y + Theme.SF(5), chipW, sr.Height - Theme.SF(10));
                using (var b = new SolidBrush(ChipColor == Color.Empty ? Theme.Accent2 : ChipColor)) g.FillRectangle(b, cr);
                Theme.DrawText(g, Chip, cf, TextOn(ChipColor == Color.Empty ? Theme.Accent2 : ChipColor), cr);
                chipW += Theme.SF(6);
            }
            var wr = new RectangleF(sr.X + Theme.SF(8), sr.Y, Math.Max(1, sr.Width - Theme.SF(14) - chipW), sr.Height);
            bool strong = SentenceEditable && !empty;
            Color wc = empty ? Theme.Accent2 : SentenceEditable ? Theme.Text : Theme.Muted;
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(Theme.Fade(wc, a)))
                g.DrawString(words, Theme.F(11f, strong), b, wr, sf);

            // the time limit
            var lr = LimitRect;
            if (!lr.IsEmpty)
            {
                bool lh = zone == 13 && !Locked;
                using (var path = Theme.Round(lr, Theme.SF(8)))
                using (var b = new SolidBrush(lh ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                string lt = Places.IsPlace(S) ? Places.Often(S) : Places.IsWay(S) ? "in " + Logic.TimeText(S.Ms > 0 ? S.Ms : Places.ArriveMs)
                          : Places.IsLost(S) ? "after " + Logic.TimeText(S.Ms > 0 ? S.Ms : Places.LostMs)
                          : S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Whenever ? "every " + Logic.TimeText(Math.Max(50, S.Ms))
                          : S.Ms > 0 ? "max " + Logic.TimeText(S.Ms) : "no limit";
                Theme.DrawText(g, lt, Theme.F(10f, true), Theme.Fade(S.Ms > 0 || (S.Kind == StepKind.Block && Logic.BT(S) == BlockType.Whenever) ? Theme.Text : Theme.Muted, a), lr);
            }

            // fold: a chevron and how many steps it holds
            var fr = FoldRect;
            if (!fr.IsEmpty)
            {
                bool fh = zone == 14 && !Locked;
                using (var b = new SolidBrush(fh ? Theme.Fade(lc, 0.3f) : Theme.Fade(lc, 0.12f))) g.FillRectangle(b, fr);
                bool folded = S.Y2 == 1;
                Glyphs.Draw(g, folded ? "right" : "down", fr.X + Theme.SF(12), fr.Y + fr.Height / 2f, Theme.SF(10), Theme.Fade(lc, a));
                Theme.DrawText(g, InsideCount.ToString(), Theme.F(10.5f, true), Theme.Fade(fh ? Theme.Text : lc, a),
                    new RectangleF(fr.X + Theme.SF(20), fr.Y, fr.Width - Theme.SF(22), fr.Height));
            }
            DrawNoteTag(g);
        }

        void DrawNoteTag(Graphics g)
        {
            if (string.IsNullOrEmpty(S.Note)) return;
            var tg = NoteTag;
            if (tg.IsEmpty) return;
            using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, (zone == 9 && !Locked ? 0.24f : 0.13f) * Alpha))) g.FillRectangle(b, tg);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Center })
            using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, Alpha)))
                g.DrawString(S.Note, Theme.F(10.5f, true), b, tg, sf);
        }
    }
}
