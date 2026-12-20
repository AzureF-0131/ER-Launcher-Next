using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class ProjectComparisonPage : UserControl, IToolCloseGuard
    {
        private readonly List<Control> _inputs = new List<Control>();
        private readonly List<TextBox> _projectFields = new List<TextBox>();
        private readonly ResultGrid _grid = new ResultGrid();
        private readonly TextBox _status = new TextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = UiTheme.Canvas,
            Margin = new Padding(5, 8, 5, 4), TabStop = false
        };
        private readonly Button _cancel;
        private CancellationTokenSource? _running;
        private Task? _worker;

        public bool ConfirmClose(IWin32Window owner)
        {
            Task? task = _worker;
            if (_running == null || task == null || task.IsCompleted) return true;
            if (MessageBox.Show(owner,
                Choose("正在处理项目文件。取消当前操作并关闭窗口？", "Cancel the current operation and close this window?"),
                Choose("项目对比", "Compare projects"), MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            _running?.Cancel();
            try { if (task.Wait(500)) return true; }
            catch (AggregateException) { return true; }
            Message(Choose("正在取消，请稍后关闭。", "Canceling. Please close this window in a moment."));
            return false;
        }

        public ProjectComparisonPage(string? savedProjectPath)
        {
            AutoScaleMode = AutoScaleMode.None;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            _cancel = Button(Choose("取消", "Cancel"), () => _running?.Cancel());
            _cancel.Visible = false;
            var preview = Comparison();
            if (!string.IsNullOrEmpty(savedProjectPath)) _projectFields[0].Text = savedProjectPath;
            var bottom = Columns(100, 0);
            bottom.AutoSize = true;
            bottom.Controls.Add(_status, 0, 0);
            bottom.Controls.Add(_cancel, 1, 0);
            var panel = Panel(0, 0, 65, 35, 0);
            for (int i = 0; i < _inputs.Count; i++) panel.Controls.Add(_inputs[i], 0, i);
            panel.Controls.Add(_grid, 0, 2);
            panel.Controls.Add(preview, 0, 3);
            panel.Controls.Add(bottom, 0, 4);
            Controls.Add(panel);
            AcceptDrop(this);
        }

        private void AcceptDrop(Control target, TextBox? preferred = null)
        {
            target.AllowDrop = true;
            bool Valid(string[] files) => _running == null && files.Length is 1 or 2 &&
                files.All(p => p.EndsWith(LauncherProject.FileExtension, StringComparison.OrdinalIgnoreCase));
            target.DragEnter += (_, e) => e.Effect =
                e.Data.GetData(DataFormats.FileDrop, false) is string[] files && Valid(files)
                    ? DragDropEffects.Copy & e.AllowedEffect : DragDropEffects.None;
            target.DragDrop += (_, e) =>
            {
                if (!(e.Data.GetData(DataFormats.FileDrop, false) is string[] files) || !Valid(files)) return;
                if (files.Length == 2)
                {
                    _projectFields[0].Text = files[0];
                    _projectFields[1].Text = files[1];
                }
                else
                {
                    var field = preferred ?? _projectFields.FirstOrDefault(f => f.TextLength == 0) ?? _projectFields[1];
                    field.Text = files[0];
                }
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _running?.Cancel();
            base.Dispose(disposing);
        }

        private void Message(string text, bool error = false)
        {
            _status.Text = text.Replace('\r', ' ').Replace('\n', ' ');
            _status.Select(0, 0);
            _status.ForeColor = error && !UiTheme.UseSystemColors ? Color.Firebrick : UiTheme.MutedInk;
        }

        private void Busy(bool busy)
        {
            foreach (var input in _inputs) input.Enabled = !busy;
            _grid.Enabled = !busy;
            _cancel.Visible = busy;
        }

        private async void Run<T>(Func<CancellationToken, T> work, Action<T> completed)
        {
            if (_running != null) return;
            using var source = new CancellationTokenSource();
            _running = source;
            Busy(true);
            Message(Choose("正在处理项目文件…", "Working on project files…"));
            try
            {
                var task = Task.Run(() => work(source.Token));
                _worker = task;
                T result = await task;
                if (!IsDisposed) completed(result);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) Message(Choose("已取消。", "Canceled."));
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException ||
                ex is SecurityException || ex is SerializationException || ex is XmlException || ex is FormatException ||
                ex is ArgumentException || ex is NotSupportedException || ex is CryptographicException ||
                ex is InvalidOperationException || ex is ExternalException)
            {
                if (!IsDisposed) Message(ex.Message, true);
            }
            finally
            {
                _worker = null;
                _running = null;
                if (!IsDisposed) Busy(false);
            }
        }

        private TextBox Input(TableLayoutPanel paths, int row, string label)
        {
            var field = new TextBox { AccessibleName = label, ReadOnly = true };
            AcceptDrop(field, field);
            _projectFields.Add(field);
            var browse = Button(Choose("选择…", "Choose…"), () =>
            {
                using var dialog = new OpenFileDialog { Title = label, Filter = LauncherProject.Filter, RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK) field.Text = dialog.FileName;
            });
            paths.Controls.Add(Label(label), 0, row);
            paths.Controls.Add(UiTheme.NewPathField(field, label), 1, row);
            paths.Controls.Add(browse, 2, row);
            return field;
        }

        private Control Comparison()
        {
            var paths = Columns(0, 100, 0);
            paths.AutoSize = true;
            paths.RowCount = 2;
            paths.RowStyles.Clear();
            paths.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            paths.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var left = Input(paths, 0, Choose("左侧项目", "Left project"));
            var right = Input(paths, 1, Choose("右侧项目", "Right project"));
            _inputs.Add(paths);
            var names = new CheckBox
            {
                Text = Choose("优先按调用名配对", "Match by call name when possible"),
                AutoSize = true, Checked = true, Anchor = AnchorStyles.Left
            };
            var compare = new Button { Text = Choose("对比", "Compare") };
            UiTheme.StyleButton(compare, true);
            var export = new Button { Text = Choose("导出 Markdown…", "Export Markdown…") };
            UiTheme.StyleButton(export);
            ProjectComparison? report = null;
            _grid.Configure((Choose("项目", "Item"), 17), (Choose("字段或行号", "Field or line"), 21),
                (Choose("左侧", "Left"), 31), (Choose("右侧", "Right"), 31));
            _inputs.Add(Row(names, compare, export));
            var preview = Columns(50, 50);
            var a = Editor(true);
            var b = Editor(true);
            var iconA = new PictureBox { SizeMode = PictureBoxSizeMode.CenterImage, Dock = DockStyle.Fill, Visible = false };
            var iconB = new PictureBox { SizeMode = PictureBoxSizeMode.CenterImage, Dock = DockStyle.Fill, Visible = false };
            void SetSide(int side, TextBox box, PictureBox icon)
            {
                var host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
                host.Controls.AddRange(new Control[] { box, icon });
                host.Disposed += (_, _) => icon.Image?.Dispose();
                preview.Controls.Add(host, side, 0);
            }
            SetSide(0, a, iconA);
            SetSide(1, b, iconB);

            void ShowValue(TextBox box, PictureBox image, string? value, string? icon)
            {
                image.Image?.Dispose();
                image.Image = null;
                if (icon != null)
                {
                    try { image.Image = IconFile.CreatePreview(icon); }
                    catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is ExternalException)
                    {
                        value = Choose("图标无法预览。", "Icon preview unavailable.");
                    }
                }
                image.Visible = image.Image != null;
                box.Visible = image.Image == null;
                box.Text = value == null ? "" : CppFlowProject.NormalizeCode(value).Replace("\n", "\r\n");
            }

            void Preview()
            {
                var current = _grid.Selected?[4] as ProjectComparison.Change;
                ShowValue(a, iconA, current?.Before, current?.BeforeIcon);
                ShowValue(b, iconB, current?.After, current?.AfterIcon);
            }
            void Reset()
            {
                report = null;
                compare.Enabled = left.TextLength > 0 && right.TextLength > 0;
                export.Enabled = false;
                _grid.Hint = Choose("选择或拖入两份 .ermproj 文件，查看设置、弹窗与代码差异。",
                    "Choose or drop two .ermproj files to compare settings, popups and code.");
                _grid.ShowRows(Array.Empty<object[]>());
                Preview();
                Message(Choose("只读对比磁盘上的文件。调用名为空或重复时按序号配对。",
                    "Compares saved files. Blank or duplicate call names fall back to position."));
            }
            left.TextChanged += (_, _) => Reset();
            right.TextChanged += (_, _) => Reset();
            names.CheckedChanged += (_, _) => Reset();
            _grid.CurrentCellChanged += (_, _) => Preview();
            compare.Click += (_, _) =>
            {
                string lhs = left.Text, rhs = right.Text;
                bool byName = names.Checked;
                Reset();
                Run(token => new ProjectComparison(ComparisonInput.Read(lhs, token), ComparisonInput.Read(rhs, token),
                    byName, token), result =>
                {
                    report = result;
                    _grid.Hint = Choose("未发现项目差异。", "No project differences found.");
                    _grid.ShowRows(result.Rows.Select(r => new object[] { r.Section, r.Field, r.Before, r.After, r }).ToArray());
                    Preview();
                    export.Enabled = true;
                    string match = result.ByName ? Choose("按调用名配对", "Matched by call name") : Choose("按序号配对", "Matched by position");
                    Message(Choose($"共 {result.Rows.Count:N0} 项差异    ·    {match}    ·    选中一行查看两侧内容。",
                        $"{result.Rows.Count:N0} changes    ·    {match}    ·    Select a row to inspect both sides."));
                });
            };
            export.Click += (_, _) =>
            {
                using var dialog = new SaveFileDialog
                {
                    FileName = "project-diff.md", Filter = "Markdown (*.md)|*.md", RestoreDirectory = true, OverwritePrompt = false,
                    Title = Choose("另存为新报告", "Save a new report")
                };
                if (report == null || dialog.ShowDialog(this) != DialogResult.OK) return;
                string destination = dialog.FileName;
                var snapshot = report;
                Run(token =>
                {
                    snapshot.WriteReport(destination, token);
                    return destination;
                }, path => Message(Choose("已保存 ", "Saved ") + path));
            };
            Reset();
            return preview;
        }
    }
}
