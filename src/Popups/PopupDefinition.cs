using System;
using System.Linq;

namespace ErrorReportLauncher
{
    /// <summary>弹窗组中的一个弹窗定义。</summary>
    public class PopupDefinition
    {
        public ReportFunction Function { get; set; }

        public string ErrorProgram { get; set; } = string.Empty;
        public string MissingDll { get; set; } = string.Empty;
        public string ErrorName { get; set; } = string.Empty;
        public string ErrorCode { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Operate { get; set; } = string.Empty;
        public string MemoryAddress { get; set; } = string.Empty;
        public string CannotBe { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string Icon { get; set; } = "none";
        public string? CustomIcon { get; set; }
        public string Buttons { get; set; } = string.Empty;
        public int HideCloseButton { get; set; }

        public string CallName { get; set; } = string.Empty;

        /// <summary>有限重复次数；必须为正整数。</summary>
        public int RepeatCount { get; set; } = 1;

        /// <summary>true 时一直重复；该弹窗必须是组内最后一个。</summary>
        public bool Infinite { get; set; }

        internal static string[] ParseCustomButtons(string spec) => spec.Split('|')
            .Select(label => label.Trim(' ', '\t', '\r', '\n'))
            .Where(label => label.Length > 0)
            .ToArray();

        public PopupDefinition Clone()
        {
            return new PopupDefinition
            {
                Function = Function,
                ErrorProgram = ErrorProgram,
                MissingDll = MissingDll,
                ErrorName = ErrorName,
                ErrorCode = ErrorCode,
                Address = Address,
                Operate = Operate,
                MemoryAddress = MemoryAddress,
                CannotBe = CannotBe,
                Title = Title,
                Text = Text,
                Icon = Icon,
                CustomIcon = CustomIcon,
                Buttons = Buttons,
                HideCloseButton = HideCloseButton,
                CallName = CallName,
                RepeatCount = RepeatCount,
                Infinite = Infinite,
            };
        }

        public string GetDisplayText()
        {
            return Function switch
            {
                ReportFunction.DllMissing =>
                    $"DllMissingError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)} / {TextOr(MissingDll, UiStrings.UnknownModule)}",
                ReportFunction.ExeError =>
                    $"ExeError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)} / {TextOr(ErrorName, UiStrings.UnknownException)}",
                ReportFunction.MemoryError =>
                    $"MemoryError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)} / {TextOr(Operate, "0x00000000")}",
                ReportFunction.Custom =>
                    $"CustomError — {TextOr(Title, UiStrings.Error)}",
                ReportFunction.CustomMessageBox =>
                    $"CustomMessageBox — {TextOr(Title, UiStrings.Error)}",
                _ => Function.ToString(),
            };
        }

        /// <summary>表格行内使用的较短摘要；完整参数放在 ToolTip/编辑器里。</summary>
        public string GetShortDisplayText()
        {
            return Function switch
            {
                ReportFunction.DllMissing =>
                    $"DllMissingError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)}",
                ReportFunction.ExeError =>
                    $"ExeError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)} / {TextOr(ErrorName, UiStrings.UnknownException)}",
                ReportFunction.MemoryError =>
                    $"MemoryError — {TextOr(ErrorProgram, UiStrings.UnknownProgram)} / {TextOr(Operate, "0x00000000")}",
                ReportFunction.Custom =>
                    $"CustomError — {TextOr(Title, UiStrings.Error)}",
                ReportFunction.CustomMessageBox =>
                    $"CustomMessageBox — {TextOr(Title, UiStrings.Error)}",
                _ => Function.ToString(),
            };
        }

        private static string TextOr(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
    }
}
