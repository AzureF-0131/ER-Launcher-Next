using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm : Form
    {
        internal PelicanEasterEgg Gestures { get; } = new PelicanEasterEgg();
        private readonly List<PopupDefinition> _popups = new List<PopupDefinition>();
        private readonly List<PopupRowControl> _rows = new List<PopupRowControl>();
        private readonly Panel _rowsPanel = new Panel();
        private readonly TableLayoutPanel _header = new TableLayoutPanel();
        private readonly Button _addButton = new Button();
        private readonly Button _generateButton = new Button();
        private readonly Label _logFolderLabel = new Label();
        private readonly TextBox _logFolder = new TextBox();
        private readonly CheckBox _useRuntimeFolder = new CheckBox();
        private readonly Button _browseButton = new Button();
        private readonly Label _statusLabel = new Label();
        private readonly Panel _workspace = new Panel { Dock = DockStyle.Fill };
        private readonly Action<LauncherProject?, string?, ProjectDraftStore.Lease?> _showProjectWindow;
        private readonly Control _modePicker;
        private readonly Control _sequencePage;
        private readonly CppFlowPage _flowPage;

        private float _scale = 1F;
        private int _rowHeight = 44;
        private int _selectedSequenceIndex = -1;
        private bool _repositioning;
        private bool _workspaceRedrawPending;

        internal MainForm(Action<LauncherProject?, string?, ProjectDraftStore.Lease?> showProjectWindow)
        {
            _showProjectWindow = showProjectWindow;
            _draftTimer.Tick += (_, _) => SaveDraft();
            Font = new Font("Microsoft YaHei UI", 9F);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 650);
            MinimumSize = new Size(840, 600);
            BackColor = Canvas;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            _flowPage = new CppFlowPage(_popups,
                () => AddPopup(editCallName: true), index => EditPopup(index, editCallName: true), CopyPopup, DeletePopup,
                () => _executableIcon);
            _flowPage.ProjectChanged += (_, _) => MarkProjectChanged();
            _flowPage.SourceReplaced += (_, _) => SyncDraftAfterSourceReplacement();
            CreateControls();
            _sequencePage = BuildSequencePage();
            _modePicker = BuildModePicker();
            _sequencePage.Visible = _flowPage.Visible = false;
            _workspace.Controls.AddRange(new[] { _sequencePage, _flowPage, _modePicker });
            Controls.Add(_workspace);
            BuildMenuBar();
            Shown += (_, _) => QueueWorkspaceRedraw();
            Activated += (_, _) => QueueWorkspaceRedraw();
            ResizeEnd += (_, _) => QueueWorkspaceRedraw();
            FormWindowState previousState = WindowState;
            Resize += (_, _) =>
            {
                if (previousState == WindowState) return;
                previousState = WindowState;
                QueueWorkspaceRedraw();
            };
            _popups.Add(new PopupDefinition
            {
                Function = ReportFunction.DllMissing,
                ErrorProgram = "Demo.exe",
                MissingDll = "MSVCP140.dll",
                RepeatCount = 1,
                CallName = "popup1",
            });
            RefreshList();
            UpdateProjectTitle();
        }

        private int S(float value)
        {
            return Math.Max(1, (int)Math.Round(value * _scale));
        }

        private void CreateControls()
        {
            _addButton.Text = UiStrings.AddPopupButton;
            StyleButton(_addButton);
            _addButton.Click += (_, _) => AddPopup();

            _rowsPanel.AutoScroll = true;
            _rowsPanel.Dock = DockStyle.Fill;
            _rowsPanel.BackColor = SystemColors.Window;
            _rowsPanel.AllowDrop = true;
            _rowsPanel.Margin = new Padding(0);
            _rowsPanel.Resize += (_, _) => RepositionRows();
            _rowsPanel.DragOver += RowsPanelDragOver;
            _rowsPanel.DragDrop += RowsPanelDragDrop;

            _logFolder.Text = GetDefaultLogFolder();
            _logFolder.TextChanged += (_, _) => MarkProjectChanged();
            _browseButton.Text = UiStrings.Browse;
            _browseButton.AccessibleName = UiStrings.ChooseLogFolder;
            StyleButton(_browseButton);
            _browseButton.Click += (_, _) => BrowseLogFolder();

            _useRuntimeFolder.Text = UiStrings.SaveLogsBesideTheEXE;
            _useRuntimeFolder.AutoSize = true;
            _useRuntimeFolder.Checked = true;
            _useRuntimeFolder.Anchor = AnchorStyles.Left;
            _useRuntimeFolder.Margin = new Padding(8, 0, 3, 0);
            _useRuntimeFolder.Click += (_, _) => this.RecordAction(_useRuntimeFolder.Checked
                ? LauncherAction.LogsBesideExe : LauncherAction.LogsInFolder);
            var runtimeTip = new ToolTip();
            runtimeTip.SetToolTip(
                _useRuntimeFolder,
                UiStrings.RuntimeLogExplanation
                + UiStrings.FixedLogExplanation);
            _useRuntimeFolder.CheckedChanged += (_, _) =>
            {
                UpdateLogFolderEnabledState();
                MarkProjectChanged();
            };
            UpdateLogFolderEnabledState();

            _generateButton.Text = UiStrings.GenerateEXE;
            StyleButton(_generateButton, primary: true);
            _generateButton.Click += (_, _) => GenerateExecutable();
        }

        private Control BuildSequencePage()
        {
            var root = NewPage();

            var list = NewSection();
            list.RowCount = 4;
            list.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            list.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            list.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            list.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            list.Controls.Add(SectionHeader(UiStrings.Popups, UiStrings.SelectAndSortPopups), 0, 0);

            BuildHeader();
            list.Controls.Add(_header, 0, 1);
            list.Controls.Add(_rowsPanel, 0, 2);
            list.Controls.Add(NewButtons(_addButton), 0, 3);
            root.Controls.Add(list, 0, 0);

            var logPanel = NewSection(4);
            logPanel.AutoSize = true;
            logPanel.Margin = new Padding(0, 12, 0, 8);
            logPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            logPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var logHeader = SectionHeader(UiStrings.LogSettings, string.Empty);
            logPanel.Controls.Add(logHeader, 0, 0);
            logPanel.SetColumnSpan(logHeader, 4);
            _logFolderLabel.Text = UiStrings.LogFolder;
            _logFolderLabel.AutoSize = true;
            _logFolderLabel.Anchor = AnchorStyles.Left;
            logPanel.Controls.Add(_logFolderLabel, 0, 1);
            logPanel.Controls.Add(NewPathField(_logFolder, _logFolderLabel.Text), 1, 1);
            logPanel.Controls.Add(NewButtons(_browseButton), 2, 1);
            logPanel.Controls.Add(_useRuntimeFolder, 3, 1);
            root.Controls.Add(logPanel, 0, 1);
            root.Controls.Add(NewFooter(_statusLabel, NewButtons(_generateButton)), 0, 2);

            return root;
        }

        private Control BuildModePicker()
        {
            var page = NewPanel(1);
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var choices = NewSection(2);
            choices.Dock = DockStyle.None;
            choices.Anchor = AnchorStyles.None;
            choices.AutoSize = true;
            choices.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            choices.Padding = new Padding(20);
            choices.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            choices.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var header = SectionHeader(UiStrings.ChooseAProjectType, string.Empty);
            choices.Controls.Add(header, 0, 0);
            choices.SetColumnSpan(header, 2);

            var sequence = NewButton(UiStrings.SequentialMode, () => ChooseProjectMode(ProjectMode.Sequential), LauncherAction.ChooseSequential);
            var cpp = NewButton(UiStrings.CppFlowMode, () => ChooseProjectMode(ProjectMode.CppFlow), LauncherAction.ChooseCpp);
            sequence.Dock = cpp.Dock = DockStyle.Fill;
            choices.Controls.Add(sequence, 0, 1);
            choices.Controls.Add(cpp, 0, 2);
            choices.Controls.Add(NewLabel(UiStrings.SequentialModeDescription), 1, 1);
            choices.Controls.Add(NewLabel(UiStrings.CppFlowModeDescription), 1, 2);
            page.Controls.Add(choices, 0, 0);
            return page;
        }

        private void BuildHeader()
        {
            _header.Dock = DockStyle.Top;
            _header.Height = S(30);
            _header.ColumnCount = 8;
            _header.RowCount = 1;
            _header.Margin = new Padding(0);
            _header.BackColor = Canvas;
            _header.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
            _header.Paint += HeaderPaint;
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(40)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(50)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(86)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PopupRowControl.LoopColumnWidth(Font, _scale)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(56)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, PopupRowControl.CopyColumnWidth(Font, _scale)));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(64)));
            _header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            AddHeaderLabel(string.Empty, 0, 1);
            AddHeaderLabel(UiStrings.RowNumber, 1, 1);
            AddHeaderLabel(UiStrings.Popup, 2, 1);
            AddHeaderLabel(UiStrings.Repeats, 3, 1);
            AddHeaderLabel(UiStrings.LoopForever, 4, 1);
            AddHeaderLabel(UiStrings.Actions, 5, 3);
        }

        private void AddHeaderLabel(string text, int column, int span)
        {
            var label = new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = column == 2 ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter,
                ForeColor = MutedInk,
                Margin = new Padding(0),
                Padding = column == 2 ? new Padding(6, 0, 0, 0) : new Padding(0),
            };
            _header.Controls.Add(label, column, 0);
            if (span > 1)
            {
                _header.SetColumnSpan(label, span);
            }
        }

        private void HeaderPaint(object? sender, PaintEventArgs e)
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        }

        private void RefreshList(int? preferredIndex = null)
        {
            _rowsPanel.SuspendLayout();
            foreach (PopupRowControl row in _rows)
            {
                row.Dispose();
            }
            _rows.Clear();
            _rowsPanel.Controls.Clear();
            _selectedSequenceIndex = _popups.Count == 0 ? -1
                : Math.Min(preferredIndex ?? Math.Max(0, _selectedSequenceIndex), _popups.Count - 1);

            _rowHeight = S(44);
            for (int i = 0; i < _popups.Count; i++)
            {
                int index = i;
                var row = new PopupRowControl(_popups[i], index, _scale, _rowHeight, Font);
                row.AllowDrop = true;
                row.DragOver += RowsPanelDragOver;
                row.DragDrop += RowsPanelDragDrop;
                row.EditRequested += (_, _) => EditPopup(index);
                row.CopyRequested += (_, _) => CopyPopup(index);
                row.DeleteRequested += (_, _) => DeletePopup(index);
                row.Changing += (_, _) => RecordPopupChange();
                row.SelectionRequested += (_, _) => SelectSequenceRow(index);
                row.Changed += (_, _) =>
                {
                    UpdateStatus();
                    MarkProjectChanged();
                };
                _rows.Add(row);
                _rowsPanel.Controls.Add(row);
                row.SelectRow(index == _selectedSequenceIndex);
            }

            _rowsPanel.ResumeLayout(performLayout: false);
            RepositionRows();
            if (preferredIndex.HasValue && _selectedSequenceIndex >= 0 && _projectMode == ProjectMode.Sequential)
            {
                _rowsPanel.ScrollControlIntoView(_rows[_selectedSequenceIndex]);
            }
            UpdateStatus();
            _flowPage.RefreshPopups(preferredIndex);
            _updatePopupMenuActions?.Invoke();
            QueueWorkspaceRedraw();
        }

        private void QueueWorkspaceRedraw()
        {
            if (_workspaceRedrawPending || !IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized) return;

            _workspaceRedrawPending = true;
            // Repaint once the page's visibility and layout changes have completed.
            BeginInvoke((MethodInvoker)(() =>
            {
                _workspaceRedrawPending = false;
                if (!IsDisposed && Visible && WindowState != FormWindowState.Minimized)
                {
                    _workspace.Refresh();
                }
            }));
        }

        private void SelectSequenceRow(int index)
        {
            if (index == _selectedSequenceIndex || index < 0 || index >= _rows.Count)
            {
                return;
            }
            if (_selectedSequenceIndex >= 0 && _selectedSequenceIndex < _rows.Count)
            {
                _rows[_selectedSequenceIndex].SelectRow(false);
            }
            _selectedSequenceIndex = index;
            _rows[index].SelectRow(true);
            _updatePopupMenuActions?.Invoke();
        }

        private void RepositionRows()
        {
            if (_repositioning)
            {
                return;
            }

            _repositioning = true;
            try
            {
                _rowHeight = S(44);
                int count = _rows.Count;
                bool needScroll = count * _rowHeight > _rowsPanel.ClientSize.Height;
                int scrollbarWidth = needScroll ? SystemInformation.VerticalScrollBarWidth : 0;
                int width = Math.Max(0, _rowsPanel.Width - scrollbarWidth);
                // Leave room for the scrollbar inside the header so its background spans the list.
                var headerPadding = new Padding(0, 0, scrollbarWidth, 0);
                if (_header.Padding != headerPadding)
                {
                    _header.Padding = headerPadding;
                }

                int y = _rowsPanel.AutoScrollPosition.Y;
                foreach (PopupRowControl row in _rows)
                {
                    row.Location = new Point(0, y);
                    row.Size = new Size(width, _rowHeight);
                    y += _rowHeight;
                }

                _rowsPanel.AutoScrollMinSize = new Size(0, count * _rowHeight);
            }
            finally
            {
                _repositioning = false;
            }
        }

        private void AddPopup(bool editCallName = false)
        {
            this.RecordAction(LauncherAction.AddPopup);
            try
            {
                using var editor = new PopupEditorForm(null, isEdit: false,
                    editCallName ? name => ValidateCallName(name, null) : null, NextPopupCallName());
                if (editor.ShowDialog(this) == DialogResult.OK && editor.Result is not null)
                {
                    PopupDefinition popup = editor.Result;
                    popup.RepeatCount = 1;
                    popup.Infinite = false;
                    RecordPopupChange();
                    _popups.Add(popup);
                    RefreshList(_popups.Count - 1);
                    MarkProjectChanged();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.ToString(), UiStrings.OpenPopupEditorFailed,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void EditPopup(int index, bool editCallName = false)
        {
            this.RecordAction(LauncherAction.EditPopup);
            PopupDefinition old = _popups[index];
            using var editor = new PopupEditorForm(old.Clone(), isEdit: true,
                editCallName ? name => ValidateCallName(name, old) : null);
            CppPopupRename? rename = null;
            if (editCallName)
            {
                editor.ConfirmChanges = popup =>
                {
                    if (popup.CallName == old.CallName) return true;
                    try
                    {
                        CppPopupRename plan = _flowPage.PreparePopupRename(old.CallName, popup.CallName);
                        using var confirmation = new CppPopupRenameDialog(editor, old.CallName, popup.CallName, plan);
                        if (confirmation.ShowDialog(editor) != DialogResult.OK) return false;
                        rename = plan;
                        return true;
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                        error is InvalidOperationException || error is System.Text.DecoderFallbackException)
                    {
                        MessageBox.Show(editor, error.Message, UiStrings.RenamePopupCall, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
                };
            }
            if (editor.ShowDialog(this) == DialogResult.OK && editor.Result is not null)
            {
                ApplyPopupEdit(index, editor.Result, rename);
            }
        }

        private void ApplyPopupEdit(int index, PopupDefinition popup, CppPopupRename? rename)
        {
            PopupDefinition old = _popups[index];
            popup.RepeatCount = old.RepeatCount;
            popup.Infinite = old.Infinite;
            RecordPopupChange(rename);
            _popups[index] = popup;
            RefreshList(index);
            if (rename is { CallCount: > 0 }) _flowPage.ApplyPopupRenameCode(rename.UpdatedCode);
            MarkProjectChanged();
        }

        private string NextPopupCallName()
        {
            int number = _popups.Count + 1;
            while (_popups.Any(item => item.CallName == "popup" + number))
            {
                number++;
            }
            return "popup" + number;
        }

        private void CopyPopup(int index)
        {
            this.RecordAction(LauncherAction.CopyPopup);
            PopupDefinition copy = _popups[index].Clone();
            copy.CallName = NextPopupCallName();
            int insertion = index + 1;
            if (_projectMode == ProjectMode.Sequential && copy.Infinite)
            {
                // Leave the infinite step at the end and let its copy run once before it.
                copy.Infinite = false;
                copy.RepeatCount = 1;
                insertion = index;
            }
            RecordPopupChange();
            _popups.Insert(insertion, copy);
            RefreshList(insertion);
            MarkProjectChanged();
        }

        private string? ValidateCallName(string name, PopupDefinition? current)
        {
            if (!CppFlowProject.IsValidCallName(name))
            {
                return UiStrings.InvalidCallNameHelp;
            }
            if (_popups.Any(popup => popup != current && popup.CallName == name))
            {
                return UiStrings.DuplicateCallNameInstruction(name);
            }
            if (current is not null && current.CallName != name && _flowPage.UsesImportedPopupDefinitions)
            {
                return UiStrings.RenameInSourcePackage;
            }
            return null;
        }

        private void DeletePopup(int index)
        {
            this.RecordAction(LauncherAction.DeletePopup);
            DialogResult result = MessageBox.Show(
                this,
                UiStrings.ConfirmDeletePopup(index + 1),
                UiStrings.LauncherName,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                RecordPopupChange();
                _popups.RemoveAt(index);
                RefreshList(index);
                MarkProjectChanged();
            }
        }

        private void UpdateStatus()
        {
            int infiniteIndex = _popups.FindIndex(popup => popup.Infinite);
            bool writeLog = infiniteIndex < 0;
            _logFolderLabel.Enabled = writeLog;
            _useRuntimeFolder.Enabled = writeLog;
            UpdateLogFolderEnabledState();

            bool invalidLoopOrder = infiniteIndex >= 0 && infiniteIndex != _popups.Count - 1;
            _generateButton.Enabled = _popups.Count > 0 && !invalidLoopOrder;
            if (invalidLoopOrder)
            {
                _statusLabel.Text = UiStrings.InfinitePopupMustBeLast;
                _statusLabel.ForeColor = UseSystemColors ? SystemColors.WindowText : Color.Firebrick;
                return;
            }

            _statusLabel.ForeColor = MutedInk;
            if (_popups.Count == 0)
            {
                _statusLabel.Text = UiStrings.PopupRequired;
            }
            else
            {
                _statusLabel.Text = writeLog
                    ? UiStrings.PopupCount(_popups.Count)
                    : UiStrings.PopupCountWithoutLogs(_popups.Count);
            }
        }

        private void RowsPanelDragOver(object? sender, DragEventArgs e)
        {
            e.Effect = e.Data != null && e.Data.GetDataPresent(typeof(int))
                ? DragDropEffects.Move
                : DragDropEffects.None;
        }

        private void RowsPanelDragDrop(object? sender, DragEventArgs e)
        {
            if (e.Data is null || !e.Data.GetDataPresent(typeof(int)))
            {
                return;
            }

            int source = (int)e.Data.GetData(typeof(int));
            if (source < 0 || source >= _popups.Count)
            {
                return;
            }

            Point point = _rowsPanel.PointToClient(new Point(e.X, e.Y));
            int target = _rows.Count;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (point.Y < _rows[i].Top + _rows[i].Height / 2)
                {
                    target = i;
                    break;
                }
            }

            if (target > source)
            {
                target--;
            }
            if (target == source) return;
            this.RecordAction(LauncherAction.MovePopup);

            RecordPopupChange();
            PopupDefinition popup = _popups[source];
            _popups.RemoveAt(source);
            _popups.Insert(target, popup);
            RefreshList(target);
            MarkProjectChanged();
        }

        private void UpdateLogFolderEnabledState()
        {
            bool chooseFolder = _useRuntimeFolder.Enabled && !_useRuntimeFolder.Checked;
            _logFolder.Enabled = chooseFolder;
            _browseButton.Enabled = chooseFolder;
        }

        private void BrowseLogFolder()
        {
            this.RecordAction(LauncherAction.BrowseLogs);
            using var dialog = new FolderBrowserDialog
            {
                Description = UiStrings.SelectPlayerLogFolder,
                SelectedPath = Directory.Exists(_logFolder.Text) ? _logFolder.Text : string.Empty,
                ShowNewFolderButton = true,
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _logFolder.Text = dialog.SelectedPath;
            }
        }

        private string? GetLogFolderForGeneration()
        {
            string logFolder = _logFolder.Text.Trim();
            if (!_useRuntimeFolder.Checked)
            {
                if (logFolder.Length == 0)
                {
                    MessageBox.Show(this, UiStrings.LogFolderRequired, UiStrings.LauncherName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }

                try
                {
                    logFolder = Path.GetFullPath(logFolder);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, UiStrings.InvalidLogFolderPrefix + ex.Message, UiStrings.LauncherName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }

                if (!Directory.Exists(logFolder))
                {
                    DialogResult create = MessageBox.Show(
                        this,
                        UiStrings.ConfirmCreateLogFolder(logFolder),
                        UiStrings.LauncherName,
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (create != DialogResult.Yes)
                    {
                        return null;
                    }
                    try
                    {
                        Directory.CreateDirectory(logFolder);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, UiStrings.CreateLogFolderFailedPrefix + ex.Message, UiStrings.LauncherName,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return null;
                    }
                }
            }
            else
            {
                try
                {
                    logFolder = logFolder.Length > 0
                        ? Path.GetFullPath(logFolder)
                        : GetDefaultLogFolder();
                }
                catch (Exception)
                {
                    logFolder = GetDefaultLogFolder();
                }
            }
            return logFolder;
        }

        private void GenerateExecutable()
        {
            this.RecordAction(LauncherAction.GenerateExe);
            if (_popups.Count == 0)
            {
                MessageBox.Show(this, UiStrings.PopupRequired, UiStrings.LauncherName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int infiniteIndex = _popups.FindIndex(popup => popup.Infinite);
            if (infiniteIndex >= 0 && infiniteIndex != _popups.Count - 1)
            {
                MessageBox.Show(
                    this,
                    UiStrings.InfinitePopupOrderHelp,
                    UiStrings.LauncherName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            for (int i = 0; i < _popups.Count; i++)
            {
                PopupDefinition popup = _popups[i];
                if (!popup.Infinite && popup.RepeatCount < 1)
                {
                    MessageBox.Show(
                        this,
                        UiStrings.InvalidRepeatCount(i + 1),
                        UiStrings.LauncherName,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            bool writeLog = infiniteIndex < 0;
            string? logFolder = writeLog ? GetLogFolderForGeneration() : string.Empty;
            if (logFolder is null)
            {
                return;
            }

            string? dllPath = FindDllPath();
            if (dllPath is null)
            {
                MessageBox.Show(
                    this,
                    UiStrings.MissingDllIntro
                    + UiStrings.DllLocationInstruction
                    + UiStrings.AlternateDllLocation,
                    UiStrings.LauncherName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (!IsX64Dll(dllPath))
            {
                MessageBox.Show(
                    this,
                    UiStrings.WrongDllArchitectureIntro
                    + UiStrings.UseX64DllInstruction,
                    UiStrings.LauncherName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Title = UiStrings.GeneratePlayer,
                Filter = UiStrings.ExecutableFileFilter,
                FileName = "ErrorReportPlayer.exe",
                DefaultExt = "exe",
                AddExtension = true,
                OverwritePrompt = true,
                InitialDirectory = logFolder,
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                _statusLabel.Text = UiStrings.Canceled;
                return;
            }

            try
            {
                Cursor = Cursors.WaitCursor;
                PopupDefinition first = _popups[0];
                var config = new PlayerConfig
                {
                    Function = first.Function,
                    LogFolder = logFolder,
                    UseRuntimeFolder = writeLog && _useRuntimeFolder.Checked,
                    Popups = _popups.Select(popup => popup.Clone()).ToList(),
                };
                Generator.Generate(Application.ExecutablePath, dllPath, dialog.FileName, config, _executableIcon);
                _statusLabel.ForeColor = MutedInk;
                _statusLabel.Text = UiStrings.GeneratedFilePrefix + dialog.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, UiStrings.GenerationFailedPrefix + ex.Message, UiStrings.LauncherName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private static string? FindDllPath()
        {
            string baseDirectory = AppContext.BaseDirectory;
            string localPath = Path.Combine(baseDirectory, "ErrorReportMain.dll");
            if (File.Exists(localPath))
            {
                return localPath;
            }

            var directory = new DirectoryInfo(baseDirectory);
            for (int i = 0; i < 8 && directory is not null; i++, directory = directory.Parent)
            {
                foreach (string configuration in new[] { "Release", "Debug" })
                {
                    string candidate = Path.Combine(
                        directory.FullName, "x64", configuration, "ErrorReportMain.dll");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private static bool IsX64Dll(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 0x40)
                {
                    return false;
                }

                stream.Seek(0x3C, SeekOrigin.Begin);
                int peOffset = reader.ReadInt32();
                if (peOffset <= 0 || peOffset + 6 > stream.Length)
                {
                    return false;
                }

                stream.Seek(peOffset, SeekOrigin.Begin);
                if (reader.ReadUInt32() != 0x00004550)
                {
                    return false;
                }

                return reader.ReadUInt16() == 0x8664;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static string GetDefaultLogFolder()
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(documents))
            {
                documents = AppContext.BaseDirectory;
            }
            return Path.Combine(documents, "ErrorReportLogs");
        }

        protected override void OnLoad(EventArgs e)
        {
            _scale = DpiHelper.GetScale(Handle);
            if (_scale > 1.01f)
            {
                SuspendLayout();
                try
                {
                    Scale(new SizeF(_scale, _scale));
                    ClientSize = new Size(S(820), S(650));
                    MinimumSize = new Size(S(840), S(600));
                }
                finally
                {
                    ResumeLayout(performLayout: true);
                }
            }

            ApplyHeaderScale();
            _flowPage.ApplyDpi(_scale);
            RefreshList();

            CenterToScreen();
            base.OnLoad(e);
        }

        private void ApplyHeaderScale()
        {
            _header.Height = Math.Max(S(30), TextRenderer.MeasureText(UiStrings.Repeats, Font).Height + S(8));
            _header.ColumnStyles[0].Width = S(40);
            _header.ColumnStyles[1].Width = S(50);
            _header.ColumnStyles[3].Width = S(86);
            _header.ColumnStyles[4].Width = PopupRowControl.LoopColumnWidth(Font, _scale);
            _header.ColumnStyles[5].Width = S(56);
            _header.ColumnStyles[6].Width = PopupRowControl.CopyColumnWidth(Font, _scale);
            _header.ColumnStyles[7].Width = S(64);
        }

    }
}
