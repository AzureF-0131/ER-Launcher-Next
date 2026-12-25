using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed class CompilerDiagnosticsForm : Form
    {
        private readonly DataGridView _diagnostics = new DataGridView();
        private readonly Label _detailTitle = NewLabel(string.Empty);
        private readonly Label _detail = NewLabel(string.Empty);
        private readonly RichTextBox _excerpt = new RichTextBox
        {
            Dock = DockStyle.Top, ReadOnly = true, WordWrap = false, DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Both, BorderStyle = BorderStyle.None,
            AccessibleName = UiStrings.SourceNearTheDiagnostic,
        };
        private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(0) };
        private readonly Button _locate = new Button { Text = UiStrings.GoToCode, Enabled = false };
        private readonly string _buildDirectory;
        private readonly string[]? _sourceLines;
        private readonly Predicate<int> _canLocate;
        private readonly float _scale;

        public int? SelectedSourceLine { get; private set; }

        public CompilerDiagnosticsForm(Form owner, string title, CppFlowCompiler.ToolFailureException failure,
            string? compiledCode, string? guidance, Predicate<int> canLocate)
        {
            _buildDirectory = failure.Directory;
            _sourceLines = compiledCode?.Split('\n');
            _canLocate = canLocate;
            _scale = DpiHelper.GetScale(owner.Handle);

            Text = title;
            Icon = owner.Icon;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            Font = owner.Font;
            BackColor = Canvas;
            ForeColor = Ink;
            AutoScaleMode = AutoScaleMode.None;
            IReadOnlyList<CompilerDiagnostic> diagnostics = CompilerDiagnostic.Parse(failure.Output);
            Rectangle work = Screen.FromControl(owner).WorkingArea;
            int preferredHeight = diagnostics.Count == 0 ? 430 : 305 + 28 * Math.Min(diagnostics.Count, 5);
            ClientSize = new Size(Math.Min(Pixels(720), work.Width - Pixels(32)), Math.Min(Pixels(preferredHeight), work.Height - Pixels(45)));
            MinimumSize = new Size(Math.Min(Width, Pixels(490)), Math.Min(Height, Pixels(355)));

            var layout = NewPanel(1);
            layout.Padding = new Padding(Pixels(16));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            string summary = diagnostics.Count == 0 ? "" :
                UiStrings.ErrorCount(diagnostics.Count(item => item.Severity == DiagnosticSeverity.Error)) +
                UiStrings.WarningCount(diagnostics.Count(item => item.Severity == DiagnosticSeverity.Warning));
            layout.Controls.Add(SectionHeader(compiledCode is null ? title : UiStrings.CppFlowBuildFailed, summary), 0, 0);
            if ((compiledCode is null || diagnostics.Count == 0) && guidance is not null)
            {
                var explanation = NewLabel(guidance);
                explanation.ForeColor = MutedInk;
                explanation.Margin = new Padding(0, 0, 0, Pixels(10));
                void FitExplanation() => explanation.MaximumSize = new Size(Math.Max(1, ClientSize.Width - layout.Padding.Horizontal), 0);
                FitExplanation();
                ClientSizeChanged += (_, _) => FitExplanation();
                layout.Controls.Add(explanation, 0, 1);
            }

            _tabs.Padding = new Point(Pixels(12), Pixels(5));
            if (diagnostics.Count > 0)
            {
                _tabs.TabPages.Add(BuildDiagnosticTab(diagnostics));
            }
            var outputPage = new TabPage(UiStrings.RawOutput) { BackColor = SystemColors.Window, Padding = new Padding(Pixels(10)) };
            var output = new TextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, WordWrap = false,
                BackColor = SystemColors.Window, ForeColor = Ink, ScrollBars = ScrollBars.Both,
                AccessibleName = UiStrings.RawCompilerOutput,
                Text = CppFlowProject.NormalizeCode(failure.Output).Replace("\n", Environment.NewLine),
            };
            var outputLayout = NewPanel(1);
            outputLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outputLayout.Controls.Add(NewLabel(failure.Message), 0, 0);
            outputLayout.Controls.Add(output, 0, 1);
            outputPage.Controls.Add(outputLayout);
            _tabs.TabPages.Add(outputPage);
            _tabs.SelectedIndex = 0;
            layout.Controls.Add(_tabs, 0, 2);

            StyleButton(_locate, primary: true, height: Pixels(30));
            _locate.Click += (_, _) => LocateSelected();
            var copy = new Button { Text = UiStrings.CopyRawOutput, Enabled = failure.Output.Length > 0 };
            StyleButton(copy, height: Pixels(30));
            copy.BindAction(LauncherAction.CopyOutput);
            copy.Click += (_, _) => CopyOutput(failure.Output);
            var close = new Button { Text = UiStrings.Close, DialogResult = DialogResult.Cancel };
            close.BindAction(LauncherAction.CloseDetails);
            StyleButton(close, height: Pixels(30));
            var footer = NewButtons(close, _locate, copy);
            footer.FlowDirection = FlowDirection.RightToLeft;
            footer.Margin = new Padding(0, Pixels(8), 0, 0);
            layout.Controls.Add(footer, 0, 3);
            Controls.Add(layout);
            CancelButton = close;
            _tabs.SelectedIndexChanged += (_, _) => ShowSelection();
            ShowSelection();
            Shown += (_, _) => _tabs.Focus();
        }

        private TabPage BuildDiagnosticTab(IReadOnlyList<CompilerDiagnostic> diagnostics)
        {
            var page = new TabPage(UiStrings.Diagnostics) { BackColor = SystemColors.Window, Padding = new Padding(Pixels(10)) };
            var split = NewPanel(1);
            var listHeight = new RowStyle(SizeType.Absolute);
            split.RowStyles.Add(listHeight);
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _diagnostics.Dock = DockStyle.Fill;
            _diagnostics.ReadOnly = true;
            _diagnostics.MultiSelect = false;
            _diagnostics.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _diagnostics.RowHeadersVisible = false;
            _diagnostics.AllowUserToAddRows = false;
            _diagnostics.AllowUserToDeleteRows = false;
            _diagnostics.AllowUserToResizeRows = false;
            _diagnostics.AllowUserToResizeColumns = false;
            _diagnostics.BorderStyle = BorderStyle.None;
            _diagnostics.BackgroundColor = SystemColors.Window;
            _diagnostics.GridColor = Line;
            _diagnostics.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            _diagnostics.DefaultCellStyle.SelectionBackColor = Selection;
            _diagnostics.DefaultCellStyle.SelectionForeColor = SelectionText;
            _diagnostics.DefaultCellStyle.Padding = new Padding(Pixels(5), 0, Pixels(5), 0);
            _diagnostics.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            int lineHeight = TextRenderer.MeasureText(UiStrings.CompilerMessage, Font).Height;
            _diagnostics.ColumnHeadersHeight = Math.Max(Pixels(30), lineHeight + Pixels(8));
            _diagnostics.RowTemplate.Height = Math.Max(Pixels(27), lineHeight + Pixels(6));
            if (!UseSystemColors)
            {
                _diagnostics.EnableHeadersVisualStyles = false;
                _diagnostics.ColumnHeadersDefaultCellStyle.BackColor = Canvas;
                _diagnostics.ColumnHeadersDefaultCellStyle.ForeColor = MutedInk;
                _diagnostics.ColumnHeadersDefaultCellStyle.SelectionBackColor = Canvas;
                _diagnostics.ColumnHeadersDefaultCellStyle.SelectionForeColor = MutedInk;
                _diagnostics.ColumnHeadersDefaultCellStyle.Padding = _diagnostics.DefaultCellStyle.Padding;
            }
            _diagnostics.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = UiStrings.Severity, Width = Pixels(72), SortMode = DataGridViewColumnSortMode.NotSortable,
            });
            _diagnostics.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = UiStrings.Location, Width = Pixels(158), SortMode = DataGridViewColumnSortMode.NotSortable,
            });
            _diagnostics.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = UiStrings.CompilerMessage, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
            int firstError = -1;
            foreach (CompilerDiagnostic item in diagnostics)
            {
                string kind = item.Severity switch
                {
                    DiagnosticSeverity.Error => UiStrings.Error,
                    DiagnosticSeverity.Warning => UiStrings.Warning,
                    _ => UiStrings.Note,
                };
                int index = _diagnostics.Rows.Add(kind, item.Location, item.Message);
                DataGridViewRow row = _diagnostics.Rows[index];
                row.Tag = item;
                row.Cells[1].ToolTipText = item.File;
                if (!UseSystemColors)
                {
                    Color severityColor = item.Severity switch
                    {
                        DiagnosticSeverity.Error => Color.Firebrick,
                        DiagnosticSeverity.Warning => Color.FromArgb(135, 88, 15),
                        _ => MutedInk,
                    };
                    row.Cells[0].Style.ForeColor = row.Cells[0].Style.SelectionForeColor = severityColor;
                }
                if (firstError < 0 && item.Severity == DiagnosticSeverity.Error)
                {
                    firstError = index;
                }
            }
            _diagnostics.CurrentCell = _diagnostics.Rows[Math.Max(0, firstError)].Cells[0];
            _diagnostics.CurrentCellChanged += (_, _) => ShowSelection();
            _diagnostics.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                {
                    LocateSelected();
                }
            };

            _diagnostics.Margin = new Padding(0, 0, 0, Pixels(10));
            split.Controls.Add(_diagnostics, 0, 0);
            split.Controls.Add(BuildDetailPanel(), 0, 1);
            split.ClientSizeChanged += (_, _) => FitProblemList();
            FitProblemList();
            page.Controls.Add(split);
            return page;

            void FitProblemList()
            {
                int headerAndGap = _diagnostics.ColumnHeadersHeight + _diagnostics.Margin.Vertical;
                int rowHeight = _diagnostics.RowTemplate.Height;
                int availableRows = Math.Max(1, (split.ClientSize.Height - Pixels(130) - headerAndGap) / rowHeight);
                listHeight.Height = headerAndGap + Math.Min(diagnostics.Count, Math.Min(5, availableRows)) * rowHeight;
            }
        }

        private int Pixels(int value) => Math.Max(1, (int)Math.Round(value * _scale));

        private Control BuildDetailPanel()
        {
            var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
            var detail = NewPanel(1);
            detail.Dock = DockStyle.Top;
            detail.AutoSize = true;
            detail.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            detail.BackColor = Canvas;
            detail.Padding = new Padding(Pixels(10));
            for (int index = 0; index < 3; index++)
            {
                detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            _detailTitle.ForeColor = MutedInk;
            _detailTitle.Margin = new Padding(0, 0, 0, Pixels(5));
            _detailTitle.UseMnemonic = false;
            _detail.Margin = new Padding(0);
            _detail.UseMnemonic = false;
            _excerpt.Font = new Font("Consolas", Font.SizeInPoints);
            _excerpt.BackColor = SystemColors.Window;
            _excerpt.ForeColor = Ink;
            _excerpt.Margin = new Padding(0, Pixels(9), 0, 0);
            detail.Controls.Add(_detailTitle, 0, 0);
            detail.Controls.Add(_detail, 0, 1);
            detail.Controls.Add(_excerpt, 0, 2);
            viewport.Controls.Add(detail);
            viewport.ClientSizeChanged += (_, _) => FitDetailText();
            FitDetailText();
            return viewport;

            void FitDetailText()
            {
                int width = Math.Max(1, viewport.ClientSize.Width - detail.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
                _detail.MaximumSize = _detailTitle.MaximumSize = new Size(width, 0);
            }
        }

        private CompilerDiagnostic? CurrentDiagnostic => _diagnostics.CurrentRow?.Tag as CompilerDiagnostic;

        private void ShowSelection()
        {
            var item = CurrentDiagnostic;
            int? sourceLine = item?.GetFlowLine(_buildDirectory);
            _locate.Enabled = _tabs.SelectedIndex == 0 && sourceLine is int line && _canLocate(line);
            if (item is null)
            {
                return;
            }
            string location = item.FileName;
            if (item.Line is int position) location += UiStrings.DiagnosticLine(position);
            if (item.Column is int column) location += UiStrings.DiagnosticColumn(column);
            _detailTitle.Text = location.Length == 0 ? UiStrings.CompilerMessage : location;
            _detail.Text = item.Message;

            if (sourceLine is int target && _sourceLines is not null && target <= _sourceLines.Length)
            {
                int first = Math.Max(1, target - 1);
                int last = Math.Min(_sourceLines.Length, target + 1);
                int digits = last.ToString().Length;
                string[] lines = Enumerable.Range(first, last - first + 1).Select(index =>
                    (index == target ? "> " : "  ") + index.ToString().PadLeft(digits) + " | " + _sourceLines[index - 1]).ToArray();
                ShowExcerpt(lines, target - first);
            }
            else
            {
                string[] lines = CppFlowProject.NormalizeCode(item.Excerpt).TrimEnd('\n')
                    .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                ShowExcerpt(lines, null);
            }
        }

        private void ShowExcerpt(string[] lines, int? highlightedLine)
        {
            _excerpt.Visible = lines.Length > 0;
            _excerpt.Text = string.Join("\n", lines);
            _excerpt.Height = _excerpt.Font.Height * Math.Min(lines.Length, 5) + Pixels(22);
            if (highlightedLine is int index)
            {
                int start = _excerpt.GetFirstCharIndexFromLine(index);
                _excerpt.Select(start, lines[index].Length);
                _excerpt.SelectionBackColor = Selection;
                _excerpt.SelectionColor = SelectionText;
            }
            _excerpt.Select(0, 0);
        }

        private void LocateSelected()
        {
            this.RecordAction(LauncherAction.LocateCode);
            if (_locate.Enabled && CurrentDiagnostic?.GetFlowLine(_buildDirectory) is int line && _canLocate(line))
            {
                SelectedSourceLine = line;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void CopyOutput(string output)
        {
            try
            {
                Clipboard.SetText(output);
            }
            catch (ExternalException)
            {
                MessageBox.Show(this, UiStrings.ClipboardUnavailable, UiStrings.CopyFailed, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
