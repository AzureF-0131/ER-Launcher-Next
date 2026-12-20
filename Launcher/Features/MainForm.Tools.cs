using System;
using System.Windows.Forms;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        private void OpenTool(string title, Func<Control> create)
        {
            using var window = new ToolWindow(this, title.TrimEnd('…'), create());
            window.ShowDialog(this);
        }

        private ToolStripMenuItem ToolItem(string name, string title, LauncherAction action, Func<Control> create) =>
            new ToolStripMenuItem(title, null, Command(action, () => OpenTool(title, create))) { Name = name };

        private ToolStripMenuItem CreateProjectComparisonItem() =>
            ToolItem("compareProjects", Choose("对比项目…", "Compare projects…"), LauncherAction.CompareProjects,
                () => new ProjectComparisonPage(_projectPath));

        private ToolStripMenuItem CreateReplaceItem()
        {
            var item = ToolItem("replacePopups", Choose("批量替换弹窗文本…", "Replace popup text…"),
                LauncherAction.ReplacePopups, () => new ReplacementPage(this));
            item.ShortcutKeys = Keys.Control | Keys.H;
            return item;
        }

        internal void ShowLongSourceEditor()
        {
            if (SourceFlowPage is null) return;
            this.RecordAction(LauncherAction.EditLongSource);
            OpenTool(UiStrings.OpenLongSource, () => new LongSourcePage(this));
        }

        private ToolStripMenuItem CreateToolsMenu()
        {
            var tools = new ToolStripMenuItem(Choose("工具(&T)", "&Tools")) { Name = "tools" };
            tools.DropDownItems.AddRange(new ToolStripItem[]
            {
                ToolItem("playbackLog", Choose("播放日志查看器…", "Playback log viewer…"), LauncherAction.OpenPlaybackLog,
                    () => PlaybackLog.Create(_useRuntimeFolder.Checked ? null : _logFolder.Text)),
                new ToolStripSeparator(),
                ToolItem("wave", Choose("音频剪辑…", "Trim WAV audio…"), LauncherAction.EditWave, () => AudioTools.Create("wave")),
                ToolItem("chime", Choose("提示音制作…", "Compose a chime…"), LauncherAction.ComposeChime, () => AudioTools.Create("chime")),
                new ToolStripSeparator(),
                ToolItem("errorLookup", Choose("错误码查询…", "Windows error lookup…"), LauncherAction.LookupError, ErrorLookup.Create),
                ToolItem("measurements", Choose("单位换算…", "Unit converter…"), LauncherAction.ConvertUnit, Measurements.Create)
            });
            return tools;
        }
    }
}
