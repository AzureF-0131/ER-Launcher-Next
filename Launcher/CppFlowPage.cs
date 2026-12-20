using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed class CppFlowPage : UserControl
    {
        private const int EditorLimit = 4000;
        private const string CompilerSettingsKey = @"Software\ErrorReportMain\Launcher";
        private const string CompilerSettingsValue = "CompilerPath";
        private readonly IReadOnlyList<PopupDefinition> _popups;
        private readonly Func<string?> _getExecutableIcon;
        private readonly DataGridView _grid = new DataGridView();
        private readonly CppCodeEditor _template = new CppCodeEditor();
        private readonly Label _codeWarning = NewLabel(UiStrings.CodeLimitWarning(EditorLimit));
        private readonly TextBox _source = new TextBox { ReadOnly = true };
        private readonly Button _refresh = new Button();
        private readonly Button _restoreTemplate = new Button();
        private readonly Button _clearCode = new Button();
        private readonly Button _exportPackage;
        private readonly TextBox _compiler = new TextBox();
        private readonly Label _compilerHint = NewLabel(string.Empty);
        private readonly Label _status = new Label();
        private readonly LinkLabel _details = new LinkLabel { Text = UiStrings.ViewDetails, AutoSize = true, Visible = false };
        private readonly Button _probe = new Button();
        private readonly Button _debug = new Button();
        private readonly Button _build = new Button();
        private readonly TableLayoutPanel _content;
        private readonly TableLayoutPanel _paths;
        private string _detailsText = string.Empty;
        private string? _detailsHeading;
        private string? _detailsExplanation;
        private CppFlowCompiler.ToolFailureException? _toolFailure;
        private string? _diagnosticSource;
        private string _defaultTemplate = string.Empty;
        private string _otherLanguageTemplate = string.Empty;
        private string _draft = string.Empty;
        private string? _projectFlowPath;
        private string? _externalSourcePath;
        private string? _importedPackageDirectory;
        private Dictionary<string, string>? _savedPackage;
        private Dictionary<string, string>? _lastDraftPackage;
        private readonly string _initialCompilerPath;
        private bool _loadingCode;
        private bool _compiling;

        private bool IsDefaultTemplate => !HasImportedSource && (_draft == _defaultTemplate || _draft == _otherLanguageTemplate);
        private bool HasImportedSource => _externalSourcePath is not null || _importedPackageDirectory is not null || _savedPackage is not null;
        private bool NeedsImportConfirmation => HasImportedSource || _template.CanUndo || _template.CanRedo ||
            (!IsDefaultTemplate && _draft.Length != 0 && _draft != ProjectFlowBaseline);

        public event EventHandler? ProjectChanged;
        public event EventHandler? SourceReplaced;
        public event EventHandler? CompilingChanged;
        public event EventHandler? PopupSelectionChanged;
        public bool IsCompiling => _compiling;
        internal string FullProjectCode => _draft;
        internal bool IsLinkedSource(string path) =>
            string.Equals(path, _projectFlowPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, _externalSourcePath, StringComparison.OrdinalIgnoreCase);

        internal void ApplyFullProjectCode(string expected, string updated)
        {
            if (_compiling || expected != _draft || CodeForOutput() != expected)
                throw new IOException(UiStrings.FlowSourceConflict);
            updated = CppFlowProject.NormalizeCode(updated);
            SourceDocument.Validate(updated);
            if (_draft == updated) return;
            // Update the complete draft, retaining its package, external path and disk baseline.
            DisplayCode(updated);
            SetStatus(UiStrings.SourceApplied);
            ProjectChanged?.Invoke(this, EventArgs.Empty);
            SourceReplaced?.Invoke(this, EventArgs.Empty);
        }

        public bool HasTextInputFocus => _template.ContainsFocus || _compiler.ContainsFocus;
        public int SelectedPopupIndex => _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Index : -1;
        public string? ProjectFlowBaseline { get; private set; }
        public bool UsesImportedPopupDefinitions => _importedPackageDirectory is not null || _savedPackage is not null;

        public CppPopupRename PreparePopupRename(string oldName, string newName)
        {
            if (UsesImportedPopupDefinitions) throw new InvalidOperationException(UiStrings.RenameInSourcePackage);
            if (CodeForOutput() != _draft) throw new InvalidOperationException(UiStrings.RenameReloadSource);
            return CppPopupRename.Create(_draft, oldName, newName);
        }

        public bool MatchesRenameSource(string code) => _draft == code ||
            (IsDefaultTemplate && (code == _defaultTemplate || code == _otherLanguageTemplate));

        public void ApplyPopupRenameCode(string code)
        {
            if (_draft != code) DisplayCode(code);
        }

        public CppFlowPage(IReadOnlyList<PopupDefinition> popups, Action add, Action<int> edit, Action<int> copy,
            Action<int> delete, Func<string?> getExecutableIcon)
        {
            _popups = popups;
            _getExecutableIcon = getExecutableIcon;
            Dock = DockStyle.Fill;
            BackColor = Canvas;
            ForeColor = Ink;

            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.ReadOnly = true;
            _grid.RowHeadersVisible = false;
            _grid.MultiSelect = false;
            _grid.BackgroundColor = SystemColors.Window;
            _grid.BorderStyle = BorderStyle.None;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.GridColor = Line;
            _grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            _grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                ForeColor = Ink,
                SelectionBackColor = Selection,
                SelectionForeColor = SelectionText,
                Padding = new Padding(7, 0, 7, 0),
            };
            if (!UseSystemColors)
            {
                _grid.EnableHeadersVisualStyles = false;
                _grid.ColumnHeadersDefaultCellStyle.BackColor = Canvas;
                _grid.ColumnHeadersDefaultCellStyle.ForeColor = MutedInk;
                _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Canvas;
                _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(7, 0, 7, 0);
            }
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = UiStrings.CallName, Width = 110, SortMode = DataGridViewColumnSortMode.NotSortable,
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = UiStrings.Popup, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
            _grid.CellDoubleClick += (_, e) =>
            {
                if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < _popups.Count)
                {
                    edit(e.RowIndex);
                }
            };

            var left = NewSection();
            left.Margin = new Padding(0, 0, 6, 0);
            left.RowCount = 3;
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.Controls.Add(SectionHeader(UiStrings.Popups, UiStrings.EditCallNameHint), 0, 0);
            left.Controls.Add(_grid, 0, 1);
            var editPopup = NewButton(UiStrings.Edit, () => ApplyToSelected(edit));
            var copyPopup = NewButton(UiStrings.Duplicate, () => ApplyToSelected(copy));
            copyPopup.AccessibleName = UiStrings.DuplicatePopup;
            var deletePopup = NewButton(UiStrings.Delete, () => ApplyToSelected(delete));
            editPopup.Enabled = copyPopup.Enabled = deletePopup.Enabled = false;
            _grid.SelectionChanged += (_, _) =>
            {
                editPopup.Enabled = copyPopup.Enabled = deletePopup.Enabled = SelectedPopupIndex >= 0;
                PopupSelectionChanged?.Invoke(this, EventArgs.Empty);
            };
            var editButtons = NewButtons(NewButton(UiStrings.AddPopupButton, add), editPopup, copyPopup, deletePopup);
            left.Controls.Add(editButtons, 0, 2);

            var right = NewSection();
            right.Margin = new Padding(6, 0, 0, 0);
            right.RowCount = 4;
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _template.Dock = DockStyle.Fill;
            _template.BorderStyle = BorderStyle.None;
            _template.AcceptsTab = true;
            _template.MaxLength = EditorLimit;
            _template.EditLimitReached += (_, _) => ShowEditLimit();
            _template.BackColor = UseSystemColors ? SystemColors.Window : Canvas;
            _template.ForeColor = Ink;
            _template.Font = new Font("Consolas", 10F);
            _template.WordWrap = false;
            _template.DetectUrls = false;
            _template.ScrollBars = RichTextBoxScrollBars.Both;
            _template.TextChanged += (_, _) => EditCode();
            var codeHeader = NewPanel(2);
            codeHeader.AutoSize = true;
            codeHeader.Margin = new Padding(3, 0, 3, 8);
            codeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            codeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var codeTitle = SectionHeader(UiStrings.CppFlowCode, "");
            codeTitle.Margin = new Padding(3, 0, 3, 0);
            codeHeader.Controls.Add(codeTitle, 0, 0);
            string limit = UiStrings.CodeLimitTitle(EditorLimit) + " · ";
            var sourceLink = new LinkLabel
            {
                Name = "longSource", AutoSize = true, Text = limit + UiStrings.OpenLongSource,
                LinkArea = new LinkArea(limit.Length, UiStrings.OpenLongSource.Length),
                LinkColor = UseSystemColors ? SystemColors.HotTrack : Accent, ForeColor = MutedInk,
                Anchor = AnchorStyles.Right, Margin = new Padding(3, 0, 3, 0)
            };
            sourceLink.LinkClicked += (_, _) => (FindForm() as MainForm)?.ShowLongSourceEditor();
            codeHeader.Controls.Add(sourceLink, 1, 0);
            right.Controls.Add(codeHeader, 0, 0);
            var codeSurface = new Panel
            {
                Dock = DockStyle.Fill, Padding = new Padding(8),
                BackColor = _template.BackColor,
            };
            codeSurface.Controls.Add(_template);
            codeSurface.Controls.Add(new CodeLineNumbers(_template));
            right.Controls.Add(codeSurface, 0, 1);
            _codeWarning.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Color.Firebrick;
            _codeWarning.Visible = false;
            right.Controls.Add(_codeWarning, 0, 2);
            _clearCode.Text = UiStrings.ClearCode;
            StyleButton(_clearCode);
            _clearCode.BindAction(LauncherAction.ClearCode);
            _clearCode.Click += (_, _) =>
            {
                string warning = HasImportedSource
                    ? UiStrings.ConfirmClearImportedCode
                    : UiStrings.ConfirmClearCode;
                if (ConfirmDiscard(_clearCode.Text, warning))
                {
                    ClearCode();
                }
            };
            _restoreTemplate.Text = UiStrings.ResetTemplate;
            StyleButton(_restoreTemplate);
            _restoreTemplate.BindAction(LauncherAction.RestoreTemplate);
            _restoreTemplate.Click += (_, _) =>
            {
                string warning = HasImportedSource
                    ? UiStrings.ConfirmResetImportedTemplate
                    : UiStrings.ConfirmResetTemplate;
                if (ConfirmDiscard(_restoreTemplate.Text, warning))
                {
                    RestoreTemplate();
                }
            };
            _exportPackage = NewButton(UiStrings.ExportCppPackage, ExportPackage, LauncherAction.ExportPackage);
            var codeActions = NewButtons(_exportPackage, _restoreTemplate, _clearCode);
            codeActions.WrapContents = true;
            right.Controls.Add(codeActions, 0, 3);

            var content = _content = NewPanel(2);
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.Controls.Add(left, 0, 0);
            content.Controls.Add(right, 1, 0);

            var paths = _paths = NewSection(3);
            paths.AutoSize = true;
            paths.Margin = new Padding(0, 12, 0, 8);
            paths.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            paths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            paths.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var buildHeader = SectionHeader(UiStrings.BuildSettings, "MinGW-w64");
            paths.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            paths.Controls.Add(buildHeader, 0, 0);
            paths.SetColumnSpan(buildHeader, 3);
            _refresh.Text = UiStrings.ReloadSource;
            StyleButton(_refresh);
            _refresh.BindAction(LauncherAction.RefreshSource);
            _refresh.Click += (_, _) => RefreshSource();
            AddPathRow(paths, 1, UiStrings.FlowSource, _source,
                NewButtons(NewButton(UiStrings.ImportCppFile, SelectSource, LauncherAction.ImportSource), _refresh));
            AddPathRow(paths, 2, UiStrings.CompilerPath, _compiler,
                NewButtons(NewButton(UiStrings.ChooseFolder, SelectCompilerFolder, LauncherAction.ChooseCompilerFolder), NewButton(UiStrings.ChooseGExe, SelectCompilerFile, LauncherAction.ChooseCompilerFile)));

            _compilerHint.ForeColor = MutedInk;
            _compilerHint.Margin = new Padding(3, 5, 3, 0);
            paths.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            paths.Controls.Add(_compilerHint, 0, 3);
            paths.SetColumnSpan(_compilerHint, 3);

            _probe.Text = UiStrings.TestToolchain;
            StyleButton(_probe);
            _probe.BindAction(LauncherAction.TestCompiler);
            _probe.Click += async (_, _) => await RunCompilerAsync(testOnly: true);
            _debug.Text = UiStrings.DebugFlow;
            StyleButton(_debug);
            _debug.BindAction(LauncherAction.DebugCpp);
            _debug.Click += async (_, _) => await RunCompilerAsync(testOnly: false, debug: true);
            _build.Text = UiStrings.BuildEXE;
            StyleButton(_build, primary: true);
            _build.BindAction(LauncherAction.BuildCpp);
            _build.Click += async (_, _) => await RunCompilerAsync(testOnly: false);
            _compiler.TextChanged += (_, _) => UpdateActions();

            var root = NewPage();
            root.Controls.Add(content, 0, 0);
            root.Controls.Add(paths, 0, 1);

            _details.Anchor = AnchorStyles.Left;
            _details.LinkColor = Accent;
            _details.Click += (_, _) =>
            {
                this.RecordAction(LauncherAction.ShowDetails);
                ShowDetails();
            };
            root.Controls.Add(NewFooter(_status, _details, NewButtons(_probe, _debug, _build)), 0, 2);
            SetStatus(UiStrings.FlowEditorHint);
            Controls.Add(root);
            _initialCompilerPath = ReadCompilerPreference();
            _compiler.Text = _initialCompilerPath;
            UpdateActions();
            ApplyDpi(1F);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyTemplatePresentation();
        }

        public void ApplyDpi(float scale)
        {
            _grid.Columns[0].Width = (int)Math.Round(104 * scale);
            int lineHeight = TextRenderer.MeasureText(UiStrings.CallName, _grid.Font).Height;
            _grid.ColumnHeadersHeight = Math.Max(lineHeight + 8, (int)Math.Round(30 * scale));
            _grid.RowTemplate.Height = Math.Max(lineHeight + 8, (int)Math.Round(34 * scale));
            foreach (DataGridViewRow row in _grid.Rows)
            {
                row.Height = _grid.RowTemplate.Height;
            }
        }

        public void RefreshPopups(int? preferredIndex = null)
        {
            int selectedIndex = preferredIndex ?? _grid.CurrentCell?.RowIndex ?? 0;
            _grid.Rows.Clear();
            foreach (PopupDefinition popup in _popups)
            {
                _grid.Rows.Add(popup.CallName, popup.GetShortDisplayText());
            }
            if (_grid.Rows.Count > 0)
            {
                _grid.CurrentCell = _grid.Rows[Math.Max(0, Math.Min(selectedIndex, _grid.Rows.Count - 1))].Cells[0];
            }
            bool followingTemplate = IsDefaultTemplate;
            var names = _popups.Select(popup => popup.CallName);
            _defaultTemplate = CppFlowProject.NormalizeCode(CppFlowProject.GenerateTemplate(names, UiLanguage.IsChinese));
            _otherLanguageTemplate = CppFlowProject.NormalizeCode(CppFlowProject.GenerateTemplate(names, !UiLanguage.IsChinese));
            if (followingTemplate)
            {
                DisplayCode(_defaultTemplate);
            }
            else
            {
                UpdateActions();
            }
        }

        public void AddCodeMenuItems(ToolStripMenuItem menu)
        {
            var undo = new ToolStripMenuItem(UiStrings.UndoCodeEdit, null, (_, _) =>
            {
                this.RecordAction(LauncherAction.UndoCode);
                _template.Undo();
            }) { Enabled = false };
            var redo = new ToolStripMenuItem(UiStrings.RedoCodeEdit, null, (_, _) =>
            {
                this.RecordAction(LauncherAction.RedoCode);
                _template.Redo();
            }) { Enabled = false };
            menu.DropDownOpening += (_, _) =>
            {
                bool editable = _template.Enabled && !_template.ReadOnly;
                undo.Enabled = editable && _template.CanUndo;
                redo.Enabled = editable && _template.CanRedo;
            };
            menu.DropDownItems.AddRange(new ToolStripItem[]
            {
                new ToolStripSeparator(), undo, redo, MenuItemForButton(_refresh),
            });
        }

        public void AddBuildMenuItems(ToolStripItemCollection items, Keys generateShortcut)
        {
            items.AddRange(new ToolStripItem[]
            {
                MenuItemForButton(_probe), MenuItemForButton(_debug, Keys.F5), MenuItemForButton(_build, generateShortcut),
                new ToolStripSeparator(),
                MenuItemForButton(_exportPackage, Keys.Control | Keys.Shift | Keys.E),
            });
        }

        public void CaptureProject(LauncherProject project, bool createFolder)
        {
            if (project.Mode == ProjectMode.CppFlow || _projectFlowPath is not null || !IsDefaultTemplate)
            {
                // Save As can back up the draft when the original flow has conflicting edits.
                project.FlowCode = createFolder && _draft == ProjectFlowBaseline ? CodeForOutput() : _draft;
            }
            project.PackagePath = _importedPackageDirectory;
            project.FlowPackage = _savedPackage;
        }

        public void RestoreProject(LauncherProject project)
        {
            SetProjectSource(project);
            DisplayCode(project.FlowCode ?? _defaultTemplate);
            SetStatus(UiStrings.ProjectOpened);
        }

        public void CaptureDraft(ProjectDraft draft)
        {
            CaptureProject(draft.Settings, createFolder: false);
            draft.FlowCode = draft.Settings.FlowCode;
            draft.ExternalSourcePath = _externalSourcePath;
            draft.FlowBaseline = ProjectFlowBaseline;
            draft.PackagePath = _importedPackageDirectory;
            if (_importedPackageDirectory is string directory && Directory.Exists(directory))
            {
                try
                {
                    // A file may be temporarily absent while an external editor replaces it.
                    // Keep the previous package intact rather than mixing revisions.
                    var files = CppFlowProject.ReadPackage(directory);
                    if (_lastDraftPackage is null || _lastDraftPackage.Keys.All(files.ContainsKey))
                        _lastDraftPackage = files;
                }
                catch (Exception error) when (ProjectDraftStore.IsStorageError(error)) { }
            }
            draft.FlowPackage = _savedPackage ?? _lastDraftPackage;
        }

        public void RestoreDraft(ProjectDraft draft, LauncherProject? original)
        {
            _projectFlowPath = original?.UsesProjectFolder == true ? original.FlowSourcePath : null;
            ProjectFlowBaseline = _projectFlowPath is null ? null : draft.FlowBaseline;
            _externalSourcePath = draft.ExternalSourcePath;
            // Only reconnect to a live package if it still matches the recovered files.
            // Detached snapshots are saved into a new folder, leaving external edits intact.
            _importedPackageDirectory = PackageMatchesDraft(draft) ? draft.PackagePath : null;
            _savedPackage = _importedPackageDirectory is null ? draft.FlowPackage : null;
            _lastDraftPackage = _importedPackageDirectory is null ? null : draft.FlowPackage;
            _source.Text = _externalSourcePath ?? _projectFlowPath ?? string.Empty;
            DisplayCode(draft.FlowCode ?? _defaultTemplate);
            SetStatus(_savedPackage is null ? UiStrings.ProjectDraftRestored : UiStrings.DraftPackageRestored);
        }

        private static bool PackageMatchesDraft(ProjectDraft draft)
        {
            if (draft.PackagePath is not string path || !Directory.Exists(path)) return false;
            if (draft.FlowPackage is null) return true;
            try
            {
                var files = CppFlowProject.ReadPackage(path);
                return files.Count == draft.FlowPackage.Count && draft.FlowPackage.All(pair =>
                    files.TryGetValue(pair.Key, out string content) && content == pair.Value);
            }
            catch (Exception error) when (ProjectDraftStore.IsStorageError(error))
            {
                return false;
            }
        }

        public void UseSavedProject(LauncherProject project)
        {
            SetProjectSource(project);
            if (project.FlowCode is string code && code != _draft)
            {
                DisplayCode(code);
            }
            else
            {
                UpdateActions();
            }
        }

        private void SetProjectSource(LauncherProject project)
        {
            _projectFlowPath = project.UsesProjectFolder ? project.FlowSourcePath : null;
            ProjectFlowBaseline = _projectFlowPath is null ? null : project.FlowCode;
            _externalSourcePath = project.UsesProjectFolder ? null : project.FlowSourcePath;
            _source.Text = _externalSourcePath ?? _projectFlowPath ?? string.Empty;
            _importedPackageDirectory = project.PackagePath;
            _savedPackage = project.FlowPackage;
            _lastDraftPackage = null;
        }

        private Dictionary<string, string>? GetPackageFiles() => _importedPackageDirectory is string directory
            ? CppFlowProject.ReadPackage(directory) : _savedPackage;

        private string CodeForOutput()
        {
            if (_externalSourcePath is not null || _projectFlowPath is null || !File.Exists(_projectFlowPath))
            {
                return _draft;
            }
            return CppFlowProject.ResolveProjectCode(_draft, ProjectFlowBaseline, CppFlowProject.ReadCode(_projectFlowPath));
        }

        private void EditCode()
        {
            if (_loadingCode)
            {
                return;
            }
            string edited = CppFlowProject.NormalizeCode(_template.Text);
            if (edited.Length > EditorLimit)
            {
                // Fallback for changes bypassing the keyboard and paste handlers.
                int caret = Math.Min(_template.SelectionStart, _draft.Length);
                DisplayCode(_draft);
                _template.Select(caret, 0);
                ShowEditLimit();
                return;
            }
            _draft = edited;
            _codeWarning.Visible = false;
            UpdateActions();
            ProjectChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ShowEditLimit()
        {
            _codeWarning.Text = UiStrings.EditLimitWarning(EditorLimit);
            _codeWarning.Visible = true;
        }

        private void DisplayCode(string code)
        {
            _draft = CppFlowProject.NormalizeCode(code);
            bool truncated = _draft.Length > EditorLimit;
            int visibleLength = truncated ? EditorLimit : _draft.Length;
            if (truncated && char.IsHighSurrogate(_draft[visibleLength - 1]) && char.IsLowSurrogate(_draft[visibleLength]))
            {
                visibleLength--;
            }
            _loadingCode = true;
            try
            {
                _template.Text = _draft.Substring(0, visibleLength);
                _template.ReadOnly = truncated;
                if (_template.IsHandleCreated)
                {
                    ApplyTemplatePresentation();
                }
                _codeWarning.Text = _draft.Length > SourceDocument.Limit
                    ? UiStrings.ExternalEditorWarning : UiStrings.CodeLimitWarning(EditorLimit);
                _codeWarning.Visible = truncated;
                UpdateActions();
            }
            finally
            {
                _loadingCode = false;
            }
        }

        private void ApplyTemplatePresentation()
        {
            _template.ApplyParagraphStyle();
            _template.HighlightSyntax();
            _template.ClearUndo();
        }

        private void UpdateActions()
        {
            bool imported = HasImportedSource;
            bool hasDefinitions = _importedPackageDirectory is not null || _savedPackage is not null || _popups.Count > 0;
            bool hasCompiler = !string.IsNullOrWhiteSpace(_compiler.Text);
            bool hasCode = !string.IsNullOrWhiteSpace(_draft);
            _refresh.Enabled = _source.TextLength > 0;
            _restoreTemplate.Enabled = !IsDefaultTemplate || _draft != _defaultTemplate;
            _clearCode.Enabled = _draft.Length > 0 || imported;
            _exportPackage.Enabled = hasDefinitions;
            _probe.Enabled = !_compiling && hasCompiler;
            _debug.Enabled = _build.Enabled = !_compiling && hasCompiler && hasDefinitions && hasCode;

            if (!hasCompiler)
            {
                _compilerHint.Text = UiStrings.SelectCompilerHint;
            }
            else if (!hasDefinitions)
            {
                _compilerHint.Text = UiStrings.PopupOrPackageRequired;
            }
            else if (!hasCode)
            {
                _compilerHint.Text = UiStrings.FlowCodeRequired;
            }
            else
            {
                _compilerHint.Text = UiStrings.ToolchainRequirementsHint;
            }
        }

        private void ClearCode()
        {
            DetachSource();
            DisplayCode(string.Empty);
            SetStatus(UiStrings.CodeCleared);
            ProjectChanged?.Invoke(this, EventArgs.Empty);
            SourceReplaced?.Invoke(this, EventArgs.Empty);
            _template.Focus();
        }

        private void ApplyToSelected(Action<int> action)
        {
            int index = SelectedPopupIndex;
            if (index >= 0)
            {
                action(index);
            }
        }

        private void ExportPackage()
        {
            using var dialog = new FolderBrowserDialog { Description = UiStrings.ExportParentFolder };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            try
            {
                string exported = CppFlowProject.Create(dialog.SelectedPath, _popups, CodeForOutput(), GetPackageFiles());
                SetStatus(UiStrings.PackageExported, exported);
            }
            catch (Exception error)
            {
                SetStatus(UiStrings.ExportFailed, error.Message, error: true);
            }
        }

        private void SelectSource()
        {
            using var dialog = new OpenFileDialog { Filter = UiStrings.CppFileFilter, FileName = "flow.cpp" };
            if (dialog.ShowDialog(this) == DialogResult.OK &&
                (!NeedsImportConfirmation || ConfirmDiscard(UiStrings.ImportCppFile, UiStrings.ConfirmImportSource)))
            {
                ReadSource(dialog.FileName, refreshed: false);
            }
        }

        private void RefreshSource()
        {
            if (_source.TextLength == 0 || !ConfirmDiscard(_refresh.Text, UiStrings.ConfirmReloadSource))
            {
                return;
            }
            if (_externalSourcePath is string originalPath)
            {
                ReadSource(originalPath, refreshed: true);
            }
            else if (_projectFlowPath is string projectPath)
            {
                ReadProjectSource(projectPath);
            }
        }

        private void ReadProjectSource(string path)
        {
            try
            {
                string code = CppFlowProject.ReadCode(path);
                ProjectFlowBaseline = code;
                DisplayCode(code);
                SetStatus(UiStrings.ProjectFlowReloaded, path);
                SourceReplaced?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception error)
            {
                SetStatus(UiStrings.ReadProjectSourceFailed, error.Message, error: true);
            }
        }

        private void RestoreTemplate()
        {
            DetachSource();
            DisplayCode(_defaultTemplate);
            SetStatus(UiStrings.TemplateRestored);
            ProjectChanged?.Invoke(this, EventArgs.Empty);
            SourceReplaced?.Invoke(this, EventArgs.Empty);
        }

        private void DetachSource()
        {
            _externalSourcePath = null;
            _source.Text = _projectFlowPath ?? string.Empty;
            _importedPackageDirectory = null;
            _savedPackage = null;
            _lastDraftPackage = null;
        }

        private bool ConfirmDiscard(string title, string message) =>
            MessageBox.Show(this, message, title, MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;

        private void ReadSource(string path, bool refreshed)
        {
            if (_externalSourcePath is null && string.Equals(path, _projectFlowPath, StringComparison.OrdinalIgnoreCase))
            {
                ReadProjectSource(path);
                return;
            }
            try
            {
                string code = CppFlowProject.ReadCode(path);
                string? package = CppFlowProject.FindPackage(path);
                _externalSourcePath = path;
                _source.Text = path;
                _importedPackageDirectory = package;
                _savedPackage = null;
                _lastDraftPackage = null;
                DisplayCode(code);
                SetStatus(refreshed ? UiStrings.ImportedSourceReloaded : UiStrings.SourceImported, path);
                ProjectChanged?.Invoke(this, EventArgs.Empty);
                SourceReplaced?.Invoke(this, EventArgs.Empty);
            }
            catch (DecoderFallbackException)
            {
                SetStatus(UiStrings.ReadSourceFailed, UiStrings.Utf8SourceRequired, error: true);
            }
            catch (IOException error) when (refreshed && (error is FileNotFoundException || error is DirectoryNotFoundException))
            {
                SetStatus(UiStrings.OriginalSourceNotFound, UiStrings.OriginalSourceMissingHelp, error: true);
            }
            catch (Exception error)
            {
                SetStatus(UiStrings.ReadSourceFailed, error.Message, error: true);
            }
        }

        private static string ReadCompilerPreference()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(CompilerSettingsKey);
                return key?.GetValue(CompilerSettingsValue) as string ?? string.Empty;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                return string.Empty;
            }
        }

        public void SaveCompilerPreference()
        {
            string path = _compiler.Text.Trim();
            if (path == _initialCompilerPath)
            {
                return;
            }
            try
            {
                using RegistryKey? key = Registry.CurrentUser.CreateSubKey(CompilerSettingsKey);
                key?.SetValue(CompilerSettingsValue, path, RegistryValueKind.String);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                // A restricted Windows account can still select a compiler for the current session.
            }
        }

        private void SelectCompilerFolder()
        {
            using var dialog = new FolderBrowserDialog { Description = UiStrings.SelectToolchainFolder };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _compiler.Text = dialog.SelectedPath;
            }
        }

        private void SelectCompilerFile()
        {
            using var dialog = new OpenFileDialog { Filter = UiStrings.CompilerFileFilter, FileName = "g++.exe" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _compiler.Text = dialog.FileName;
            }
        }

        private async Task RunCompilerAsync(bool testOnly, bool debug = false)
        {
            string? compiledCode = null;
            try
            {
                var compiler = new CppFlowCompiler(_compiler.Text);
                if (testOnly)
                {
                    SetStatus(UiStrings.BuildingTheTestProgram);
                    SetCompiling(true);
                    string target = await Task.Run(compiler.Probe);
                    string architecture = target.StartsWith("x86_64-", StringComparison.Ordinal) ? "x64" : "x86";
                    SetStatus(UiStrings.ToolchainTestPassed(architecture), target,
                        explanation: UiStrings.ToolchainTestSuccessHelp);
                    return;
                }

                string output = string.Empty;
                if (!debug)
                {
                    using var dialog = new SaveFileDialog
                    {
                        Title = UiStrings.SaveNativePlayer, Filter = UiStrings.ExecutableFileFilter,
                        FileName = "ErrorReportFlow.exe", DefaultExt = "exe", AddExtension = true, OverwritePrompt = true,
                    };
                    if (dialog.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }
                    output = dialog.FileName;
                }
                bool replaceExisting = File.Exists(output);
                string code = CodeForOutput();
                compiledCode = code;
                string? packageDirectory = _importedPackageDirectory;
                var savedPackage = _savedPackage;
                PopupDefinition[] popups = _popups.Select(popup => popup.Clone()).ToArray();
                Dictionary<string, string>? BuildPackage() => packageDirectory is null ? savedPackage : CppFlowProject.ReadPackage(packageDirectory);
                SetStatus(debug ? UiStrings.BuildingDebugPlayer : UiStrings.Building);
                SetCompiling(true);

                if (debug)
                {
                    using CppFlowCompiler.DebugBuild build = await Task.Run(() => compiler.BuildForDebug(popups, code, BuildPackage()));
                    if (!IsDisposed && FindForm() is Form owner && owner.Visible)
                    {
                        using var debugger = new CppDebugForm(owner, build, code);
                        debugger.ShowDialog(owner);
                        SetStatus(UiStrings.DebugEnded);
                    }
                    return;
                }

                string? executableIcon = _getExecutableIcon();
                string details = await Task.Run(() => compiler.Build(popups, code, BuildPackage(), output, replaceExisting, executableIcon));
                SetStatus(UiStrings.BuiltFilePrefix + Path.GetFileName(output), output + Environment.NewLine + details);
            }
            catch (Exception error)
            {
                ReportCompilerError(error, testOnly, compiledCode, debug);
                SetCompiling(false);
                if (!IsDisposed && FindForm() is Form owner && owner.Visible)
                {
                    ShowDetails();
                }
            }
            finally
            {
                SetCompiling(false);
            }
        }

        private void ReportCompilerError(Exception error, bool testOnly, string? compiledCode, bool debug = false)
        {
            string status = testOnly ? UiStrings.ToolchainTestFailed : debug ? UiStrings.DebugBuildFailed : UiStrings.BuildFailed;
            var configuration = error as CppFlowCompiler.ConfigurationException;
            string heading = configuration?.Message ?? (testOnly ? UiStrings.TestBuildFailedTitle :
                debug ? UiStrings.DebugBuildFailed : UiStrings.PlayerBuildFailedTitle);
            string guidance = configuration?.Guidance ?? (testOnly
                ? UiStrings.ToolchainFailureHelp
                : UiStrings.BuildFailureHelp);
            var toolFailure = error as CppFlowCompiler.ToolFailureException;
            string? diagnostics = configuration is not null ? configuration.Diagnostics : toolFailure?.Output ?? error.Message;
            if (testOnly)
            {
                guidance = UiStrings.ToolchainTestDescription + Environment.NewLine + Environment.NewLine + guidance;
            }
            SetStatus(status, diagnostics, error: true, heading: heading, explanation: guidance);
            _toolFailure = toolFailure;
            _diagnosticSource = toolFailure is null ? null : compiledCode;
        }

        private void SetCompiling(bool busy)
        {
            if (_compiling == busy)
            {
                return;
            }
            _compiling = busy;
            _content.Enabled = _paths.Enabled = !busy;
            UpdateActions();
            CompilingChanged?.Invoke(this, EventArgs.Empty);
        }

        private void SetStatus(string message, string? details = null, bool error = false,
            string? heading = null, string? explanation = null)
        {
            _status.Text = message;
            _status.ForeColor = error && !UseSystemColors ? Color.FromArgb(163, 39, 34) : MutedInk;
            _detailsText = details ?? string.Empty;
            _detailsHeading = heading;
            _detailsExplanation = explanation;
            _toolFailure = null;
            _diagnosticSource = null;
            _details.Visible = _detailsText.Length > 0 || !string.IsNullOrEmpty(explanation);
        }

        private void ShowDetails()
        {
            var owner = FindForm();
            if (owner is not null && _toolFailure is CppFlowCompiler.ToolFailureException failure)
            {
                using var diagnostics = new CompilerDiagnosticsForm(owner, _status.Text, failure, _diagnosticSource, _detailsExplanation,
                    line => GoToDiagnosticLine(line, select: false));
                if (diagnostics.ShowDialog(owner) == DialogResult.OK && diagnostics.SelectedSourceLine is int line)
                {
                    GoToDiagnosticLine(line, select: true);
                }
                return;
            }
            float scale = DpiHelper.GetScale(owner?.Handle ?? Handle);
            int Pixels(int value) => (int)Math.Round(value * scale);
            bool hasDiagnostics = _detailsText.Length > 0;
            using var dialog = new Form
            {
                Text = _status.Text, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
                Icon = owner?.Icon,
                MinimizeBox = false, MaximizeBox = false, Font = Font,
                AutoScaleMode = AutoScaleMode.None, BackColor = Canvas, ForeColor = Ink,
                FormBorderStyle = hasDiagnostics ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog,
                ClientSize = new Size(Pixels(560), Pixels(hasDiagnostics ? 320 : 182)),
            };
            var layout = NewPanel(1);
            layout.Font = Font;
            layout.Padding = new Padding(Pixels(18));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            using var titleFont = new Font(Font.FontFamily, 12F, FontStyle.Bold);
            var title = NewLabel(_detailsHeading ?? _status.Text);
            title.Font = titleFont;
            title.Margin = new Padding(0, 0, 0, Pixels(8));
            layout.Controls.Add(title, 0, 0);
            if (_detailsExplanation is string explanation)
            {
                var description = NewLabel(explanation);
                description.MaximumSize = new Size(dialog.ClientSize.Width - layout.Padding.Horizontal, 0);
                description.Margin = new Padding(0, 0, 0, Pixels(12));
                layout.Controls.Add(description, 0, 1);
                if (!hasDiagnostics)
                {
                    int contentHeight = title.PreferredHeight + title.Margin.Vertical
                        + description.PreferredHeight + description.Margin.Vertical;
                    dialog.ClientSize = new Size(dialog.ClientSize.Width, contentHeight + Pixels(78));
                }
                dialog.ClientSizeChanged += (_, _) =>
                    description.MaximumSize = new Size(Math.Max(1, dialog.ClientSize.Width - layout.Padding.Horizontal), 0);
            }
            if (hasDiagnostics)
            {
                dialog.MinimumSize = dialog.Size;
                var diagnostics = NewSection();
                diagnostics.Padding = new Padding(Pixels(10));
                diagnostics.Margin = new Padding(0);
                diagnostics.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                diagnostics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                var label = NewLabel(UiStrings.CopyableDiagnostics);
                label.ForeColor = MutedInk;
                label.Margin = new Padding(0, 0, 0, Pixels(6));
                diagnostics.Controls.Add(label, 0, 0);
                diagnostics.Controls.Add(new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                    ReadOnly = true, WordWrap = true, Text = _detailsText,
                    BackColor = SystemColors.Window, ForeColor = Ink, BorderStyle = BorderStyle.None,
                    AccessibleName = label.Text, Margin = new Padding(0),
                }, 0, 1);
                layout.Controls.Add(diagnostics, 0, 2);
            }
            var close = new Button { Text = UiStrings.Close, DialogResult = DialogResult.Cancel };
            close.BindAction(LauncherAction.CloseDetails);
            StyleButton(close, primary: true, height: Pixels(30), horizontalPadding: Pixels(12));
            var footer = NewButtons(close);
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.Margin = new Padding(0, Pixels(10), 0, 0);
            layout.Controls.Add(footer, 0, 3);
            dialog.Controls.Add(layout);
            dialog.AcceptButton = close;
            dialog.CancelButton = close;
            dialog.ActiveControl = close;
            dialog.ShowDialog(this);
        }

        private bool GoToDiagnosticLine(int line, bool select)
        {
            if (_diagnosticSource is null || _draft != _diagnosticSource || line < 1)
            {
                return false;
            }
            int start = _template.GetFirstCharIndexFromLine(line - 1);
            if (start < 0)
            {
                return false;
            }
            if (select)
            {
                string visibleCode = _template.Text;
                int end = start < visibleCode.Length ? visibleCode.IndexOf('\n', start) : -1;
                _template.Select(start, (end < 0 ? visibleCode.Length : end) - start);
                _template.Focus();
                _template.ScrollToCaret();
            }
            return true;
        }

    }
}
