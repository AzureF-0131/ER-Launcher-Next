using System;
using System.Drawing;
using System.IO;
using System.Security;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed partial class CppFlowPage
    {
        private readonly Timer _syncTimer = new Timer { Interval = 350 };
        private readonly ToolTip _sourceTips = new ToolTip();
        private readonly LinkLabel _sourceState = new LinkLabel
        {
            Name = "sourceState", AutoSize = true, Anchor = AnchorStyles.Right,
            Margin = new Padding(3, 0, 3, 0), ForeColor = MutedInk,
            LinkColor = UseSystemColors ? SystemColors.HotTrack : Color.Firebrick,
        };
        private bool _syncing, _sourceIssue, _writeScheduled;
        private (DateTime Modified, long Length)? _lastRead;
        private int _idleTicks;

        internal bool HasPendingSourceChanges => _projectFlowPath != null && _draft != ProjectFlowBaseline;
        internal bool CanOpenInEditor => _projectFlowPath != null && !_compiling;

        internal void OpenInEditor()
        {
            if (!CanOpenInEditor || !FlushProjectSource() || _projectFlowPath is not string path) return;
            this.RecordAction(LauncherAction.OpenInEditor);
            try { ExternalEditor.OpenWith(this, path); }
            catch (Exception error) { SetStatus(UiStrings.OpenEditorFailed, error.Message, error: true); }
        }

        private void BindProjectSource(LauncherProject? project, string? baseline)
        {
            DetachProjectSource();
            if (project is { UsesProjectFolder: true, Mode: ProjectMode.CppFlow } && project.FlowSourcePath is string path)
            {
                _projectFlowPath = path;
                ProjectFlowBaseline = baseline;
                _source.Text = path;
                _sourceTips.SetToolTip(_source, path);
                _syncTimer.Start();
            }
        }

        internal void DetachProjectSource()
        {
            _syncTimer.Stop();
            _projectFlowPath = null;
            ProjectFlowBaseline = null;
            _source.Text = "";
            _sourceTips.SetToolTip(_source, null);
            _lastRead = null;
            _idleTicks = 0;
            _writeScheduled = false;
            ShowSourceState();
        }

        private void ShowSourceState(string? issue = null)
        {
            _sourceIssue = issue != null;
            string title = issue ?? ("flow.cpp · " + UiStrings.CodeLimitTitle(EditorLimit));
            if (_sourceState.Text == title) return;
            _sourceState.Text = title;
            _sourceState.LinkArea = new LinkArea(0, issue == null ? 0 : title.Length);
            _sourceState.TabStop = issue != null;
        }

        private void ReplaceFlowCode(string code)
        {
            DisplayCode(code);
            if (_projectFlowPath == null) return;
            ScheduleSourceWrite();
            ProjectChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ScheduleSourceWrite()
        {
            if (_projectFlowPath == null) return;
            // Coalesce typing, paired-character insertion, and popup/template updates.
            _writeScheduled = true;
            _syncTimer.Stop();
            _syncTimer.Start();
        }

        private static (DateTime Modified, long Length) Stamp(string path)
        {
            var file = new FileInfo(path);
            return (file.LastWriteTimeUtc, file.Length);
        }

        private void PollProjectSource()
        {
            if (_projectFlowPath == null || _syncing || _compiling || IsDisposed) return;
            // A metadata check also works for editors that save via rename. Recheck
            // content periodically in case a replacement preserved size and timestamp.
            if (!_writeScheduled && !_sourceIssue && ++_idleTicks < 30)
            {
                try { if (_lastRead == Stamp(_projectFlowPath)) return; }
                catch (Exception error) when (IsSourceError(error)) { }
            }
            CheckProjectSource();
        }

        internal void CheckProjectSource() => SyncProjectSource(interactive: false);
        internal bool FlushProjectSource() => SyncProjectSource(interactive: true);

        private static bool IsSourceError(Exception error) => error is IOException or UnauthorizedAccessException or
            InvalidDataException or SecurityException or ArgumentException or NotSupportedException;

        private bool SyncProjectSource(bool interactive)
        {
            if (_projectFlowPath is not string path) return true;
            if (_syncing || IsDisposed || Disposing) return false;
            _syncing = true;
            _idleTicks = 0;
            try
            {
                ProjectFlowFile? disk;
                (DateTime Modified, long Length)? before = null;
                try
                {
                    before = Stamp(path);
                    disk = ProjectFlowFile.Read(path);
                }
                catch (FileNotFoundException)
                {
                    ShowSourceState(UiStrings.FlowMissing);
                    if (!interactive || MessageBox.Show(this, UiStrings.RecreateFlow, UiStrings.FlowSource,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return false;
                    disk = null;
                }

                bool useEditor = disk == null || HasPendingSourceChanges;
                if (disk != null && useEditor && disk.Code != ProjectFlowBaseline && disk.Code != _draft)
                {
                    ShowSourceState(UiStrings.ResolveFlowConflict);
                    if (!interactive) return false;
                    var choice = MessageBox.Show(this, UiStrings.ChooseFlowVersion, UiStrings.FlowSource,
                        MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
                    if (choice == DialogResult.Cancel) return false;
                    useEditor = choice == DialogResult.Yes;
                    if (!useEditor) disk = ProjectFlowFile.Read(path);
                }

                bool changed = _writeScheduled || _draft != ProjectFlowBaseline || disk?.Code != _draft;
                if (useEditor && disk?.Code != _draft)
                {
                    ProjectFlowFile.Write(path, _draft, disk);
                    _lastRead = null;
                }
                else
                {
                    if (disk!.Code != _draft)
                    {
                        int caret = _template.SelectionStart;
                        DisplayCode(disk.Code);
                        _template.Select(Math.Min(caret, _template.TextLength), 0);
                        _template.ScrollToCaret();
                    }
                    _lastRead = before;
                }

                ProjectFlowBaseline = _draft;
                _writeScheduled = false;
                ShowSourceState();
                if (changed) SourceReplaced?.Invoke(this, EventArgs.Empty);
                return true;
            }
            catch (Exception error) when (IsSourceError(error))
            {
                ShowSourceState(UiStrings.RetryFlowSync);
                if (interactive)
                    MessageBox.Show(this, UiStrings.SourceSyncFailed + "\n\n" + error.Message, UiStrings.FlowSource,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            finally { _syncing = false; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _syncTimer.Dispose();
                _sourceTips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
