using System;
using System.Drawing;
using System.IO;
using System.Security;
using System.Text;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        internal CppFlowPage? SourceFlowPage => _projectMode == ProjectMode.CppFlow &&
            !_restoringProject && !_flowPage.IsCompiling && !Disposing && !IsDisposed ? _flowPage : null;
    }

    internal sealed class LongSourcePage : UserControl, IToolCloseGuard
    {
        private readonly MainForm _owner;
        private readonly Label _feedback = Status("");
        private readonly Button _apply;
        private string? _projectCode;
        private bool _projectCopy;
        private readonly SourceEditor _code = new SourceEditor();
        private readonly TextBox _query = Field("query", Choose("查找", "Find"), 202);
        private readonly TextBox _replacement = Field("replacement", Choose("替换为", "Replace with"), 202);
        private readonly TextBox _line = Field("line", Choose("行号", "Line number"), 65);
        private readonly CheckBox _case = Check("case", Choose("区分大小写", "Match case"));
        private readonly CheckBox _word = Check("word", Choose("全词", "Whole word"));
        private readonly Label _position = Status("");
        private readonly Label _fileName = Status("");
        private readonly ToolTip _tips = new ToolTip();
        private readonly ComboBox _encoding = new ComboBox
        {
            Name = "encoding", DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left,
            AccessibleName = Choose("无 BOM 时的打开编码", "Open encoding for files without BOM"), Width = 108
        };
        private readonly Button _undo, _redo, _save, _project, _copy, _open, _new, _saveAs;
        private readonly Button _next, _previous, _replace, _replaceAll, _go;
        private SourceDocument _file = SourceDocument.Empty();
        private bool _dirty;
        private bool LinkedFile => _file.FilePath is string path && _owner.SourceFlowPage?.IsLinkedSource(path) == true;
        private bool ApplyOnSave => _projectCopy || LinkedFile;
        private string Help => Choose("Ctrl+F 查找 · F3 下一处 · Ctrl+H 替换 · Ctrl+G 跳行 · Ctrl+S ",
            "Ctrl+F Find · F3 Next · Ctrl+H Replace · Ctrl+G Go to line · Ctrl+S ") +
            (ApplyOnSave ? Choose("应用到项目", "Apply to project") : Choose("保存文件", "Save file"));

        private static string ConfirmApply => Choose(
            "用编辑器中的代码替换当前项目的流程代码？\n\n这会清除预览框的撤销记录。磁盘文件保持不变，请回到主窗口保存项目。",
            "Replace the project's flow code with this text?\n\nThis clears the preview's undo history. Files on disk stay unchanged. Save the project in the main window.");

        private void Tell(string message, bool error = false)
        {
            _feedback.ForeColor = error && !UiTheme.UseSystemColors ? Color.Firebrick : UiTheme.MutedInk;
            _feedback.Text = message;
        }

        private static bool Handled(Exception error) =>
            error is IOException or InvalidDataException or FormatException or ArgumentException or UnauthorizedAccessException or
            SecurityException or NotSupportedException;

        private Button Command(string name, string title, Action action, bool primary = false)
        {
            var button = Button(title, () =>
            {
                try { action(); }
                catch (Exception error) when (Handled(error)) { Tell(error.Message, true); }
            }, primary);
            button.Name = name;
            return button;
        }

        private static string? OpenPath(IWin32Window owner, string filter)
        {
            using var picker = new OpenFileDialog { Filter = filter, RestoreDirectory = true };
            return picker.ShowDialog(owner) == DialogResult.OK ? picker.FileName : null;
        }

        private static string? NewPath(IWin32Window owner, string fileName, string filter, string? folder = null)
        {
            using var picker = new SaveFileDialog
            {
                Title = Choose("另存为新文件", "Save as a new file"),
                Filter = filter, FileName = fileName, DefaultExt = Path.GetExtension(fileName).TrimStart('.'),
                InitialDirectory = folder ?? "", RestoreDirectory = true, OverwritePrompt = false
            };
            if (picker.ShowDialog(owner) != DialogResult.OK) return null;
            if (File.Exists(picker.FileName))
                throw new IOException(Choose("此文件已存在，请选择新名称。", "That file exists. Choose a new name."));
            return picker.FileName;
        }

        private static TextBox Field(string name, string title, int width) => new TextBox
        {
            Name = name, Width = width, BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Left, AccessibleName = title, MaxLength = 1024
        };

        private static CheckBox Check(string name, string title) => new CheckBox
        {
            Name = name, Text = title, AutoSize = true, Anchor = AnchorStyles.Left
        };

        public LongSourcePage(MainForm owner)
        {
            _owner = owner;
            AutoScaleMode = AutoScaleMode.None;
            Dock = DockStyle.Fill;
            _feedback.Name = "status";
            SizeChanged += (_, _) => _feedback.MaximumSize = new Size(Math.Max(200, Width - 20), 0);
            ToolDrop.Attach(this, paths => OpenSource(paths[0]));
            var page = Panel(0, 0, 0, 100, 0, 0, 0);
            _new = Command("new", Choose("新建", "New"), () => Detached(""));
            _encoding.Items.AddRange(new object[] { "UTF-8", "GB18030" });
            _encoding.SelectedIndex = 0;
            _tips.SetToolTip(_encoding, Choose("仅影响下次打开。带 BOM 的 UTF-8 或 UTF-16 会自动识别。",
                "Next open only. A UTF-8 or UTF-16 BOM overrides this selection."));
            _open = Command("open", Choose("打开…", "Open…"), Open);
            _project = Command("project", Choose("取项目副本", "Copy project code"), CopyProject);
            _save = Command("save", Choose("保存文件", "Save file"), () => Save(this, false));
            _apply = Command("apply", Choose("应用到项目", "Apply to project"), () =>
            {
                if (MessageBox.Show(this, ConfirmApply, Choose("应用到项目", "Apply to project"), MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK) ApplyToProject();
            }, true);
            _saveAs = Command("saveAs", Choose("另存为…", "Save as…"), () => Save(this, true));
            page.Controls.Add(Row(_new, Label(Choose("打开编码", "Open as")), _encoding, _open, _project, _apply, _save, _saveAs,
                Command("sample", Choose("示例", "Sample"), () => Detached(Sample()))), 0, 0);

            _undo = Command("undo", Choose("撤销", "Undo"), () => { _code.Undo(); RefreshInfo(); _code.Focus(); });
            _redo = Command("redo", Choose("重做", "Redo"), () => { _code.Redo(); RefreshInfo(); _code.Focus(); });
            _copy = Command("copy", Choose("复制", "Copy"), () =>
            {
                bool selection = _code.SelectionLength > 0;
                if (Copy((selection ? _code.SelectedText : _code.Text).Replace("\n", "\r\n")))
                    Tell(selection ? Choose("已复制选区。", "Selection copied.") : Choose("已复制全部代码。", "All code copied."));
            });
            _tips.SetToolTip(_copy, Choose("有选区时复制选区，否则复制全部。", "Copy the selection or the entire document."));
            _line.MaxLength = 6;
            _go = Command("go", Choose("跳转", "Go"), Jump);
            _position.Name = "position";
            page.Controls.Add(Row(_undo, _redo, _copy, Label(Choose("行", "Line")), _line, _go, _position), 0, 1);
            _fileName.Name = "fileName";
            page.Controls.Add(_fileName, 0, 2);
            var surface = new Panel
            {
                Dock = DockStyle.Fill, BackColor = _code.BackColor, Padding = new Padding(0, 3, 0, 3),
                BorderStyle = BorderStyle.FixedSingle
            };
            surface.Controls.Add(_code);
            surface.Controls.Add(new SourceGutter(_code));
            page.Controls.Add(surface, 0, 3);

            _next = Command("next", Choose("下一处", "Next"), () => FindOccurrence(false));
            _previous = Command("previous", Choose("上一处", "Previous"), () => FindOccurrence(true));
            _replace = Command("replace", Choose("替换", "Replace"), ReplaceOne);
            _replaceAll = Command("replaceAll", Choose("全部替换", "Replace all"), ReplaceEvery);
            page.Controls.Add(Row(Label(Choose("查找", "Find")), _query, _previous, _next, _case, _word), 0, 4);
            page.Controls.Add(Row(Label(Choose("替换", "With")), _replacement, _replace, _replaceAll), 0, 5);
            page.Controls.Add(_feedback, 0, 6);
            Controls.Add(page);

            _code.Shortcut = HandleShortcut;
            _code.Error += message => Tell(message, true);
            _code.SelectionChanged += (_, _) => CursorMoved();
            _code.TextChanged += (_, _) => { RefreshInfo(); Tell(Help); };
            _code.HandleCreated += (_, _) => RefreshInfo();
            _encoding.SelectedIndexChanged += (_, _) => Tell(Choose("仅影响下次打开无 BOM 的文件。",
                "Applies only to the next file opened without a BOM."));
            _line.TextChanged += (_, _) => _go.Enabled = _line.TextLength > 0;
            _query.TextChanged += (_, _) => SearchActions();
            VisibleChanged += (_, _) => Availability();
            Enter += (_, _) => Availability();
            _go.Enabled = false;
            RefreshInfo();
            Tell(Help);
            if (owner.SourceFlowPage is CppFlowPage flow)
            {
                try
                {
                    ShowDocument(SourceDocument.Empty(), flow.FullProjectCode, projectCopy: true);
                }
                catch (Exception error) when (Handled(error))
                {
                    Tell(Choose("无法加载项目副本。", "Could not load the project copy. ") + error.Message, true);
                }
            }
        }

        private void Availability()
        {
            bool available = _owner.SourceFlowPage != null && _projectCode != null;
            _project.Enabled = available;
            _apply.Visible = _projectCode != null;
            _apply.Enabled = available && _code.CurrentText != _projectCode;
        }

        private void SearchActions()
        {
            _previous.Enabled = _next.Enabled = _replace.Enabled = _replaceAll.Enabled =
                _query.TextLength > 0 && _code.TextLength > 0;
        }

        private void CursorMoved()
        {
            if (!_code.IsHandleCreated) return;
            int offset = _code.SelectionStart;
            int line = _code.LineFromOffset(offset);
            int column = offset - _code.LineOffset(line);
            _position.Text = Choose("第 " + (line + 1) + " 行，第 " + (column + 1) + " 列",
                "Ln " + (line + 1) + ", Col " + (column + 1)) + " · " + _code.TextLength.ToString("N0") + " / 524,288";
            _undo.Enabled = _code.CanUndo;
            _redo.Enabled = _code.CanRedo;
        }

        private void RefreshInfo()
        {
            _dirty = (_projectCopy ? _projectCode : _file.Content) != _code.CurrentText;
            _save.Visible = !ApplyOnSave;
            _save.Enabled = _dirty || _file.FilePath == null;
            _copy.Enabled = _code.TextLength > 0;
            string title = _projectCopy ? Choose("项目副本 · 应用后请在主窗口保存项目", "Project copy · Save the project in the main window after applying")
                : _file.FilePath == null ? Choose("未命名", "Untitled") : Path.GetFileName(_file.FilePath);
            string name = title.Length <= 42 ? title : title.Substring(0, 39) + "…";
            _fileName.Text = (_dirty ? "* " : "") + (_projectCopy ? title : name + " · " + _file.Format);
            _tips.SetToolTip(_fileName, _file.FilePath ?? title);
            Availability();
            SearchActions();
            CursorMoved();
        }

        private void ShowDocument(SourceDocument file, string text, bool projectCopy = false)
        {
            text = CppFlowProject.NormalizeCode(text);
            SourceDocument.Validate(text);
            string old = _code.Text;
            _code.Text = text;
            if (_code.Text != text)
            {
                _code.Text = old;
                throw new FormatException(Choose("编辑器无法完整显示此文件。", "The editor cannot display this file without changes."));
            }
            _file = file;
            _projectCopy = projectCopy;
            if (projectCopy) _projectCode = text;
            _code.Select(0, 0);
            _code.ScrollToCaret();
            _code.ClearUndo();
            RefreshInfo();
            Tell(Help);
            _code.Focus();
        }

        private void Open()
        {
            string? path = OpenPath(this, SourceDocument.Filter);
            if (path != null) OpenSource(path);
        }

        private void OpenSource(string path)
        {
            if (!ConfirmClose(this)) return;
            var file = SourceDocument.Load(path, _encoding.SelectedIndex == 1);
            ShowDocument(file, file.Content);
        }

        private void Detached(string text)
        {
            SourceDocument.Validate(text);
            if (ConfirmClose(this)) ShowDocument(SourceDocument.Empty(), text);
        }

        private void CopyProject()
        {
            if (!ConfirmClose(this) || _owner.SourceFlowPage is not CppFlowPage flow) return;
            ShowDocument(SourceDocument.Empty(), flow.FullProjectCode, projectCopy: true);
        }

        private void ApplyToProject()
        {
            if (_owner.SourceFlowPage is not CppFlowPage flow || _projectCode == null)
                throw new IOException(Choose("当前项目不可用。", "The current project is unavailable."));
            // The editor owns a copy. Keep active package files and the disk baseline on the flow page.
            flow.ApplyFullProjectCode(_projectCode, _code.CurrentText);
            _projectCode = flow.FullProjectCode;
            if (_file.FilePath == null || LinkedFile) _projectCopy = true;
            RefreshInfo();
            Tell(UiStrings.SourceApplied);
        }

        private bool Save(IWin32Window owner, bool create)
        {
            try
            {
                if (create || _file.FilePath == null)
                {
                    string name = _file.FilePath == null ? "flow.cpp" : Path.GetFileNameWithoutExtension(_file.FilePath)
                        + "-copy" + Path.GetExtension(_file.FilePath);
                    string? path = NewPath(owner, name, SourceDocument.Filter,
                        _file.FilePath == null ? null : Path.GetDirectoryName(_file.FilePath));
                    if (path == null) return false;
                    _file = _file.SaveAs(path, _code.Text);
                }
                else if (LinkedFile)
                    throw new IOException(Choose("这是当前项目关联的源码。请应用到项目或另存为新文件。",
                        "This file is linked to the project. Apply to project or save as a new file."));
                else _file = _file.Save(_code.Text);
                _projectCopy = false;
                RefreshInfo();
                Tell(Choose("已保存。", "Saved."));
                return true;
            }
            catch (Exception error) when (Handled(error)) { Tell(error.Message, true); return false; }
        }

        public bool ConfirmClose(IWin32Window owner)
        {
            if (!_dirty) return true;
            if (ApplyOnSave)
            {
                var choice = MessageBox.Show(owner, ConfirmApply, Choose("未应用的代码", "Unapplied code"),
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
                if (choice != DialogResult.Yes) return choice == DialogResult.No;
                try { ApplyToProject(); return true; }
                catch (Exception error) when (Handled(error)) { Tell(error.Message, true); return false; }
            }
            var answer = MessageBox.Show(owner, Choose("将修改保存到源码文件吗？", "Save changes to the source file?"),
                _file.FilePath ?? Choose("未命名源码", "Untitled source"), MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
            return answer == DialogResult.No || (answer == DialogResult.Yes && Save(owner, false));
        }

        private void SelectRange(int offset, int count)
        {
            _code.Select(offset, count);
            _code.Focus();
            _code.ScrollToCaret();
            CursorMoved();
        }

        private void Jump()
        {
            int total = _code.LineCount;
            if (!int.TryParse(_line.Text, out int row) || row < 1 || row > total)
            {
                Tell(Choose("请输入行号，范围为 1 至 ", "Enter a line number from 1 to ") + total, true);
                return;
            }
            SelectRange(_code.LineOffset(row - 1), 0);
            Tell(Help);
        }

        private SourceSearch Search() => new SourceSearch(_query.Text, _case.Checked, _word.Checked);

        private void FindOccurrence(bool reverse)
        {
            int match = Search().Find(_code.Text, _code.SelectionStart, _code.SelectionLength, reverse);
            if (match < 0) { Tell(Choose("未找到匹配文本。", "No matches.")); return; }
            SelectRange(match, _query.TextLength);
            Tell(Help);
        }

        private void ReplaceOne()
        {
            var search = Search();
            string text = _code.Text;
            int offset = _code.SelectionStart;
            if (!search.Matches(text, offset, _code.SelectionLength))
            {
                FindOccurrence(false);
                return;
            }
            _code.ReplaceSelection(_replacement.Text);
            FindOccurrence(false);
            Tell(Choose("已替换 1 处。", "Replaced one occurrence."));
        }

        private void ReplaceEvery()
        {
            string text = _code.Text;
            string output = Search().ReplaceAll(text, _replacement.Text, out int count);
            if (text != output)
            {
                int cursor = _code.SelectionStart;
                _code.SelectAll();
                _code.ReplaceSelection(output);
                SelectRange(Math.Min(cursor, output.Length), 0);
            }
            Tell(Choose("替换了 " + count + " 处。", "Replaced " + count + " occurrences."));
        }

        private bool HandleShortcut(Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.F:
                case Keys.Control | Keys.H:
                    if (_code.Focused && _code.SelectionLength > 0 && _code.SelectionLength <= _query.MaxLength &&
                        !_code.SelectedText.Contains("\n")) _query.Text = _code.SelectedText;
                    TextBox box = keys == (Keys.Control | Keys.H) && _query.TextLength > 0 ? _replacement : _query;
                    box.Focus(); box.SelectAll(); return true;
                case Keys.Control | Keys.G: _line.Focus(); _line.SelectAll(); return true;
                case Keys.Control | Keys.N: _new.PerformClick(); return true;
                case Keys.Control | Keys.O: _open.PerformClick(); return true;
                case Keys.Control | Keys.S: (ApplyOnSave ? _apply : _save).PerformClick(); return true;
                case Keys.Control | Keys.Shift | Keys.S: _saveAs.PerformClick(); return true;
                case Keys.F3: _next.PerformClick(); return true;
                case Keys.Shift | Keys.F3: _previous.PerformClick(); return true;
                case Keys.Enter when _query.Focused: _next.PerformClick(); return true;
                case Keys.Enter when _replacement.Focused: _replace.PerformClick(); return true;
                case Keys.Enter when _line.Focused: _go.PerformClick(); return true;
                case Keys.Escape when !_code.Focused: _code.Focus(); return true;
                default: return false;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys) =>
            HandleShortcut(keys) || base.ProcessCmdKey(ref msg, keys);

        private static string Sample()
        {
            var result = new StringBuilder("#include \"PopupFlow.h\"\n\nvoid RunFlow() {\n");
            result.AppendLine("    show(\"popup1\");");
            for (int step = 2; step <= 220; step++)
                result.Append("    // show(\"popup").Append(step).Append("\");\n");
            return result.Append("}\n").ToString();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
