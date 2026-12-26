using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        private readonly ToolStripMenuItem _saveProjectItem = new ToolStripMenuItem(UiStrings.SaveProject)
        {
            ShortcutKeys = Keys.Control | Keys.S, Enabled = false,
        };
        private readonly ToolStripMenuItem _saveProjectAsItem = new ToolStripMenuItem(UiStrings.SaveProjectAs)
        {
            ShortcutKeys = Keys.Control | Keys.Shift | Keys.S, Enabled = false,
        };
        private readonly ToolStripMenuItem _openProjectFolderItem = new ToolStripMenuItem(UiStrings.OpenProjectFolder) { Enabled = false };
        private readonly ToolStripMenuItem _saveAndExitItem = new ToolStripMenuItem(UiStrings.SaveAndExit) { Enabled = false };
        private ProjectMode? _projectMode;
        private string? _projectPath;
        private LauncherProject? _openedProject;
        private bool _projectChanged;
        private bool _restoringProject;

        private EventHandler Command(LauncherAction action, Action execute) => (_, _) =>
        {
            this.RecordAction(action);
            execute();
        };

        private void BuildMenuBar()
        {
            var menu = new MenuStrip { BackColor = Canvas, ForeColor = Ink };
            var project = new ToolStripMenuItem(UiStrings.ProjectMenu);
            var create = new ToolStripMenuItem(UiStrings.NewProject, null,
                Command(LauncherAction.NewProject, () => _showProjectWindow(null, null, null)), Keys.Control | Keys.N);
            var open = new ToolStripMenuItem(UiStrings.OpenProjectMenuItem, null, Command(LauncherAction.OpenProject, OpenProject), Keys.Control | Keys.O);
            var recent = new ToolStripMenuItem(UiStrings.RecentProjects);
            recent.DropDown.ShowItemToolTips = true;
            project.DropDownOpening += (_, _) => PopulateRecentProjects(recent);
            var drafts = new ToolStripMenuItem(UiStrings.RecoverProjectDraft);
            drafts.DropDown.ShowItemToolTips = true;
            project.DropDownOpening += (_, _) => PopulateDraftMenu(drafts);
            _saveProjectItem.Click += Command(LauncherAction.SaveProject, () => SaveProject());
            _saveProjectAsItem.Click += Command(LauncherAction.SaveAs, () => SaveProject(saveAs: true));
            _openProjectFolderItem.Click += Command(LauncherAction.OpenFolder, () => OpenProjectFolder());
            _saveAndExitItem.Click += Command(LauncherAction.SaveAndExit, () => SaveAndExit());
            _flowPage.CompilingChanged += (_, _) =>
            {
                open.Enabled = recent.Enabled = !_flowPage.IsCompiling;
                _saveAndExitItem.Enabled = _projectMode.HasValue && !_flowPage.IsCompiling;
            };
            project.DropDownItems.AddRange(new ToolStripItem[]
            {
                create, open, recent, drafts, CreateProjectComparisonItem(), new ToolStripSeparator(),
                _saveProjectItem, _saveProjectAsItem, _openProjectFolderItem,
                new ToolStripSeparator(), _saveAndExitItem,
            });
            menu.Items.AddRange(new ToolStripItem[] { project, _editMenu, _generateMenu, CreateToolsMenu(), CreateLanguageMenu(), CreateHelpMenu() });
            MainMenuStrip = menu;
            menu.HandleCreated += (_, _) => QueueWindowRedraw();
            Controls.Add(menu);
        }

        private void PopulateRecentProjects(ToolStripMenuItem menu)
        {
            foreach (ToolStripItem item in menu.DropDownItems.Cast<ToolStripItem>().ToArray())
            {
                item.Dispose();
            }
            string[] paths = RecentProjects.Load();
            if (paths.Length == 0)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem(UiStrings.NoRecentProjects) { Enabled = false });
                return;
            }
            foreach (string path in paths)
            {
                string name = Path.GetFileNameWithoutExtension(path).Replace("&", "&&");
                menu.DropDownItems.Add(new ToolStripMenuItem(name, null, Command(LauncherAction.OpenRecent, () => OpenProjectFile(path)))
                {
                    ToolTipText = path,
                });
            }
        }

        private void OpenProject()
        {
            if (_flowPage.IsCompiling)
            {
                return;
            }
            using var dialog = new OpenFileDialog
            {
                Title = UiStrings.OpenProjectTitle, Filter = LauncherProject.Filter,
                DefaultExt = LauncherProject.Extension, RestoreDirectory = true,
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            OpenProjectFile(dialog.FileName);
        }

        internal void OpenProjectFile(string path)
        {
            try
            {
                string fullPath = Path.GetFullPath(path);
                LauncherProject project = LauncherProject.Load(fullPath);
                bool newWindow = _projectMode is ProjectMode mode && project.Mode != mode;
                if (!newWindow)
                {
                    if (!ConfirmProjectChange()) return;
                    // Flushing pending edits can change the same file we just read.
                    if (string.Equals(_projectPath, fullPath, StringComparison.OrdinalIgnoreCase))
                        project = LauncherProject.Load(fullPath);
                }
                if (project.Mode == ProjectMode.CppFlow && !project.UsesProjectFolder)
                {
                    string? destination = SelectProjectDestination(fullPath, false, UiStrings.ConvertCppProjectTitle);
                    if (destination is null) return;
                    fullPath = SaveCppFolder(project, destination);
                }
                if (newWindow)
                {
                    _showProjectWindow(project, fullPath, null);
                    return;
                }
                ApplyProject(project, fullPath);
                BeginInvoke((MethodInvoker)OfferOpenProjectDraft);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, UiStrings.OpenProjectFailedPrefix + error.Message, UiStrings.OpenProjectFailed,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string? SelectProjectDestination(string? path, bool inFolder, string title)
        {
            string? directory = Path.GetDirectoryName(path);
            if (inFolder) directory = Path.GetDirectoryName(directory);
            using var dialog = new SaveFileDialog
            {
                Title = title, Filter = LauncherProject.Filter,
                DefaultExt = LauncherProject.Extension, AddExtension = true, OverwritePrompt = false,
                FileName = Path.GetFileNameWithoutExtension(path) ?? UiStrings.LauncherName,
                InitialDirectory = Directory.Exists(directory) ? directory : string.Empty, RestoreDirectory = true,
            };
            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
        }

        private void StartCppProject()
        {
            if (_projectMode.HasValue) return;
            try
            {
                string? destination = SelectProjectDestination(null, false, UiStrings.SelectProjectParentAndName);
                if (destination is not null) RecentProjects.Record(CreateCppProject(destination));
            }
            catch (Exception error)
            {
                MessageBox.Show(this, UiStrings.SaveProjectFailedPrefix + error.Message, UiStrings.SaveProjectFailed,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string CreateCppProject(string selectedPath)
        {
            var project = CaptureProject(ProjectMode.CppFlow);
            string path = SaveCppFolder(project, selectedPath);
            LoadProject(project, path);
            return path;
        }

        private static string SaveCppFolder(LauncherProject project, string selectedPath)
        {
            // Legacy projects may contain embedded code or just popup definitions.
            // Never bind a new project to the old external source path.
            project.FlowCode = CppFlowProject.NormalizeCode(project.FlowCode ??
                CppFlowProject.GenerateTemplate(project.Popups.Select(popup => popup.CallName), UiLanguage.IsChinese));
            return project.SaveNewFolder(selectedPath);
        }

        private void ChooseProjectMode(ProjectMode mode)
        {
            if (_projectMode.HasValue)
            {
                return;
            }
            _projectMode = mode;
            Control activePage = mode == ProjectMode.Sequential ? _sequencePage : _flowPage;
            _workspace.SuspendLayout();
            try
            {
                _modePicker.Hide();
                activePage.BringToFront();
                activePage.Show();
            }
            finally
            {
                _workspace.ResumeLayout(performLayout: true);
            }
            _saveProjectItem.Enabled = _saveProjectAsItem.Enabled = true;
            _saveAndExitItem.Enabled = !_flowPage.IsCompiling;
            ConfigureWorkflowMenus(mode);
            UpdateProjectTitle();
            QueueWindowRedraw();
        }

        internal void ApplyProject(LauncherProject project, string path)
        {
            LoadProject(project, path);
            RecentProjects.Record(path);
        }

        private void LoadProject(LauncherProject project, string path)
        {
            ClearDraft();
            _restoringProject = true;
            try
            {
                ApplyProjectSettings(project);
                _flowPage.RestoreProject(project);
                SetProjectLocation(project, path);
                _projectChanged = false;
                ChooseProjectMode(project.Mode);
                UpdateProjectTitle();
            }
            finally
            {
                _restoringProject = false;
                _updatePopupMenuActions?.Invoke();
            }
        }

        private void ApplyProjectSettings(LauncherProject project)
        {
            _flowPage.DetachProjectSource();
            _popups.Clear();
            _popups.AddRange(project.Popups.Select(popup => popup.Clone()));
            _popupUndo.Clear();
            _popupRedo.Clear();
            _executableIcon = project.ExecutableIcon;
            _logFolder.Text = project.LogFolder;
            _useRuntimeFolder.Checked = project.UseRuntimeFolder;
            RefreshList(0);
        }

        private bool SaveProject(bool saveAs = false)
        {
            if (_projectMode is not ProjectMode mode)
            {
                return false;
            }
            if (!saveAs && mode == ProjectMode.CppFlow && !_flowPage.FlushProjectSource()) return false;
            string? path = _projectPath;
            bool createFolder = saveAs || path is null || _openedProject?.UsesProjectFolder != true;
            if (createFolder)
            {
                path = SelectProjectDestination(path, _openedProject?.UsesProjectFolder == true, UiStrings.SelectProjectParentAndName);
                if (path is null) return false;
            }

            try
            {
                LauncherProject project = CaptureProject(mode);
                _flowPage.CaptureProject(project, createFolder);
                if (createFolder)
                {
                    path = project.SaveNewFolder(path!);
                }
                else
                {
                    project.SaveInFolder(path!, _openedProject!, _flowPage.ProjectFlowBaseline);
                }
                _flowPage.UseSavedProject(project);
                SetProjectLocation(project, path!);
                _projectChanged = false;
                ClearDraft();
                UpdateProjectTitle();
                if (createFolder)
                {
                    RecentProjects.Record(path!);
                }
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, UiStrings.SaveProjectFailedPrefix + error.Message, UiStrings.SaveProjectFailed,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private void SetProjectLocation(LauncherProject? project, string? path)
        {
            _openedProject = project;
            _projectPath = path;
            _openProjectFolderItem.Enabled = path is not null;
        }

        private void OpenProjectFolder()
        {
            if (Path.GetDirectoryName(_projectPath) is not string directory)
            {
                return;
            }
            try
            {
                if (!Directory.Exists(directory))
                {
                    throw new DirectoryNotFoundException(UiStrings.ProjectFolderUnavailable);
                }
                using Process? explorer = Process.Start(new ProcessStartInfo(directory)
                {
                    UseShellExecute = true,
                    Verb = "open",
                });
            }
            catch (Exception error) when (error is Win32Exception || error is DirectoryNotFoundException)
            {
                MessageBox.Show(this, error.Message + "\n\n" + directory, UiStrings.OpenProjectFolderFailed,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveAndExit()
        {
            if (!_flowPage.IsCompiling && SaveProject())
            {
                Close();
            }
        }

        private void MarkProjectChanged()
        {
            if (_projectMode.HasValue && !_restoringProject && !Disposing && !IsDisposed)
            {
                if (!_projectChanged)
                {
                    _projectChanged = true;
                    UpdateProjectTitle();
                }
                _draftTimer.Start();
            }
        }

        private void UpdateProjectTitle()
        {
            if (_projectMode is not ProjectMode mode)
            {
                Text = UiStrings.NewProjectWindowTitle;
                return;
            }
            string project = _projectPath is null ? UiStrings.UntitledProject : Path.GetFileName(_projectPath);
            string modeName = mode == ProjectMode.Sequential ? UiStrings.SequentialMode : UiStrings.CppFlowMode;
            Text = UiStrings.ProjectWindowTitle(project, (_projectChanged ? "*" : string.Empty), modeName);
        }

        private bool ConfirmProjectChange()
        {
            bool cpp = _projectMode == ProjectMode.CppFlow;
            if (cpp && _flowPage.HasPendingSourceChanges && !_flowPage.FlushProjectSource())
            {
                return MessageBox.Show(this, UiStrings.DiscardUnsyncedSource, UiStrings.SaveProject,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;
            }
            if (!_projectChanged)
            {
                return true;
            }
            DialogResult result = MessageBox.Show(this, cpp ? UiStrings.ConfirmSaveCppSettings : UiStrings.ConfirmSaveChanges, UiStrings.SaveProject,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
            // Only discard the draft once switching projects or closing actually succeeds.
            return result == DialogResult.No || (result == DialogResult.Yes && SaveProject());
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown)
                {
                    SaveDraft();
                    return;
                }
                e.Cancel = !ConfirmProjectChange();
                if (!e.Cancel)
                {
                    ClearDraft();
                    _flowPage.SaveCompilerPreference();
                }
            }
        }
    }
}
