using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        private const int PopupHistoryLimit = 50;
        private readonly List<(PopupDefinition[] Popups, int Selection, string? RestoreCode, string? ExpectedCode)> _popupUndo = new();
        private readonly List<(PopupDefinition[] Popups, int Selection, string? RestoreCode, string? ExpectedCode)> _popupRedo = new();

        private (PopupDefinition[] Popups, int Selection, string? RestoreCode, string? ExpectedCode) CapturePopupList(
            string? restoreCode = null, string? expectedCode = null) =>
            (_popups.Select(popup => popup.Clone()).ToArray(), _projectMode == ProjectMode.CppFlow
                ? _flowPage.SelectedPopupIndex : _selectedSequenceIndex, restoreCode, expectedCode);

        private void RecordPopupChange(CppPopupRename? rename = null)
        {
            if (_popupUndo.Count == PopupHistoryLimit) _popupUndo.RemoveAt(0);
            _popupUndo.Add(rename is { CallCount: > 0 }
                ? CapturePopupList(rename.OriginalCode, rename.UpdatedCode) : CapturePopupList());
            _popupRedo.Clear();
        }

        private bool RestorePopupList(bool redo)
        {
            var history = redo ? _popupRedo : _popupUndo;
            if (!_projectMode.HasValue || _flowPage.IsCompiling || history.Count == 0) return false;

            this.RecordAction(redo ? LauncherAction.RedoList : LauncherAction.UndoList);
            var snapshot = history[history.Count - 1];
            if (snapshot.ExpectedCode is string expected && !_flowPage.MatchesRenameSource(expected))
            {
                MessageBox.Show(this, UiStrings.RenameHistorySourceChanged, UiStrings.RenamePopupCall,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return true;
            }
            (redo ? _popupUndo : _popupRedo).Add(CapturePopupList(snapshot.ExpectedCode, snapshot.RestoreCode));
            history.RemoveAt(history.Count - 1);
            _popups.Clear();
            _popups.AddRange(snapshot.Popups);
            RefreshList(snapshot.Selection);
            if (snapshot.RestoreCode is string code) _flowPage.ApplyPopupRenameCode(code);
            MarkProjectChanged();
            return true;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            bool undo = keyData == (Keys.Control | Keys.Z);
            bool redo = keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z);
            if ((undo || redo) && !_logFolder.Focused && !_flowPage.HasTextInputFocus && RestorePopupList(redo))
            {
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }
    }
}
