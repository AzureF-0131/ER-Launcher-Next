using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class ReplacementPage : UserControl
    {
        private readonly MainForm _owner;
        private readonly TextBox _find = new TextBox { Width = 170, Anchor = AnchorStyles.Left, MaxLength = 2048 };
        private readonly TextBox _replace = new TextBox { Width = 170, Anchor = AnchorStyles.Left, MaxLength = 2048 };
        private readonly CheckBox _matchCase = NewCheck(Choose("区分大小写", "Match case"));
        private readonly CheckBox[] _fields;
        private readonly Button _check;
        private readonly Button _apply;
        private readonly Label _status = Status("");
        private readonly ResultGrid _grid = new ResultGrid();
        private readonly TextBox _before = Editor(true);
        private readonly TextBox _after = Editor(true);
        private PopupReplacePlan? _plan;
        private static string Help => Choose("仅替换勾选的文本字段，跳过含 / 或 \\ 的字段。替换为空表示删除匹配文字。",
            "Literal text only. Fields containing / or \\ are skipped. Leave replacement blank to remove matches.");

        public ReplacementPage(MainForm owner)
        {
            _owner = owner;
            _find.Name = "find";
            _replace.Name = "replace";
            Dock = DockStyle.Fill;
            AutoScaleMode = AutoScaleMode.None;
            Margin = Padding.Empty;
            var options = Row(Label(Choose("字段", "Fields")));
            var available = owner.ReplaceableFields;
            _fields = Enum.GetValues(typeof(PopupReplacePlan.Field)).Cast<PopupReplacePlan.Field>().Select(field =>
            {
                var check = NewCheck(PopupReplacePlan.LabelFor(field));
                check.Tag = (int)field;
                check.Checked = check.Enabled = (available & field) != 0;
                check.CheckedChanged += (_, _) => ResetPreview();
                options.Controls.Add(check);
                return check;
            }).ToArray();
            _check = Button(Choose("预览更改", "Preview changes"), Preview);
            _check.Name = "preview";
            _apply = Button(Choose("全部替换", "Replace all"), Apply, true);
            _apply.Name = "apply";
            _grid.Configure(("#", 8), (Choose("字段", "Field"), 17), (Choose("原文", "Original"), 33),
                (Choose("替换后", "Replacement"), 33), (Choose("次数", "Hits"), 9));
            _grid.SelectionChanged += (_, _) => ShowDetail();
            var text = Columns(50, 50);
            foreach (var box in new[] { _before, _after })
            {
                box.WordWrap = true;
                box.ScrollBars = ScrollBars.Vertical;
                text.Controls.Add(box, box == _before ? 0 : 1, 0);
            }
            var layout = Panel(0, 0, 0, 60, 40, 0);
            layout.Controls.Add(Row(Label(Choose("查找", "Find")), _find, Label(Choose("替换为", "Replace with")), _replace, _matchCase), 0, 0);
            layout.Controls.Add(options, 0, 1);
            layout.Controls.Add(Status(Help), 0, 2);
            layout.Controls.Add(_grid, 0, 3);
            layout.Controls.Add(text, 0, 4);
            layout.Controls.Add(Row(_check, _apply, _status), 0, 5);
            Controls.Add(layout);
            _find.TextChanged += (_, _) => ResetPreview();
            _replace.TextChanged += (_, _) => ResetPreview();
            _matchCase.CheckedChanged += (_, _) => ResetPreview();
            ResetPreview();
        }

        private static CheckBox NewCheck(string label) => new CheckBox
        {
            AutoSize = true, Anchor = AnchorStyles.Left, Text = label, Margin = new Padding(7, 4, 7, 4)
        };

        private int Mask => _fields.Where(c => c.Checked).Sum(c => (int)c.Tag);
        private bool CanPreview => _owner.CanReplacePopupText && _find.Text.Length != 0 && Mask != 0;

        private void ResetPreview()
        {
            _plan = null;
            _grid.Hint = Choose("输入文字，选择字段后点击「预览更改」。", "Enter text, select fields and click Preview changes.");
            _grid.ShowRows(Array.Empty<object[]>());
            _before.Clear();
            _after.Clear();
            _find.Enabled = _replace.Enabled = _matchCase.Enabled = _owner.CanReplacePopupText;
            _check.Enabled = CanPreview;
            _apply.Enabled = false;
            _status.Text = Mask == 0 ? Choose("请先选择字段。", "Select fields first.") : "";
        }

        private void ShowDetail()
        {
            if (_grid.Selected?[5] is PopupReplacePlan.Change change)
            {
                _before.Text = change.Before;
                _after.Text = change.After;
            }
        }

        private void Preview()
        {
            ResetPreview();
            if (!CanPreview) return;
            try
            {
                _plan = _owner.PreparePopupReplacement(_find.Text, _replace.Text, _matchCase.Checked, Mask);
                if (_plan == null) return;
                _grid.ShowRows(_plan.Changes.Select(e => new object[] { e.Index + 1, PopupReplacePlan.LabelFor(e.Target),
                    e.Before, e.After, e.Occurrences, e }).ToArray());
                ShowDetail();
                _apply.Enabled = _plan.Count != 0;
                _status.Text = Choose($"{_plan.Count} 个弹窗 · {_plan.Changes.Count} 个字段 · {_plan.Occurrences} 处改动",
                    $"{_plan.Count} popups · {_plan.Changes.Count} fields · {_plan.Occurrences} changes");
                if (_plan.SkippedPaths > 0) _status.Text += Choose($" · 跳过 {_plan.SkippedPaths} 个可能含路径的字段", $" · {_plan.SkippedPaths} potential paths skipped");
                _grid.Hint = Choose("没有需要替换的内容。", "No changes to make.");
            }
            catch (InvalidDataException error) { _status.Text = error.Message; }
        }

        private void Apply()
        {
            var plan = _plan;
            if (plan == null || plan.Count == 0) return;
            string question = Choose($"确认修改 {plan.Count} 个弹窗中的 {plan.Occurrences} 处文字吗？可一次撤销。",
                $"Apply {plan.Occurrences} text changes across {plan.Count} popups? You can undo this in one step.");
            if (MessageBox.Show(this, question, _apply.Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            bool applied = ReferenceEquals(plan, _plan) && _owner.ApplyPopupReplacement(plan);
            ResetPreview();
            _status.Text = applied ? Choose("已替换。可在主窗口撤销。", "Changes applied. Undo in the main window.") :
                Choose("项目已变更，未替换。请重新预览。", "Project changed. Nothing replaced. Preview again.");
        }
    }
}
