using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal static class ErrorLookup
    {
        public static Control Create()
        {
            var panel = Panel(0, 0, 100, 0);
            var code = new TextBox { Width = 186, Text = "0x80070005", Anchor = AnchorStyles.Left, MaxLength = 80 };
            code.Name = "errorCode";
            var kind = new ComboBox { Name = "format", Width = 115, DropDownStyle = ComboBoxStyle.DropDownList };
            kind.Items.AddRange(new object[] { "HRESULT", "Win32" });
            kind.SelectedIndex = 0;
            var output = Editor(true);
            output.Name = "description";
            output.WordWrap = true;
            var history = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
            var copy = Button(Choose("复制结果", "Copy results"), () => Copy(output.Text));
            var clear = Button(Choose("清空历史", "Clear history"), () => history.Items.Clear());
            clear.Click += (_, _) => clear.Enabled = false;
            output.TextChanged += (_, _) => copy.Enabled = output.TextLength != 0;
            var body = Columns(26, 74);
            body.Controls.Add(history, 0, 0);
            body.Controls.Add(output, 1, 0);
            void ConvertCode()
            {
                try
                {
                    output.Text = WindowsCodes.Explain(code.Text, kind.SelectedIndex == 0);
                    var key = kind.Text + "   " + code.Text.Trim();
                    if (!history.Items.Contains(key)) history.Items.Insert(0, key);
                    if (history.Items.Count > 40) history.Items.RemoveAt(40);
                    clear.Enabled = true;
                }
                catch (Exception e) when (e is FormatException || e is Win32Exception) { output.Text = e.Message; }
            }
            bool selecting = false;
            void ResetResult()
            {
                if (selecting) return;
                history.ClearSelected();
                output.Clear();
            }
            kind.SelectedIndexChanged += (_, _) => ResetResult();
            code.TextChanged += (_, _) => ResetResult();
            history.SelectedIndexChanged += (_, _) =>
            {
                if (history.SelectedItem is not string value) return;
                int pos = value.IndexOf(' ');
                selecting = true;
                kind.SelectedIndex = value.Substring(0, pos) == "Win32" ? 1 : 0;
                code.Text = value.Substring(pos).Trim();
                selecting = false;
                ConvertCode();
            };
            code.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ConvertCode(); } };
            panel.Controls.Add(Row(kind, code, Button(Choose("查询", "Look up"), ConvertCode, true), copy, clear), 0, 0);
            panel.Controls.Add(Status(Choose("可输入十进制、负数或 0x 十六进制。点选历史记录可再次查看。",
                "Enter decimal, signed decimal or 0x hex. Select a recent entry to revisit it.")), 0, 1);
            panel.Controls.Add(body, 0, 2);
            panel.Controls.Add(Status(Choose("查询本机系统消息。应用私有错误、NTSTATUS 或未安装组件的消息可能不可用。",
                "Uses local Windows messages. Private codes, NTSTATUS and missing components may have no matching message.")), 0, 3);
            ConvertCode();
            return panel;
        }
    }

    internal static class WindowsCodes
    {
        private static uint ReadCode(string value)
        {
            string text = value.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (uint.TryParse(text.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint hex))
                    return hex;
            }
            else
            {
                if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint positive))
                    return positive;
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int signed))
                    return unchecked((uint)signed);
            }
            throw new FormatException(Choose("请输入 32 位十进制数或以 0x 开头的十六进制数。",
                "Enter a 32-bit decimal code or a hexadecimal code starting with 0x."));
        }

        public static string Explain(string input, bool hresult)
        {
            uint code = ReadCode(input);
            uint facility = (code >> 16) & 0x7FF;
            bool wrapped = (code & 0xFFFF0000U) == 0x80070000U;
            var lines = new List<string>
            {
                Choose("十六进制       ", "Hex           ") + $"0x{code:X8}",
                Choose("有符号十进制   ", "Signed        ") + unchecked((int)code),
                Choose("无符号十进制   ", "Unsigned      ") + code,
                ""
            };
            if (hresult)
            {
                lines.Add(Choose("状态           ", "Status        ") + ((code >> 31) == 1 ? Choose("失败", "Failure") : Choose("成功", "Success")));
                lines.Add("Facility      " + facility + (facility == 7 ? " (WIN32)" : ""));
                lines.Add(Choose("低 16 位代码   ", "Low 16 bits   ") + (code & 65535));
            }
            if (wrapped && hresult) lines.Add("Win32         " + (code & 65535));
            if (!hresult && code > 0 && code <= 65535) lines.Add($"HRESULT       0x{(0x80070000 | code):X8}");
            lines.Add("");
            lines.Add(Choose("Windows 本机消息", "Message from this copy of Windows"));
            lines.Add(new Win32Exception(unchecked((int)(hresult && wrapped ? code & 65535 : code))).Message);
            return string.Join(Environment.NewLine, lines);
        }
    }
}
