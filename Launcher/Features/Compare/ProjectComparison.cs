using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class ProjectComparison
    {
        internal sealed class Change
        {
            public string Section = "";
            public string Field = "";
            public string Before = "";
            public string After = "";
            // Keep image payloads separate from all display and export columns.
            public string? BeforeIcon;
            public string? AfterIcon;
        }

        public List<Change> Rows { get; } = new List<Change>();
        public bool ByName { get; }
        private readonly string _left;
        private readonly string _right;
        private readonly CancellationToken _token;

        private static bool UniqueNames(List<PopupDefinition> popups)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            return popups.All(p => !string.IsNullOrWhiteSpace(p.CallName) && names.Add(p.CallName));
        }

        public ProjectComparison(ComparisonInput left, ComparisonInput right, bool preferNames, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            _token = token;
            _left = left.FileName;
            _right = right.FileName;
            LauncherProject a = left.Project, b = right.Project;
            ByName = preferNames && UniqueNames(a.Popups) && UniqueNames(b.Popups);
            string general = Choose("项目", "Project");
            string Mode(LauncherProject project) => project.Mode == ProjectMode.Sequential ?
                UiStrings.SequentialMode : UiStrings.CppFlowMode;
            Add(general, Choose("格式版本", "Format version"), a.Version, b.Version);
            Add(general, Choose("模式", "Mode"), Mode(a), Mode(b));
            Add(general, Choose("弹窗数量", "Popups"), a.Popups.Count, b.Popups.Count);
            Add(general, Choose("日志目录", "Log folder"), a.LogFolder, b.LogFolder);
            Add(general, Choose("在执行目录写日志", "Log beside EXE"), a.UseRuntimeFolder, b.UseRuntimeFolder);
            Icon(general, UiStrings.ExecutableIcon, a.ExecutableIcon, b.ExecutableIcon);
            if (ByName)
            {
                var indices = b.Popups.Select((p, i) => (p.CallName, i))
                    .ToDictionary(p => p.CallName, p => p.i, StringComparer.Ordinal);
                var used = new HashSet<int>();
                for (int i = 0; i < a.Popups.Count; i++)
                {
                    var popup = a.Popups[i];
                    if (!indices.TryGetValue(popup.CallName, out int j)) ComparePopup(popup, i, null, -1);
                    else
                    {
                        ComparePopup(popup, i, b.Popups[j], j);
                        used.Add(j);
                    }
                }
                for (int j = 0; j < b.Popups.Count; j++)
                    if (!used.Contains(j)) ComparePopup(null, -1, b.Popups[j], j);
            }
            else
            {
                for (int i = 0; i < Math.Max(a.Popups.Count, b.Popups.Count); i++)
                    ComparePopup(a.Popups.ElementAtOrDefault(i), i, b.Popups.ElementAtOrDefault(i), i);
            }
            CompareCode(a.FlowCode, b.FlowCode);
            foreach (string extension in left.DesignHashes.Keys.Union(right.DesignHashes.Keys))
            {
                bool from = left.DesignHashes.TryGetValue(extension, out string lhs);
                bool to = right.DesignHashes.TryGetValue(extension, out string rhs);
                if (lhs == rhs) continue;
                Add(Choose("设计稿", "Design"), extension, from ? Path.ChangeExtension(_left, extension) : null,
                    !to ? null : Path.ChangeExtension(_right, extension) + (from ? Choose("（已更改）", " (changed)") : ""));
            }
            var before = left.SourceHashes;
            var after = right.SourceHashes;
            foreach (string path in before.Keys.Union(after.Keys, StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal))
            {
                bool from = before.TryGetValue(path, out string lhs), to = after.TryGetValue(path, out string rhs);
                if (from && to && lhs == rhs) continue;
                Add(Choose("源码包", "Source package"), path, from ? Choose("原文件", "Original") : "—",
                    !to ? "—" : from ? Choose("文件已变化", "Changed") : Choose("新增", "Added"));
            }
        }

        private static string Display(object? value) => value switch
        {
            bool flag => flag ? Choose("是", "Yes") : Choose("否", "No"),
            null => "—",
            string text when text.Length == 0 => Choose("（空）", "(empty)"),
            _ => value.ToString() ?? ""
        };

        private void Add(string section, string field, object? before, object? after, bool force = false)
        {
            _token.ThrowIfCancellationRequested();
            if (!force && Equals(before, after)) return;
            if (Rows.Count >= 25000)
                throw new InvalidOperationException(Choose("差异超过 25,000 项，无法完整展示。", "More than 25,000 changes. Report too large."));
            Rows.Add(new Change { Section = section, Field = field, Before = Display(before), After = Display(after) });
        }

        private void Icon(string section, string field, string? before, string? after)
        {
            if (before == after) return;
            Add(section, field, before == null ? null : Choose("原图标", "Original icon"),
                after == null ? null : Choose("新图标", "New icon"));
            Rows[Rows.Count - 1].BeforeIcon = before;
            Rows[Rows.Count - 1].AfterIcon = after;
        }

        private void ComparePopup(PopupDefinition? a, int i, PopupDefinition? b, int j)
        {
            var popup = a ?? b!;
            string key = ByName ? popup.CallName : "#" + (i + 1);
            if (a == null || b == null)
            {
                Add(key, a == null ? Choose("新增弹窗", "Added popup") : Choose("移除弹窗", "Removed popup"),
                    a?.GetDisplayText(), b?.GetDisplayText());
                Icon(key, UiStrings.CustomPopupIcon, a?.CustomIcon, b?.CustomIcon);
                return;
            }
            Add(key, Choose("位置", "Position"), i + 1, j + 1);
            Add(key, UiStrings.CallName, a.CallName, b.CallName);
            Add(key, Choose("弹窗类型", "Popup type"), a.Function, b.Function);
            Add(key, UiStrings.Title, a.Title, b.Title);
            Add(key, UiStrings.Message, a.Text, b.Text);
            Add(key, UiStrings.Icon, a.Icon, b.Icon);
            Icon(key, UiStrings.CustomPopupIcon, a.CustomIcon, b.CustomIcon);
            Add(key, UiStrings.Buttons, a.Buttons, b.Buttons);
            Add(key, UiStrings.HideCloseButton, a.HideCloseButton, b.HideCloseButton);
            Add(key, UiStrings.Repeats, a.RepeatCount, b.RepeatCount);
            Add(key, Choose("无限循环", "Infinite loop"), a.Infinite, b.Infinite);
            Add(key, Choose("程序名", "Program"), a.ErrorProgram, b.ErrorProgram);
            Add(key, Choose("缺失模块", "Missing module"), a.MissingDll, b.MissingDll);
            Add(key, Choose("错误名称", "Error name"), a.ErrorName, b.ErrorName);
            Add(key, UiStrings.ErrorCode, a.ErrorCode, b.ErrorCode);
            Add(key, UiStrings.Address, a.Address, b.Address);
            Add(key, Choose("操作", "Operation"), a.Operate, b.Operate);
            Add(key, Choose("内存地址", "Memory address"), a.MemoryAddress, b.MemoryAddress);
            Add(key, Choose("内存操作", "Memory operation"), a.CannotBe, b.CannotBe);
        }

        private void CompareCode(string? before, string? after)
        {
            if (before == after) return;
            if (before == null || after == null)
                Add("flow.cpp", Choose("包含源码", "Has source"), before != null, after != null);
            string[]? Lines(string? code)
            {
                if (string.IsNullOrEmpty(code)) return Array.Empty<string>();
                if (code!.Length > 262144) return null;
                string[] lines = CppFlowProject.NormalizeCode(code).Split('\n');
                return lines.Length > 2000 ? null : lines;
            }
            var left = Lines(before);
            var right = Lines(after);
            if (left == null || right == null)
            {
                Add("flow.cpp", Choose("大文件已更改（字符数）", "Large file changed (characters)"),
                    before?.Length, after?.Length, force: true);
                return;
            }

            // Longest common subsequence on interned lines. At most 2001 x 2001 ushort cells.
            var symbols = new Dictionary<string, int>(StringComparer.Ordinal);
            int Id(string line)
            {
                if (!symbols.TryGetValue(line, out int id)) symbols.Add(line, id = symbols.Count);
                return id;
            }
            int[] a = left.Select(Id).ToArray();
            int[] b = right.Select(Id).ToArray();
            int width = b.Length + 1;
            var table = new ushort[(a.Length + 1) * width];
            for (int i = a.Length - 1; i >= 0; i--)
            {
                _token.ThrowIfCancellationRequested();
                for (int j = b.Length - 1; j >= 0; j--)
                {
                    int cell = i * width + j;
                    table[cell] = a[i] == b[j] ? (ushort)(1 + table[cell + width + 1])
                        : Math.Max(table[cell + 1], table[cell + width]);
                }
            }
            int x = 0, y = 0;
            while (x < a.Length || y < b.Length)
            {
                if (x < a.Length && y < b.Length && a[x] == b[y]) { x++; y++; continue; }
                int startX = x, startY = y;
                while ((x < a.Length || y < b.Length) && (x >= a.Length || y >= b.Length || a[x] != b[y]))
                {
                    int cell = x * width + y;
                    if (y == b.Length || (x < a.Length && table[cell + width] >= table[cell + 1])) x++;
                    else y++;
                }
                while (startX < x || startY < y)
                {
                    string lhs = startX < x ? (startX + 1).ToString() : "—";
                    string rhs = startY < y ? (startY + 1).ToString() : "—";
                    Add("flow.cpp", $"{lhs} → {rhs}",
                        startX < x ? left[startX++] : null, startY < y ? right[startY++] : null);
                }
            }
        }

        private static string Cell(string text) => WebUtility.HtmlEncode(text).Replace("\\", "\\\\")
            .Replace("|", "\\|").Replace("[", "\\[").Replace("]", "\\]").Replace("&#39;", "'")
            .Replace("*", "\\*").Replace("_", "\\_").Replace(((char)96).ToString(), "&#96;")
            .Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "<br>");

        public string Report() => Report(CancellationToken.None);

        public void WriteReport(string destination, CancellationToken token)
        {
            string content = Report(token);
            ToolFile.Write(destination, ".md", false, stream =>
            {
                byte[] data = new UTF8Encoding(false, true).GetBytes(content);
                stream.Write(data, 0, data.Length);
                token.ThrowIfCancellationRequested();
            });
        }

        private string Report(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var result = new StringBuilder();
            void CheckSize(long characters)
            {
                if (characters > 4194304)
                    throw new InvalidOperationException(Choose("报告太大，无法导出。请在对比表中查看变化。", "Report too large to export. Inspect changes in the table."));
            }
            result.Append("# ").AppendLine(Choose("项目对比", "Project comparison")).AppendLine()
                .Append(Cell(_left)).Append(" → ").AppendLine(Cell(_right)).AppendLine()
                .AppendLine(ByName ? Choose("按调用名匹配弹窗", "Matched by call name") : Choose("按序号匹配弹窗", "Matched by position"))
                .AppendLine().AppendLine(Choose("| 项目 | 字段 | 左侧 | 右侧 |", "| Item | Field | Left | Right |"))
                .AppendLine("| --- | --- | --- | --- |");
            foreach (Change row in Rows)
            {
                token.ThrowIfCancellationRequested();
                CheckSize((long)result.Length + row.Section.Length + row.Field.Length + row.Before.Length + row.After.Length);
                result.Append("| ").Append(Cell(row.Section)).Append(" | ").Append(Cell(row.Field))
                    .Append(" | ").Append(Cell(row.Before)).Append(" | ").Append(Cell(row.After)).AppendLine(" |");
                CheckSize(result.Length);
            }
            return result.ToString();
        }
    }
}
