using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    public sealed class PopupEditorForm : Form
    {
        private const uint RedrawInvalidate = 0x0001;
        private const uint RedrawErase = 0x0004;
        private const uint RedrawAllChildren = 0x0080;
        private const uint RedrawUpdateNow = 0x0100;
        private const uint RedrawFrame = 0x0400;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

        private readonly ComboBox _functionCombo = new ComboBox();
        private readonly TextBox _callName = new TextBox();
        private readonly Func<string, string?>? _validateCallName;
        private readonly PreviewPanel _preview = new PreviewPanel();
        private readonly TableLayoutPanel _paramsTable = new TableLayoutPanel();
        private readonly TableLayoutPanel _content = NewPanel(1);
        private readonly TableLayoutPanel _layout = NewPanel(1);
        private readonly Panel _viewport = new Panel();
        private readonly FlowLayoutPanel _footer;
        private readonly List<FunctionOption> _functions = new List<FunctionOption>();
        private readonly List<Control> _generatedControls = new List<Control>();

        private readonly TextBox _errorProgram = new TextBox();
        private readonly TextBox _missingDll = new TextBox();
        private readonly TextBox _errorName = new TextBox();
        private readonly TextBox _errorCode = new TextBox();
        private readonly TextBox _address = new TextBox();
        private readonly TextBox _operate = new TextBox();
        private readonly TextBox _memoryAddress = new TextBox();
        private readonly TextBox _cannotBe = new TextBox();

        private readonly TextBox _customTitle = new TextBox();
        private readonly TextBox _customText = new TextBox();
        private readonly ComboBox _customIcon = new ComboBox();
        private readonly Button _useSystemIcon = new Button();
        private readonly FlowLayoutPanel _customIconActions;
        private string? _customIconData;
        private Bitmap? _customIconPreview;
        private readonly TextBox _customButtonSpec = new TextBox();
        private bool _customButtonsInitialized;
        private readonly ComboBox _messageBoxButtonsCombo = new ComboBox();
        private readonly CheckBox _messageBoxHelp = new CheckBox();
        private readonly CheckBox _hideClose = new CheckBox();
        private readonly FlowLayoutPanel _buttonsPanel = new FlowLayoutPanel();
        private CheckBox[] _buttonChecks = Array.Empty<CheckBox>();

        private readonly TextBox _logFolder = new TextBox();
        private readonly CheckBox _useRuntimeFolder = new CheckBox();
        private readonly Button _browseButton = new Button();
        private Bitmap _browseIcon = CreateFolderIcon(16);
        private readonly Button _generateButton = new Button();
        private readonly Label _statusLabel = new Label();
        private readonly Button _okButton = new Button();
        private readonly Button _cancelButton = new Button();

        private bool _suspendPreview;
        private bool _layoutReady;
        private bool _parameterRowsPending;
        private ReportFunction? _displayedFunction;
        private float _scale = 1F;

        public PopupDefinition? Result { get; private set; }
        internal Func<PopupDefinition, bool>? ConfirmChanges { get; set; }

        public PopupEditorForm(PopupDefinition? definition, bool isEdit)
            : this(definition, isEdit, null)
        {
        }

        internal PopupEditorForm(PopupDefinition? definition, bool isEdit,
            Func<string, string?>? validateCallName, string defaultCallName = "")
        {
            _validateCallName = validateCallName;
            Text = isEdit ? UiStrings.EditPopup : UiStrings.AddPopup;
            Font = new Font("Microsoft YaHei UI", 9F);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(700, 400);
            BackColor = Canvas;
            ForeColor = Ink;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            _footer = NewButtons(_okButton, _cancelButton);
            _useSystemIcon.Text = UiStrings.UseSystemPopupIcon;
            StyleButton(_useSystemIcon);
            _useSystemIcon.BindAction(LauncherAction.ResetPopupIcon);
            _useSystemIcon.Click += (_, _) => SetCustomIcon(null);
            _customIconActions = NewButtons(NewButton(UiStrings.ChooseIco, ChooseCustomIcon, LauncherAction.ImportPopupIcon), _useSystemIcon);
            CreateControls();
            BuildLayout();

            AcceptButton = _okButton;
            CancelButton = _cancelButton;
            LoadDefinition(definition ?? CreateDefaultDefinition());
            if (definition is null)
            {
                _callName.Text = defaultCallName;
            }
        }

        private void CreateControls()
        {
            _functions.Add(new FunctionOption(ReportFunction.DllMissing, UiStrings.MissingDllPopupType));
            _functions.Add(new FunctionOption(ReportFunction.ExeError, UiStrings.ApplicationExceptionPopupType));
            _functions.Add(new FunctionOption(ReportFunction.MemoryError, UiStrings.MemoryErrorPopupType));
            _functions.Add(new FunctionOption(ReportFunction.Custom, UiStrings.CustomDialogPopupType));
            _functions.Add(new FunctionOption(ReportFunction.CustomMessageBox, UiStrings.StandardMessageBoxPopupType));
            foreach (FunctionOption option in _functions)
            {
                _functionCombo.Items.Add(option);
            }
            _functionCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _functionCombo.SelectionChangeCommitted += (_, _) => this.RecordAction(LauncherAction.ChoosePopupType);
            _customIcon.SelectionChangeCommitted += (_, _) => this.RecordAction(LauncherAction.ChoosePopupIcon);
            _messageBoxButtonsCombo.SelectionChangeCommitted += (_, _) => this.RecordAction(LauncherAction.ChooseButtonSet);
            _functionCombo.SelectedIndexChanged += (_, _) => QueueParameterRows();
            _functionCombo.DropDownClosed += (_, _) => QueueParameterRows();

            _preview.Dock = DockStyle.Top;
            _preview.Height = 182;
            _preview.BackColor = Canvas;
            _preview.Margin = new Padding(0);

            _paramsTable.AutoSize = true;
            _paramsTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _paramsTable.ColumnCount = 2;
            _paramsTable.Dock = DockStyle.Top;
            _paramsTable.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
            _paramsTable.Margin = new Padding(0);
            _paramsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _paramsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _errorProgram.Text = "Demo.exe";
            _missingDll.Text = "MSVCP140.dll";
            _errorName.Text = "0xC0000005";
            _errorCode.Text = UiStrings.SampleAccessViolation;
            _address.Text = "0x00007FF612340000";
            _operate.Text = "0x00401000";
            _memoryAddress.Text = "0x00000000";
            _cannotBe.Text = "read";

            _customTitle.Text = UiStrings.CustomError;
            _customText.Text = UiStrings.DefaultCustomMessage;
            _customText.Multiline = true;
            _customText.Height = 64;
            _customText.ScrollBars = ScrollBars.Vertical;
            _customText.AcceptsReturn = true;

            _customIcon.DropDownStyle = ComboBoxStyle.DropDownList;
            _customIcon.Items.AddRange(new object[] { UiStrings.None, UiStrings.Error, UiStrings.Warning, UiStrings.Information, UiStrings.Question });
            _customIcon.SelectedIndex = 1;

            _messageBoxButtonsCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _messageBoxButtonsCombo.Items.AddRange(MessageBoxButtonSets
                .Select(key => string.Join(" / ", GetMessageBoxButtonLabels(key))).ToArray());
            _messageBoxButtonsCombo.SelectedIndex = 0;

            _messageBoxHelp.Text = UiStrings.ShowHelpButton;
            _messageBoxHelp.AutoSize = true;
            _messageBoxHelp.Margin = new Padding(0, 8, 0, 4);

            _hideClose.Text = UiStrings.HideCloseButton;
            _hideClose.AutoSize = true;

            _buttonsPanel.AutoSize = true;
            _buttonsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _buttonsPanel.WrapContents = true;
            _buttonsPanel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _buttonsPanel.Margin = new Padding(0);

            string[] buttonLabels = { UiStrings.Ok, UiStrings.Cancel, UiStrings.Yes, UiStrings.No, UiStrings.Retry, UiStrings.Ignore, UiStrings.Abort, UiStrings.Continue };
            var toggleActions = new[] { LauncherAction.ToggleOk, LauncherAction.ToggleCancel, LauncherAction.ToggleYes,
                LauncherAction.ToggleNo, LauncherAction.ToggleRetry, LauncherAction.ToggleIgnore, LauncherAction.ToggleAbort,
                LauncherAction.ToggleContinue };
            _buttonChecks = new CheckBox[buttonLabels.Length];
            for (int i = 0; i < buttonLabels.Length; i++)
            {
                var checkBox = new CheckBox
                {
                    Text = buttonLabels[i],
                    AutoSize = true,
                    Margin = new Padding(0, 2, 16, 2),
                };
                checkBox.BindAction(toggleActions[i]);
                checkBox.CheckedChanged += (_, _) => UpdatePreview();
                _buttonsPanel.Controls.Add(checkBox);
                _buttonChecks[i] = checkBox;
            }
            _buttonChecks[0].Checked = true;
            var customButtonsTip = new ToolTip();
            customButtonsTip.SetToolTip(_customButtonSpec, UiStrings.CustomButtonHelp);
            _customButtonSpec.TextChanged += (_, _) =>
            {
                _buttonsPanel.Enabled = string.IsNullOrWhiteSpace(_customButtonSpec.Text);
                UpdatePreview();
            };

            foreach (TextBox textBox in new[]
                     {
                         _errorProgram, _missingDll, _errorName, _errorCode, _address,
                         _operate, _memoryAddress, _cannotBe, _customTitle, _customText,
                     })
            {
                textBox.TextChanged += (_, _) => UpdatePreview();
            }
            _customIcon.SelectedIndexChanged += (_, _) => UpdatePreview();
            _messageBoxButtonsCombo.SelectedIndexChanged += (_, _) => UpdatePreview();
            _messageBoxHelp.BindAction(LauncherAction.ToggleHelp);
            _hideClose.BindAction(LauncherAction.ToggleClose);
            _messageBoxHelp.CheckedChanged += (_, _) => UpdatePreview();
            _hideClose.CheckedChanged += (_, _) => UpdatePreview();

            _logFolder.Text = GetDefaultLogFolder();
            _logFolder.Dock = DockStyle.Fill;
            _logFolder.Margin = new Padding(0, 4, 8, 4);

            _browseButton.Text = string.Empty;
            _browseButton.Image = _browseIcon;
            _browseButton.ImageAlign = ContentAlignment.MiddleCenter;
            _browseButton.AccessibleName = UiStrings.ChooseLogFolder;
            _browseButton.Width = 36;
            _browseButton.Height = 25;
            _browseButton.Margin = new Padding(0, 4, 0, 4);
            _browseButton.BindAction(LauncherAction.BrowseLogs);
            _browseButton.Click += (_, _) => BrowseLogFolder();
            var browseTip = new ToolTip();
            browseTip.SetToolTip(_browseButton, UiStrings.ChooseLogFolder);

            _useRuntimeFolder.Text = UiStrings.SaveLogsBesideTheEXE;
            _useRuntimeFolder.AutoSize = true;
            _useRuntimeFolder.Checked = true;
            _useRuntimeFolder.Margin = new Padding(0, 8, 0, 4);
            _useRuntimeFolder.CheckAlign = ContentAlignment.MiddleLeft;
            var runtimeTip = new ToolTip();
            runtimeTip.SetToolTip(
                _useRuntimeFolder,
                UiStrings.RuntimeLogDisablesFolderExplanation
                + UiStrings.SelectedLogFolderExplanation);
            _useRuntimeFolder.Click += (_, _) => this.RecordAction(_useRuntimeFolder.Checked
                ? LauncherAction.LogsBesideExe : LauncherAction.LogsInFolder);
            _useRuntimeFolder.CheckedChanged += (_, _) => UpdateLogFolderEnabledState();
            UpdateLogFolderEnabledState();

            _generateButton.Text = UiStrings.GeneratePopupExe;
            _generateButton.Width = 120;
            _generateButton.Height = 32;
            _generateButton.Margin = new Padding(0, 0, 12, 0);
            _generateButton.BindAction(LauncherAction.GenerateExe);
            _generateButton.Click += (_, _) => GenerateExecutable();

            _statusLabel.AutoSize = false;
            _statusLabel.Width = 500;
            _statusLabel.Height = 24;
            _statusLabel.AutoEllipsis = true;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.ForeColor = Color.DimGray;
            _statusLabel.Margin = new Padding(0, 4, 0, 0);

            _okButton.Text = UiStrings.Ok;
            _okButton.BindAction(LauncherAction.ConfirmPopup);
            _cancelButton.BindAction(LauncherAction.CancelPopup);
            StyleButton(_okButton, primary: true, horizontalPadding: 18);
            _okButton.Click += (_, _) => ConfirmEdit();

            _cancelButton.Text = UiStrings.Cancel;
            StyleButton(_cancelButton, horizontalPadding: 18);
            _cancelButton.DialogResult = DialogResult.Cancel;
        }

        private void BuildLayout()
        {
            _layout.Padding = new Padding(18, 14, 18, 14);
            _layout.RowCount = 2;
            _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _viewport.Dock = DockStyle.Fill;
            _viewport.AutoScroll = true;
            _viewport.Margin = new Padding(0);
            _layout.Controls.Add(_viewport, 0, 0);

            _content.Dock = DockStyle.Top;
            _content.AutoSize = true;
            _content.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _content.RowCount = 2;
            _content.Margin = new Padding(0);
            _content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _viewport.Controls.Add(_content);

            var settings = NewSection();
            settings.AutoSize = true;
            settings.Margin = new Padding(0, 0, 0, 10);
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.Controls.Add(SectionHeader(UiStrings.PopupSettings, string.Empty), 0, 0);
            settings.Controls.Add(_paramsTable, 0, 1);
            _content.Controls.Add(settings, 0, 0);

            var previewCard = NewSection();
            previewCard.AutoSize = true;
            previewCard.Margin = new Padding(0);
            previewCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            previewCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            previewCard.Controls.Add(SectionHeader(UiStrings.LivePreview, string.Empty), 0, 0);
            previewCard.Controls.Add(_preview, 0, 1);
            _content.Controls.Add(previewCard, 0, 1);

            _footer.FlowDirection = FlowDirection.RightToLeft;
            _footer.Margin = new Padding(0, 10, 0, 0);
            _layout.Controls.Add(_footer, 0, 1);
            Controls.Add(_layout);
        }

        private static PopupDefinition CreateDefaultDefinition()
        {
            return new PopupDefinition
            {
                Function = ReportFunction.DllMissing,
                ErrorProgram = "Demo.exe",
                MissingDll = "MSVCP140.dll",
            };
        }

        private void LoadDefinition(PopupDefinition definition)
        {
            int functionIndex = (int)definition.Function;
            if (functionIndex < 0 || functionIndex >= _functions.Count)
            {
                functionIndex = 0;
            }
            _functionCombo.SelectedIndex = functionIndex;

            _callName.Text = definition.CallName;
            _errorProgram.Text = definition.ErrorProgram;
            _missingDll.Text = definition.MissingDll;
            _errorName.Text = definition.ErrorName;
            _errorCode.Text = definition.ErrorCode;
            _address.Text = definition.Address;
            _operate.Text = definition.Operate;
            _memoryAddress.Text = definition.MemoryAddress;
            _cannotBe.Text = definition.CannotBe;

            _customTitle.Text = definition.Title;
            _customText.Text = definition.Text;
            _customIcon.SelectedIndex = IconIndex(definition.Icon);
            SetCustomIcon(definition.CustomIcon);
            _hideClose.Checked = definition.HideCloseButton != 0;

            if (definition.Function == ReportFunction.CustomMessageBox)
            {
                SetMessageBoxButtons(definition.Buttons);
            }
            else if (definition.Function == ReportFunction.Custom)
            {
                SetCustomButtons(definition.Buttons);
            }

            BuildParameterRows();
        }

        private void ConfirmEdit()
        {
            ApplySelectedPopupType();
            PopupDefinition definition = BuildDefinition();
            if (_validateCallName?.Invoke(definition.CallName) is string nameError)
            {
                MessageBox.Show(this, nameError, UiStrings.InvalidCallName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _callName.Focus();
                _callName.SelectAll();
                return;
            }
            if (definition.Function == ReportFunction.Custom &&
                PopupDefinition.ParseCustomButtons(definition.Buttons).Length > 8)
            {
                MessageBox.Show(this, UiStrings.MaximumCustomButtons, UiStrings.LauncherName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (ConfirmChanges?.Invoke(definition) == false) return;
            Result = definition;
            DialogResult = DialogResult.OK;
            Close();
        }

        private PopupDefinition BuildDefinition()
        {
            var option = (FunctionOption)_functionCombo.SelectedItem!;
            var definition = new PopupDefinition
            {
                Function = option.Kind,
                CallName = _callName.Text.Trim(),
                ErrorProgram = _errorProgram.Text,
                MissingDll = _missingDll.Text,
                ErrorName = _errorName.Text,
                ErrorCode = _errorCode.Text,
                Address = _address.Text,
                Operate = _operate.Text,
                MemoryAddress = _memoryAddress.Text,
                CannotBe = _cannotBe.Text,
                Title = _customTitle.Text,
                Text = _customText.Text,
                Icon = GetSelectedIconKey(),
                RepeatCount = 1,
                Infinite = false,
            };

            switch (option.Kind)
            {
                case ReportFunction.Custom:
                    definition.CustomIcon = _customIconData;
                    definition.Buttons = GetCustomButtonSpec();
                    definition.HideCloseButton = _hideClose.Checked ? 1 : 0;
                    break;
                case ReportFunction.CustomMessageBox:
                    definition.Buttons = GetMessageBoxButtonsSpec();
                    break;
            }

            return definition;
        }

        private string GetCheckedButtonSpec() =>
            string.Join("|", _buttonChecks.Where(checkBox => checkBox.Checked).Select(checkBox => checkBox.Text));

        private string GetCustomButtonSpec() =>
            string.IsNullOrWhiteSpace(_customButtonSpec.Text) ? GetCheckedButtonSpec() : _customButtonSpec.Text;

        private void SetCustomButtons(string spec)
        {
            string[] selected = PopupDefinition.ParseCustomButtons(spec);
            bool any = false;
            foreach (CheckBox checkBox in _buttonChecks)
            {
                bool isChecked = selected.Contains(checkBox.Text, StringComparer.Ordinal);
                checkBox.Checked = isChecked;
                any |= isChecked;
            }
            if (!any)
            {
                _buttonChecks[0].Checked = true;
            }
            // The text field preserves labels and ordering that the presets cannot express.
            _customButtonSpec.Text = string.Join("|", selected) == GetCheckedButtonSpec() ? string.Empty : spec;
            _customButtonsInitialized = true;
        }

        private void SetMessageBoxButtons(string spec)
        {
            string baseSpec = spec;
            bool hasHelp = false;
            string[] tokens = spec.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Any(token => string.Equals(token.Trim(), "help", StringComparison.OrdinalIgnoreCase)))
            {
                hasHelp = true;
                baseSpec = string.Join(
                    "|",
                    tokens.Where(token => !string.Equals(token.Trim(), "help", StringComparison.OrdinalIgnoreCase)));
            }

            int index = Array.IndexOf(MessageBoxButtonSets, baseSpec.Trim().ToLowerInvariant());
            _messageBoxButtonsCombo.SelectedIndex = index >= 0 ? index : 0;
            _messageBoxHelp.Checked = hasHelp;
        }

        private static int IconIndex(string icon)
        {
            return icon switch
            {
                "error" => 1,
                "warning" => 2,
                "info" => 3,
                "question" => 4,
                _ => 0,
            };
        }

        private void QueueParameterRows()
        {
            if (!_layoutReady || _parameterRowsPending || !IsHandleCreated) return;

            _parameterRowsPending = true;
            // Let the native combo box finish processing its selection and closing its dropdown.
            BeginInvoke((MethodInvoker)(() =>
            {
                _parameterRowsPending = false;
                ApplySelectedPopupType();
            }));
        }

        private void ApplySelectedPopupType()
        {
            if (Disposing || IsDisposed || _functionCombo.DroppedDown ||
                _functionCombo.SelectedItem is not FunctionOption option || option.Kind == _displayedFunction) return;

            BuildParameterRows(keepTypeRows: true);
            FitWindowToContent();
            RedrawDialog();
        }

        private void ClearParameterRows(int firstRow)
        {
            for (int index = _paramsTable.Controls.Count - 1; index >= 0; index--)
            {
                Control control = _paramsTable.Controls[index];
                if (_paramsTable.GetRow(control) < firstRow) continue;

                _paramsTable.Controls.RemoveAt(index);
                if (_generatedControls.Remove(control))
                {
                    // Keep the input controls for the next time this popup type is selected.
                    control.Controls.Clear();
                    control.Dispose();
                }
            }
            while (_paramsTable.RowStyles.Count > firstRow)
            {
                _paramsTable.RowStyles.RemoveAt(_paramsTable.RowStyles.Count - 1);
            }
            _paramsTable.RowCount = firstRow;
        }

        private void BuildParameterRows(bool keepTypeRows = false)
        {
            if (_functionCombo.SelectedItem is not FunctionOption option)
            {
                return;
            }

            _suspendPreview = true;
            _paramsTable.SuspendLayout();
            int firstRow = keepTypeRows ? (_validateCallName is null ? 1 : 2) : 0;
            ClearParameterRows(firstRow);
            if (!keepTypeRows)
            {
                AddRow(UiStrings.PopupType, _functionCombo);
                if (_validateCallName is not null)
                {
                    AddRow(UiStrings.CallName, _callName);
                }
            }

            switch (option.Kind)
            {
                case ReportFunction.DllMissing:
                    EnsureDefault(_errorProgram, "Demo.exe");
                    EnsureDefault(_missingDll, "MSVCP140.dll");
                    AddRow(UiStrings.Program, _errorProgram);
                    AddRow(UiStrings.MissingModule, _missingDll);
                    break;

                case ReportFunction.ExeError:
                    EnsureDefault(_errorProgram, "Demo.exe");
                    EnsureDefault(_errorName, "0xC0000005");
                    EnsureDefault(_errorCode, "Access violation");
                    EnsureDefault(_address, "0x00007FF612340000");
                    AddRow(UiStrings.Program, _errorProgram);
                    AddRow(UiStrings.ExceptionName, _errorName);
                    AddRow(UiStrings.ErrorCode, _errorCode);
                    AddRow(UiStrings.Address, _address);
                    break;

                case ReportFunction.MemoryError:
                    EnsureDefault(_errorProgram, "Demo.exe");
                    EnsureDefault(_operate, "0x00401000");
                    EnsureDefault(_memoryAddress, "0x00000000");
                    EnsureDefault(_cannotBe, "read");
                    AddRow(UiStrings.Program, _errorProgram);
                    AddRow(UiStrings.InstructionAddress, _operate);
                    AddRow(UiStrings.ReferencedAddress, _memoryAddress);
                    AddRow(UiStrings.AccessType, _cannotBe);
                    break;

                case ReportFunction.Custom:
                    // Seed from the visible labels once. Later type changes keep the user's custom edits.
                    if (!_customButtonsInitialized)
                    {
                        SetCustomButtons(string.Join("|", GetMessageBoxButtonLabels(GetMessageBoxButtonsSpec())));
                    }
                    AddRow(UiStrings.Title, _customTitle);
                    AddRow(UiStrings.Message, _customText, 74);
                    AddRow(UiStrings.Icon, _customIcon);
                    AddRow(UiStrings.CustomPopupIcon, _customIconActions, height: null);
                    AddRow(UiStrings.Buttons, _buttonsPanel, height: null);
                    AddRow(UiStrings.CustomButtons, _customButtonSpec);
                    AddRow(UiStrings.Options, _hideClose);
                    break;

                case ReportFunction.CustomMessageBox:
                    AddRow(UiStrings.Title, _customTitle);
                    AddRow(UiStrings.Message, _customText, 74);
                    AddRow(UiStrings.Icon, _customIcon);
                    AddRow(UiStrings.ButtonSet, _messageBoxButtonsCombo);
                    AddRow(UiStrings.Options, _messageBoxHelp);
                    break;
            }

            _paramsTable.ResumeLayout(performLayout: true);
            _content.PerformLayout();
            _suspendPreview = false;
            _displayedFunction = option.Kind;
            UpdateIconActions();
            UpdatePreview();
        }

        private int S(int value) => (int)Math.Round(value * _scale);

        private void AddRow(string label, Control control, int? height = 36)
        {
            int row = _paramsTable.RowCount++;
            _paramsTable.RowStyles.Add(height is int fixedHeight
                ? new RowStyle(SizeType.Absolute, S(fixedHeight))
                : new RowStyle(SizeType.AutoSize));

            var caption = NewLabel(label);
            caption.ForeColor = MutedInk;
            caption.Margin = new Padding(S(3), 0, S(8), 0);
            caption.MinimumSize = new Size(S(85), 0);
            _generatedControls.Add(caption);
            _paramsTable.Controls.Add(caption, 0, row);

            control.AccessibleName = label;
            Control field = control;
            if (control is TextBox text)
            {
                field = NewPathField(text, label);
                field.Padding = new Padding(S(8), text.Multiline ? S(6) : S(2), S(8), text.Multiline ? S(6) : S(2));
                _generatedControls.Add(field);
            }
            else
            {
                if (control is ComboBox)
                {
                    control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                    control.BackColor = SystemColors.Window;
                    control.ForeColor = Ink;
                }
                else if (control is CheckBox)
                {
                    control.Anchor = AnchorStyles.Left;
                }
            }
            field.Margin = new Padding(0, S(3), 0, S(3));
            _paramsTable.Controls.Add(field, 1, row);
        }

        private void EnsureDefault(TextBox textBox, string value)
        {
            if (string.IsNullOrEmpty(textBox.Text))
            {
                textBox.Text = value;
            }
        }

        private void UpdatePreview()
        {
            if (_suspendPreview)
            {
                return;
            }
            _preview.Data = BuildPreviewData();
        }

        private void ChooseCustomIcon()
        {
            if (IconFile.Choose(this) is string icon) SetCustomIcon(icon);
        }

        private void SetCustomIcon(string? icon)
        {
            Bitmap? preview = icon is null ? null : IconFile.CreatePreview(icon);
            _customIconPreview?.Dispose();
            _customIconPreview = preview;
            _customIconData = icon;
            UpdateIconActions();
            UpdatePreview();
        }

        private void UpdateIconActions()
        {
            _useSystemIcon.Enabled = _customIconData is not null;
            _customIcon.Enabled = _displayedFunction != ReportFunction.Custom || _customIconData is null;
        }

        private PreviewData BuildPreviewData()
        {
            if (_functionCombo.SelectedItem is not FunctionOption option)
            {
                return new PreviewData();
            }

            string program = TextOr(_errorProgram.Text, UiStrings.UnknownProgram);

            switch (option.Kind)
            {
                case ReportFunction.DllMissing:
                {
                    string missingDll = TextOr(_missingDll.Text, UiStrings.UnknownModule);
                    return new PreviewData
                    {
                        Title = UiStrings.SystemErrorTitle(program),
                        Body = UiStrings.MissingDllBody(missingDll),
                        Icon = "error",
                        Buttons = new[] { UiStrings.Ok },
                    };
                }

                case ReportFunction.ExeError:
                {
                    string errorName = TextOr(_errorName.Text, UiStrings.UnknownException);
                    string errorCode = TextOr(_errorCode.Text, UiStrings.UnknownCode);
                    string address = TextOr(_address.Text, UiStrings.UnknownAddress);
                    return new PreviewData
                    {
                        Title = UiStrings.ApplicationErrorTitle(program),
                        Body = UiStrings.ApplicationErrorBody(errorName, errorCode, address)
                               + UiStrings.TerminateOrDebugInstructions,
                        Icon = "error",
                        Buttons = new[] { UiStrings.Ok, UiStrings.Cancel },
                    };
                }

                case ReportFunction.MemoryError:
                {
                    string operate = TextOr(_operate.Text, "0x00000000");
                    string memoryAddress = TextOr(_memoryAddress.Text, "0x00000000");
                    string cannotBe = TextOr(_cannotBe.Text, "read");
                    return new PreviewData
                    {
                        Title = UiStrings.ApplicationErrorTitle(program),
                        Body = UiStrings.MemoryErrorBody(operate, memoryAddress, cannotBe)
                               + UiStrings.TerminateOrDebugInstructions,
                        Icon = "error",
                        Buttons = new[] { UiStrings.Ok, UiStrings.Cancel },
                    };
                }

                case ReportFunction.Custom:
                {
                    string[] selectedButtons = PopupDefinition.ParseCustomButtons(GetCustomButtonSpec());
                    if (selectedButtons.Length == 0)
                    {
                        selectedButtons = new[] { UiStrings.Ok };
                    }
                    return new PreviewData
                    {
                        Title = TextOr(_customTitle.Text, UiStrings.Error),
                        Body = _customText.Text,
                        Icon = GetSelectedIconKey(),
                        CustomIcon = _customIconPreview,
                        Buttons = selectedButtons,
                        HideClose = _hideClose.Checked,
                    };
                }

                case ReportFunction.CustomMessageBox:
                {
                    return new PreviewData
                    {
                        Title = TextOr(_customTitle.Text, UiStrings.Error),
                        Body = _customText.Text,
                        Icon = GetSelectedIconKey(),
                        Buttons = GetMessageBoxButtonLabels(GetMessageBoxButtonsSpec()),
                    };
                }

                default:
                    return new PreviewData();
            }
        }

        private static readonly string[] MessageBoxButtonSets =
            { "ok", "okcancel", "yesno", "yesnocancel", "retrycancel", "abortretryignore", "canceltrycontinue" };

        private string GetMessageBoxButtonsSpec() =>
            MessageBoxButtonSets[Math.Max(0, _messageBoxButtonsCombo.SelectedIndex)] + (_messageBoxHelp.Checked ? "|help" : "");

        private static string[] GetMessageBoxButtonLabels(string spec)
        {
            bool hasHelp = false;
            string? setLabel = null;
            foreach (string token in spec.Split('|'))
            {
                string key = token.Trim();
                if (key.Length == 0)
                {
                    continue;
                }
                if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase))
                {
                    hasHelp = true;
                    continue;
                }

                setLabel = key.ToLowerInvariant() switch
                {
                    "ok" => UiStrings.Ok,
                    "okcancel" => UiStrings.OkCancelButtons,
                    "yesno" => UiStrings.YesNoButtons,
                    "yesnocancel" => UiStrings.YesNoCancelButtons,
                    "retrycancel" => UiStrings.RetryCancelButtons,
                    "abortretryignore" => UiStrings.AbortRetryIgnoreButtons,
                    "canceltrycontinue" => UiStrings.CancelTryAgainContinueButtons,
                    _ => null,
                };
            }

            string[] labels = (setLabel ?? UiStrings.Ok).Split('|');
            return hasHelp ? labels.Append(UiStrings.Help).ToArray() : labels;
        }

        private string GetSelectedIconKey()
        {
            switch (_customIcon.SelectedIndex)
            {
                case 1:
                    return "error";
                case 2:
                    return "warning";
                case 3:
                    return "info";
                case 4:
                    return "question";
                default:
                    return "none";
            }
        }

        private void UpdateLogFolderEnabledState()
        {
            bool runtimeFolder = _useRuntimeFolder.Checked;
            _logFolder.Enabled = !runtimeFolder;
            _browseButton.Enabled = !runtimeFolder;
        }

        private void BrowseLogFolder()
        {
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

        private void GenerateExecutable()
        {
            string logFolder = _logFolder.Text.Trim();
            if (!_useRuntimeFolder.Checked)
            {
                if (logFolder.Length == 0)
                {
                    MessageBox.Show(this, UiStrings.LogFolderRequired, UiStrings.LauncherName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                try
                {
                    logFolder = Path.GetFullPath(logFolder);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, UiStrings.InvalidLogFolderPrefix + ex.Message, UiStrings.LauncherName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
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
                        return;
                    }
                    try
                    {
                        Directory.CreateDirectory(logFolder);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, UiStrings.CreateLogFolderFailedPrefix + ex.Message, UiStrings.LauncherName,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }
            }
            else
            {
                // 日志跟随生成程序的运行文件夹，这里只为“另存为”对话框准备一个初始目录。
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
                PlayerConfig config = BuildPlayerConfig(logFolder);
                Generator.Generate(Application.ExecutablePath, dllPath, dialog.FileName, config);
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

        private PlayerConfig BuildPlayerConfig(string logFolder)
        {
            var option = (FunctionOption)_functionCombo.SelectedItem!;
            var config = new PlayerConfig
            {
                Function = option.Kind,
                LogFolder = logFolder,
                UseRuntimeFolder = _useRuntimeFolder.Checked,
            };

            switch (option.Kind)
            {
                case ReportFunction.DllMissing:
                    config.ErrorProgram = _errorProgram.Text;
                    config.MissingDll = _missingDll.Text;
                    break;
                case ReportFunction.ExeError:
                    config.ErrorProgram = _errorProgram.Text;
                    config.ErrorName = _errorName.Text;
                    config.ErrorCode = _errorCode.Text;
                    config.Address = _address.Text;
                    break;
                case ReportFunction.MemoryError:
                    config.ErrorProgram = _errorProgram.Text;
                    config.Operate = _operate.Text;
                    config.MemoryAddress = _memoryAddress.Text;
                    config.CannotBe = _cannotBe.Text;
                    break;
                case ReportFunction.Custom:
                    config.Title = _customTitle.Text;
                    config.Text = _customText.Text;
                    config.Icon = GetSelectedIconKey();
                    config.CustomIcon = _customIconData;
                    config.Buttons = GetCustomButtonSpec();
                    config.HideCloseButton = _hideClose.Checked ? 1 : 0;
                    break;
                case ReportFunction.CustomMessageBox:
                    config.Title = _customTitle.Text;
                    config.Text = _customText.Text;
                    config.Icon = GetSelectedIconKey();
                    config.Buttons = GetMessageBoxButtonsSpec();
                    break;
            }

            return config;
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

                ushort machine = reader.ReadUInt16();
                return machine == 0x8664;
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

        private static string TextOr(string value, string fallback)
        {
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        private static Bitmap CreateFolderIcon(int size)
        {
            var bitmap = new Bitmap(size, size);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Transparent);
            graphics.ScaleTransform(size / 16f, size / 16f);
            using var tab = new SolidBrush(Color.FromArgb(220, 170, 60));
            using var body = new SolidBrush(Color.FromArgb(245, 205, 100));
            using var outline = new Pen(Color.FromArgb(150, 115, 40));
            graphics.FillRectangle(tab, 1, 3, 7, 3);
            graphics.FillRectangle(body, 1, 5, 14, 9);
            graphics.DrawRectangle(outline, 1, 5, 13, 8);
            return bitmap;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            _scale = DpiHelper.GetScale(Handle);
            SuspendLayout();
            if (_scale > 1.01F)
            {
                Scale(new SizeF(_scale, _scale));
            }
            _preview.Height = S(182);
            BuildParameterRows();
            ResumeLayout(performLayout: true);

            int iconSize = Math.Max(16, S(16));
            if (_browseIcon.Width != iconSize)
            {
                Bitmap icon = CreateFolderIcon(iconSize);
                _browseButton.Image = icon;
                _browseIcon.Dispose();
                _browseIcon = icon;
            }

            _layoutReady = true;
            FitWindowToContent();
            CenterToParent();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RedrawDialog();
        }

        private void RedrawDialog()
        {
            if (IsHandleCreated && Visible)
            {
                // Clear the previous layout, including pixels copied when native controls moved.
                RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero,
                    RedrawInvalidate | RedrawErase | RedrawFrame | RedrawAllChildren | RedrawUpdateNow);
            }
        }

        private void FitWindowToContent()
        {
            Rectangle work = Screen.FromControl(Owner ?? this).WorkingArea;
            int frameX = Width - ClientSize.Width;
            int frameY = Height - ClientSize.Height;
            int width = Math.Min(S(700), work.Width - frameX - S(16));
            int innerWidth = Math.Max(1, width - _layout.Padding.Horizontal);
            var available = new Size(innerWidth, 0);
            int height = _content.GetPreferredSize(available).Height
                + _footer.GetPreferredSize(available).Height
                + _footer.Margin.Vertical + _layout.Padding.Vertical;
            ClientSize = new Size(width, Math.Min(height, work.Height - frameY - S(16)));
            if (Top + Height > work.Bottom)
            {
                Top = Math.Max(work.Top, work.Bottom - Height);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _customIconPreview?.Dispose();
                _browseIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class FunctionOption
        {
            public FunctionOption(ReportFunction kind, string display)
            {
                Kind = kind;
                Display = display;
            }

            public ReportFunction Kind { get; }

            public string Display { get; }

            public override string ToString()
            {
                return Display;
            }
        }
    }
}
