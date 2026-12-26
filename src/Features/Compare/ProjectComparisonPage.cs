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
    internal sealed class ProjectComparisonPage : ToolPage, IToolCloseGuard
    {
        private readonly List<TextBox> _projectFields = new List<TextBox>();
        private readonly TableLayoutPanel _projects = Columns(50, 50);
        private readonly CheckBox _names = new CheckBox
        {
            Text = Choose("优先按调用名配对", "Prefer matching by call name"),
            AutoSize = true, Checked = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 14, 3)
        };
        private readonly Button _compare;
        private readonly Button _export;
        private readonly Button _cancel;
        private readonly Label _status = Status("");
        private readonly ResultGrid _grid = new ResultGrid();
        private readonly ComparisonNotice _empty = new ComparisonNotice();
        private readonly TableLayoutPanel _preview = Columns(50, 50);
        private readonly TableLayoutPanel _results = Panel(62, 38);
        private readonly ComparisonSide _left = new ComparisonSide(Choose("左侧内容", "Left value"));
        private readonly ComparisonSide _right = new ComparisonSide(Choose("右侧内容", "Right value"));
        private readonly ToolTip _tips = new ToolTip();
        private ProjectComparison? _report;
        private CancellationTokenSource? _running;
        private Task? _worker;

        public ProjectComparisonPage(string? savedProjectPath)
        {
            _compare = Button(Choose("开始对比", "Compare"), Compare, true);
            _compare.MinimumSize = new Size(92, 30);
            _export = Button(Choose("导出 Markdown…", "Export Markdown…"), Export);
            _cancel = Button(Choose("取消", "Cancel"), () => _running?.Cancel());
            _cancel.Visible = false;
            SetFooter(_status, _cancel, _export);
            _tips.SetToolTip(_names, Choose("调用名为空或重复时，按弹窗顺序配对。",
                "If call names are missing or duplicated, popups are matched by position."));

            _projects.Margin = new Padding(0, 0, 0, 12);
            AddPair(_projects, ProjectCard(Choose("左侧项目", "Left project")), ProjectCard(Choose("右侧项目", "Right project")));

            var actions = Columns(0, 0);
            actions.AutoSize = true;
            actions.Controls.Add(_names, 0, 0);
            actions.Controls.Add(_compare, 1, 0);
            var card = Section(Choose("对比结果", "Comparison results"), actions, 100);
            _grid.Configure((Choose("项目", "Item"), 17), (Choose("字段或行号", "Field or line"), 21),
                (Choose("左侧", "Left"), 31), (Choose("右侧", "Right"), 31));
            _grid.CurrentCellChanged += (_, _) => Preview();
            var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            content.Controls.AddRange(new Control[] { _grid, _empty });
            card.Controls.Add(content, 0, 1);

            _preview.Name = "comparisonPreview";
            _preview.Margin = new Padding(0, 12, 0, 0);
            AddPair(_preview, _left.Card, _right.Card);
            _results.Controls.Add(card, 0, 0);
            _results.Controls.Add(_preview, 0, 1);
            var layout = Panel(-92, 100);
            layout.Controls.Add(_projects, 0, 0);
            layout.Controls.Add(_results, 0, 1);
            Controls.Add(layout);
            AcceptDrop(this);

            if (!string.IsNullOrEmpty(savedProjectPath)) _projectFields[0].Text = savedProjectPath;
            foreach (var field in _projectFields) field.TextChanged += (_, _) => ResetResults();
            _names.CheckedChanged += (_, _) => ResetResults();
            ResetResults();
        }

        private static void AddPair(TableLayoutPanel pair, Control left, Control right)
        {
            left.Margin = new Padding(0, 0, 6, 0);
            right.Margin = new Padding(6, 0, 0, 0);
            pair.Controls.Add(left, 0, 0);
            pair.Controls.Add(right, 1, 0);
        }

        private Control ProjectCard(string label)
        {
            var card = UiTheme.NewSection();
            card.RowCount = 1;
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var row = Columns(-48, 100, 0);
            var text = Panel(56, 44);
            text.TabIndex = 1;
            text.Margin = new Padding(5, 0, 10, 0);
            var heading = new ComparisonLabel { Text = label, Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold) };
            heading.Disposed += (_, _) => heading.Font.Dispose();
            text.Controls.Add(heading, 0, 0);

            var field = new TextBox
            {
                AccessibleName = label, ReadOnly = true, BorderStyle = BorderStyle.None,
                BackColor = SystemColors.Window, ForeColor = UiTheme.MutedInk,
                Dock = DockStyle.Fill, Margin = Padding.Empty
            };
            string placeholder = Choose("拖入 .ermproj 文件", "Drop an .ermproj file here");
            var hint = new ComparisonLabel { Text = placeholder, ForeColor = UiTheme.MutedInk, IsPath = true };
            var path = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            path.Controls.AddRange(new Control[] { hint, field });
            field.Visible = false;
            // Keep the complete path selectable, but compact it when the field has no focus.
            hint.Click += (_, _) => { if (field.Visible) field.Focus(); };
            field.Enter += (_, _) => { hint.Visible = false; field.SelectAll(); };
            field.Leave += (_, _) => hint.Visible = true;
            field.TextChanged += (_, _) =>
            {
                bool hasFile = field.TextLength > 0;
                int slash = field.Text.LastIndexOf('\\');
                string name = field.Text.Substring(slash + 1);
                if (name.EndsWith(LauncherProject.FileExtension, StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - LauncherProject.FileExtension.Length);
                heading.Text = hasFile ? label + "  ·  " + name : label;
                hint.Text = hasFile ? (slash > 2 ? field.Text.Substring(0, slash) : field.Text) : placeholder;
                hint.Cursor = hasFile ? Cursors.IBeam : Cursors.Default;
                field.Visible = hasFile;
                _tips.SetToolTip(heading, field.Text);
                _tips.SetToolTip(hint, field.Text);
            };
            text.Controls.Add(path, 0, 1);
            _projectFields.Add(field);

            var browse = Button(Choose("选择文件…", "Browse…"), () =>
            {
                using var dialog = new OpenFileDialog { Title = label, Filter = LauncherProject.Filter, RestoreDirectory = true };
                if (dialog.ShowDialog(this) == DialogResult.OK) field.Text = dialog.FileName;
            });
            browse.AccessibleName = label + " " + browse.Text;
            browse.TabIndex = 0;
            browse.Anchor = AnchorStyles.Right;
            var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(4, 6, 4, 6) };
            using (var icon = new Icon(typeof(MainForm), "Assets.Project.ico"))
            using (var large = new Icon(icon, 64, 64)) picture.Image = large.ToBitmap();
            picture.Disposed += (_, _) => picture.Image?.Dispose();
            row.Controls.Add(picture, 0, 0);
            row.Controls.Add(text, 1, 0);
            row.Controls.Add(browse, 2, 0);
            card.Controls.Add(row, 0, 0);
            AcceptDrop(card, field);
            AcceptDrop(field, field);
            return card;
        }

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
            if (disposing)
            {
                _running?.Cancel();
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }

        private void Message(string text, bool error = false)
        {
            _status.Text = text.Replace('\r', ' ').Replace('\n', ' ');
            _tips.SetToolTip(_status, text);
            _status.ForeColor = error && !UiTheme.UseSystemColors ? Color.Firebrick : UiTheme.MutedInk;
        }

        private void UpdateActions()
        {
            bool busy = _running != null;
            _projects.Enabled = _names.Enabled = _grid.Enabled = !busy;
            _compare.Enabled = !busy && _projectFields.All(field => field.TextLength > 0);
            _export.Enabled = !busy && _report != null;
            _cancel.Visible = busy;
        }

        private async void Run<T>(Func<CancellationToken, T> work, Action<T> completed)
        {
            if (_running != null) return;
            using var source = new CancellationTokenSource();
            _running = source;
            UpdateActions();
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
                if (!IsDisposed)
                {
                    if (_report == null) ResetResults();
                    Message(Choose("已取消。", "Canceled."));
                }
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException ||
                ex is SecurityException || ex is SerializationException || ex is XmlException || ex is FormatException ||
                ex is ArgumentException || ex is NotSupportedException || ex is CryptographicException ||
                ex is InvalidOperationException || ex is ExternalException)
            {
                if (!IsDisposed)
                {
                    if (_report == null) _empty.ShowMessage(Choose("无法对比项目", "Unable to compare projects"),
                        Choose("请检查所选文件，或重新选择项目。", "Check the selected files or choose other projects."));
                    Message(ex.Message, true);
                }
            }
            finally
            {
                _worker = null;
                _running = null;
                if (!IsDisposed) UpdateActions();
            }
        }

        private void ResetResults()
        {
            _report = null;
            _grid.ShowRows(Array.Empty<object[]>());
            ShowDetails(false);
            UpdateActions();
            bool left = _projectFields[0].TextLength > 0, right = _projectFields[1].TextLength > 0;
            string title = (left, right) switch
            {
                (true, true) => Choose("可以开始对比了", "Ready to compare"),
                (true, false) => Choose("选择右侧项目", "Choose the right project"),
                (false, true) => Choose("选择左侧项目", "Choose the left project"),
                _ => Choose("选择两个项目", "Choose two projects")
            };
            _empty.ShowMessage(title, left && right
                ? Choose("点击“开始对比”，查看项目设置、弹窗和代码的差异。", "Click Compare to review settings, popups and code.")
                : Choose("可以同时拖入两份 .ermproj 文件，对比设置、弹窗和代码。", "Drop two .ermproj files here to compare settings, popups and code."));
            Message(Choose("仅对比已保存的内容，不会修改项目文件。", "Only saved files are compared. Neither project will be modified."));
        }

        private void ShowDetails(bool visible)
        {
            _results.SuspendLayout();
            var row = _results.RowStyles[1];
            row.SizeType = visible ? SizeType.Percent : SizeType.Absolute;
            row.Height = visible ? 38 : 0;
            _empty.Visible = !visible;
            _grid.Visible = _preview.Visible = visible;
            _results.ResumeLayout(true);
            Preview();
        }

        private void Preview()
        {
            var current = _grid.Selected?[4] as ProjectComparison.Change;
            _left.Display(current?.Before, current?.BeforeIcon);
            _right.Display(current?.After, current?.AfterIcon);
        }

        private void Compare()
        {
            string lhs = _projectFields[0].Text, rhs = _projectFields[1].Text;
            bool byName = _names.Checked;
            ResetResults();
            _empty.ShowMessage(Choose("正在对比项目…", "Comparing projects…"), "");
            Run(token => new ProjectComparison(ComparisonInput.Read(lhs, token), ComparisonInput.Read(rhs, token),
                byName, token), result =>
            {
                _report = result;
                _grid.ShowRows(result.Rows.Select(r => new object[] { r.Section, r.Field, r.Before, r.After, r }).ToArray());
                _left.FileName = Path.GetFileName(lhs);
                _right.FileName = Path.GetFileName(rhs);
                ShowDetails(result.Rows.Count > 0);
                if (result.Rows.Count == 0)
                    _empty.ShowMessage(Choose("未发现差异", "No differences found"),
                        Choose("两个项目的设置、弹窗和代码一致。", "Settings, popups and code match."), true);
                string match = result.ByName ? Choose("按调用名配对", "Matched by call name") : Choose("按序号配对", "Matched by position");
                int count = result.Rows.Count;
                Message(Choose($"共 {count:N0} 项差异   ·   {match}", (count == 1 ? "1 change" : $"{count:N0} changes") + "   ·   " + match));
            });
        }

        private void Export()
        {
            using var dialog = new SaveFileDialog
            {
                FileName = "project-diff.md", Filter = "Markdown (*.md)|*.md", RestoreDirectory = true, OverwritePrompt = false,
                Title = Choose("另存为新报告", "Save a new report")
            };
            if (_report == null || dialog.ShowDialog(this) != DialogResult.OK) return;
            string destination = dialog.FileName;
            var snapshot = _report;
            Run(token =>
            {
                snapshot.WriteReport(destination, token);
                return destination;
            }, path => Message(Choose("已保存 ", "Saved ") + path));
        }
    }
}
