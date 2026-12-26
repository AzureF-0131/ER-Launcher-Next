using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        private static readonly ProjectDraftStore DraftStore = new ProjectDraftStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ErrorReportMain", "Drafts"));
        private readonly Timer _draftTimer = new Timer { Interval = 15000 };
        private ProjectDraftStore.Lease? _draftLease;

        private LauncherProject CaptureProject(ProjectMode mode) => new LauncherProject
        {
            Popups = _popups.Select(popup => popup.Clone()).ToList(),
            LogFolder = _logFolder.Text,
            UseRuntimeFolder = _useRuntimeFolder.Checked,
            Mode = mode,
            ExecutableIcon = _executableIcon,
        };

        private void SyncDraftAfterSourceReplacement()
        {
            if (!_projectChanged || _restoringProject || _projectMode is not ProjectMode mode) return;
            if (_openedProject is { UsesProjectFolder: true } original)
            {
                var current = CaptureProject(mode);
                _flowPage.CaptureProject(current, createFolder: false);
                if (current.FlowCode == _flowPage.ProjectFlowBaseline && current.MatchesSavedSettings(original))
                {
                    ClearDraft();
                    _projectChanged = false;
                    UpdateProjectTitle();
                    return;
                }
            }
            // A previous autosave stopped the timer. Replace it immediately so a
            // crash cannot bring back discarded code or lose other pending edits.
            _draftTimer.Start();
            if (_draftLease is not null) SaveDraft();
        }

        private void SaveDraft()
        {
            if (!_projectChanged || _projectMode is not ProjectMode mode)
            {
                _draftTimer.Stop();
                return;
            }
            try
            {
                var draft = new ProjectDraft
                {
                    Settings = CaptureProject(mode),
                    ProjectPath = _projectPath,
                    SettingsFingerprint = _openedProject?.SettingsFingerprint,
                    SavedAtUtc = DateTime.UtcNow,
                };
                _flowPage.CaptureDraft(draft);
                _draftLease ??= DraftStore.Create();
                _draftLease.Save(draft);
                _draftTimer.Stop();
            }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error))
            {
                Trace.TraceWarning("Could not save project draft: {0}", error.Message);
                // Keep the previous complete snapshot and retry on the next tick.
            }
        }

        private void ClearDraft()
        {
            _draftTimer.Stop();
            if (_draftLease is not ProjectDraftStore.Lease lease) return;
            _draftLease = null;
            try { lease.Delete(); }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error))
            {
                Trace.TraceWarning("Could not delete project draft: {0}", error.Message);
            }
            finally { lease.Dispose(); }
        }

        private void PopulateDraftMenu(ToolStripMenuItem menu)
        {
            foreach (ToolStripItem item in menu.DropDownItems.Cast<ToolStripItem>().ToArray()) item.Dispose();
            var drafts = DraftStore.ListAvailable();
            if (drafts.Count == 0)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem(UiStrings.NoProjectDrafts) { Enabled = false });
                return;
            }
            foreach (ProjectDraftStore.Entry draft in drafts)
            {
                string caption = DraftCaption(draft).Replace("&", "&&");
                menu.DropDownItems.Add(new ToolStripMenuItem(caption, null, Command(LauncherAction.RecoverDraft,
                    () => OfferDraft(draft, newWindow: _projectMode.HasValue)))
                {
                    ToolTipText = draft.ProjectPath ?? string.Empty,
                });
            }
        }

        private static string DraftCaption(ProjectDraftStore.Entry draft)
        {
            string name = draft.ProjectPath is string path ? Path.GetFileNameWithoutExtension(path) : UiStrings.UntitledProject;
            string mode = draft.Mode == ProjectMode.Sequential ? UiStrings.SequentialMode : UiStrings.CppFlowMode;
            string time = draft.SavedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
            return $"{name} · {mode} · {time}";
        }

        internal void OfferStartupDraft()
        {
            ProjectDraftStore.Entry? draft = DraftStore.ListAvailable().FirstOrDefault();
            if (!_projectMode.HasValue && draft is not null) OfferDraft(draft, newWindow: false);
        }

        internal void OfferOpenProjectDraft()
        {
            if (_projectChanged || _projectPath is null) return;
            ProjectDraftStore.Entry? draft = DraftStore.ListAvailable().FirstOrDefault(entry =>
                string.Equals(entry.ProjectPath, _projectPath, StringComparison.OrdinalIgnoreCase));
            if (draft is not null) OfferDraft(draft, newWindow: false);
        }

        private void OfferDraft(ProjectDraftStore.Entry draft, bool newWindow)
        {
            ProjectDraftStore.Lease? lease = DraftStore.TryOpen(draft.Id);
            if (lease is null) return;
            try
            {
                DialogResult result = MessageBox.Show(this, DraftCaption(draft) + "\n\n" + UiStrings.ProjectDraftPrompt,
                    UiStrings.RecoverProjectDraft, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
                if (result == DialogResult.No)
                {
                    lease.Delete();
                }
                else if (result == DialogResult.Yes)
                {
                    if (newWindow || (_projectMode.HasValue && _projectMode != draft.Mode))
                    {
                        _showProjectWindow(null, null, lease);
                    }
                    else
                    {
                        RestoreDraft(lease);
                    }
                    lease = null;
                }
            }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error))
            {
                ReportDraftError(error);
            }
            finally { lease?.Dispose(); }
        }

        internal void RestoreDraft(ProjectDraftStore.Lease lease)
        {
            try
            {
                string? path = RestoreDraftCore(lease, previous =>
                    SelectProjectDestination(previous, false, UiStrings.RestoreCppDraftTitle));
                if (path is not null) RecentProjects.Record(path);
            }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error) || error is ArgumentException ||
                error is Win32Exception || error is NotSupportedException)
            {
                lease.Dispose();
                ReportDraftError(error);
            }
        }

        private string? RestoreDraftCore(ProjectDraftStore.Lease lease, Func<string?, string?> selectFolder)
        {
            ProjectDraft draft = lease.Read();
            draft.Settings.ValidateSettings();
            LauncherProject? original = FindDraftOriginal(draft);
            if (draft.Settings.Mode == ProjectMode.CppFlow && original?.UsesProjectFolder != true)
            {
                // Preserve the draft if creation fails or the user cancels. A detached
                // snapshot must never write to an external path recorded by an older build.
                using (lease)
                {
                    string? destination = selectFolder(draft.ProjectPath);
                    if (string.IsNullOrEmpty(destination)) return null;
                    draft.Settings.FlowCode = draft.FlowCode ?? original?.FlowCode;
                    draft.Settings.FlowPackage = draft.FlowPackage ?? original?.FlowPackage;
                    string path = SaveCppFolder(draft.Settings, destination!);
                    LoadProject(draft.Settings, path);
                    lease.Delete();
                    return path;
                }
            }
            ClearDraft();
            _restoringProject = true;
            try
            {
                ApplyProjectSettings(draft.Settings);
                _flowPage.RestoreDraft(draft, original);
                if (draft.Settings.Mode == ProjectMode.CppFlow) _flowPage.CheckProjectSource();
                SetProjectLocation(original, original is null ? null : draft.ProjectPath);
                ChooseProjectMode(draft.Settings.Mode);
                _projectChanged = true;
                UpdateProjectTitle();
            }
            finally
            {
                _restoringProject = false;
                _updatePopupMenuActions?.Invoke();
            }
            _draftLease = lease;
            if (draft.Settings.Mode == ProjectMode.CppFlow) SyncDraftAfterSourceReplacement();
            if (original is null && draft.ProjectPath is not null)
            {
                MessageBox.Show(this, UiStrings.DraftOriginalChanged, UiStrings.RecoverProjectDraft,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return _projectPath;
        }

        private static LauncherProject? FindDraftOriginal(ProjectDraft draft)
        {
            if (draft.ProjectPath is null || draft.SettingsFingerprint is null) return null;
            try
            {
                LauncherProject project = LauncherProject.Load(draft.ProjectPath);
                return project.Mode == draft.Settings.Mode && project.SettingsFingerprint == draft.SettingsFingerprint ? project : null;
            }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error) || error is ArgumentException)
            {
                return null;
            }
        }

        private void ReportDraftError(Exception error) => MessageBox.Show(this,
            UiStrings.ProjectDraftError + "\n\n" + error.Message, UiStrings.RecoverProjectDraft, MessageBoxButtons.OK, MessageBoxIcon.Error);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _draftTimer.Dispose();
                _draftLease?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
