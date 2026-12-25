using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class PlaybackEvent
    {
        public string Popup { get; }
        public string Function { get; }
        public string Repeat { get; }
        public string Outcome { get; }
        public string Details { get; }
        public bool Failed { get; }

        private PlaybackEvent(string popup, string function, string repeat, string outcome, string details, bool failed)
        {
            Popup = popup;
            Function = function;
            Repeat = repeat;
            Outcome = outcome;
            Details = details;
            Failed = failed;
        }

        private static readonly Regex Header = new Regex(@"^--- Popup (\d+/\d+) ---\nFunction: ([A-Za-z]+)\n", RegexOptions.Multiline);
        private static readonly Regex Result = new Regex(@"^Repeat: (\d+/\d+)\n(User Choice|Error): ", RegexOptions.Multiline);

        internal static List<PlaybackEvent> Parse(string data)
        {
            string text = CppFlowProject.NormalizeCode(data);
            var events = new List<PlaybackEvent>();
            for (var header = Header.Match(text); header.Success;)
            {
                if (events.Count >= 20000) throw new InvalidDataException(Choose("最多分析 20000 条记录。", "Limit the log to 20,000 entries."));
                var next = header.NextMatch();
                string block = text.Substring(header.Index, (next.Success ? next.Index : text.Length) - header.Index).TrimEnd();
                // A multiline message may itself contain lines resembling the result fields.
                Match? last = null;
                for (Match m = Result.Match(block); m.Success; m = m.NextMatch()) last = m;
                bool failed = last == null || last.Groups[2].Value == "Error";
                string outcome = last == null ? Choose("记录不完整", "Incomplete entry") :
                    block.Substring(last.Index + last.Length).Split('\n')[0];
                events.Add(new PlaybackEvent(header.Groups[1].Value, header.Groups[2].Value,
                    last?.Groups[1].Value ?? "—", outcome, block.Replace("\n", "\r\n"), failed));
                header = next;
            }
            return events;
        }

        internal static string Csv(IEnumerable<PlaybackEvent> events)
        {
            string Field(string value)
            {
                string trimmed = value.TrimStart();
                if ((trimmed.Length > 0 && "=+-@＝＋－＠".IndexOf(trimmed[0]) >= 0 && !int.TryParse(value, out _)) ||
                    (value.Length > 0 && value[0] is '\t' or '\r' or '\n')) value = "'" + value;
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            var csv = new StringBuilder("Popup,Function,Repeat,Type,Result\r\n");
            foreach (var e in events)
                csv.AppendLine(string.Join(",", Field(e.Popup), Field(e.Function), Field(e.Repeat),
                    e.Failed ? "Error" : "User Choice", Field(e.Outcome)));
            return csv.ToString();
        }
    }

    internal static class PlaybackLog
    {
        public static Control Create(string? initialFolder)
        {
            var page = Panel(0, 55, 0, 45);
            var filter = new TextBox { Name = "filter", Width = 188 };
            var errors = new CheckBox { Name = "errors", Text = Choose("仅失败", "Errors only"), AutoSize = true, Margin = new Padding(6, 8, 6, 4) };
            var notice = Status("");
            string fileName = "";
            var detail = Editor(true);
            var grid = new ResultGrid { Name = "entries" };
            grid.Configure((Choose("编号", "Popup"), 12), (Choose("类型", "Function"), 25), (Choose("次数", "Repeat"), 12),
                (Choose("结果", "Outcome"), 15), (Choose("按钮值或错误", "Button code or error"), 36));
            var entries = new List<PlaybackEvent>();
            var shown = new List<PlaybackEvent>();
            void ShowDetails() => detail.Text = (grid.Selected?[5] as PlaybackEvent)?.Details ?? "";
            grid.SelectionChanged += (_, _) => ShowDetails();
            var export = Button(Choose("导出筛选结果…", "Export results…"), () =>
            {
                using var save = new SaveFileDialog { FileName = "Playback.csv", Filter = "CSV (*.csv)|*.csv", RestoreDirectory = true };
                if (save.ShowDialog(page) == DialogResult.OK)
                    ToolFile.Try(page, () => ToolFile.SaveText(save.FileName, ".csv", "\uFEFF" + PlaybackEvent.Csv(shown)));
            });
            var timer = new Timer { Interval = 200 };
            void Filter()
            {
                timer.Stop();
                string query = filter.Text;
                shown = entries.Where(e => (!errors.Checked || e.Failed) &&
                    e.Details.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                grid.Hint = entries.Count == 0 ? Choose("打开日志文件，或拖到这里。", "Open or drop a playback log here.") :
                    Choose("未找到匹配的记录。", "No matching entries.");
                grid.ShowRows(shown.Select(e => new object[] { e.Popup, e.Function, e.Repeat,
                    e.Failed ? Choose("失败", "Error") : Choose("选择", "Choice"), e.Outcome, e }).ToArray());
                ShowDetails();
                export.Enabled = shown.Count > 0;
                int failed = shown.Count(x => x.Failed);
                notice.Text = entries.Count == 0 ? Choose("打开顺序播放器生成的 ErrorReport-*.log，最多 8 MiB。",
                    "Open an ErrorReport-*.log from a sequential player, up to 8 MiB.") :
                    fileName + "  ·  " + Choose($"共 {entries.Count} 条，显示 {shown.Count} 条，其中 {failed} 条失败。选择一行查看详情。",
                        $"Showing {shown.Count} of {entries.Count} entries, including {failed} errors. Select a row for details.");
            }
            void Read()
            {
                using var open = new OpenFileDialog { Filter = "ErrorReport (*.log)|*.log|*.txt|*.txt", RestoreDirectory = true };
                if (Directory.Exists(initialFolder)) open.InitialDirectory = initialFolder;
                if (open.ShowDialog(page) != DialogResult.OK) return;
                ToolFile.Try(page, () => LoadLog(open.FileName));
            }
            ToolDrop.Attach(page, paths => LoadLog(paths[0]));
            void LoadLog(string path)
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > 8 * 1024 * 1024) throw new InvalidDataException(Choose("日志超过 8 MiB。", "The log exceeds 8 MiB."));
                using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
                var result = PlaybackEvent.Parse(reader.ReadToEnd());
                if (result.Count == 0) throw new InvalidDataException(Choose("没有找到播放记录。", "No playback entries found."));
                entries = result;
                fileName = Path.GetFileName(path);
                if (fileName.Length > 40) fileName = fileName.Substring(0, 37) + "…";
                filter.Clear();
                errors.Checked = false;
                Filter();
            }
            page.Disposed += (_, _) => timer.Dispose();
            timer.Tick += (_, _) => { timer.Stop(); Filter(); };
            filter.TextChanged += (_, _) => { export.Enabled = false; timer.Stop(); timer.Start(); };
            errors.CheckedChanged += (_, _) => Filter();
            page.Controls.Add(Row(Button(Choose("打开日志…", "Open log…"), Read, true),
                Label(Choose("搜索", "Find")), filter, errors, export), 0, 0);
            page.Controls.Add(grid, 0, 1);
            page.Controls.Add(notice, 0, 2);
            page.Controls.Add(detail, 0, 3);
            Filter();
            return page;
        }
    }
}
