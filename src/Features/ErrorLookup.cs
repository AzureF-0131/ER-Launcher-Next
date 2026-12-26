using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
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
            var page = new ToolPage();
            var layout = Panel(0, 100);
            var code = new TextBox { Name = "errorCode", Text = "0x80070005", MaxLength = 80 };
            var kind = Dropdown("format", Choose("类型", "Format"));
            kind.Items.AddRange(new object[] { "HRESULT", "Win32" });
            kind.SelectedIndex = 0;
            var history = new ResultGrid { Name = "history", Hint = Choose("暂无查询记录", "No recent lookups") };
            history.Configure((kind.AccessibleName!, 40), (Choose("错误码", "Code"), 60));
            var recent = new List<object[]>();
            var output = Readout("description", Choose("Windows 本机消息", "Windows message"));
            var fields = Columns(0, 100);
            fields.RowStyles.Clear();
            fields.RowCount = 0;
            fields.AutoSize = true;
            fields.Margin = new Padding(0, 7, 0, 0);
            var rows = new List<(Label Caption, TextBox Number)>();
            string text = "";
            bool selecting = false;
            var copy = Button(Choose("复制结果", "Copy results"), () => Copy(text));
            copy.Name = "copyResult";
            var clear = Button(Choose("清空历史", "Clear history"), () =>
            {
                recent.Clear();
                history.ShowRows(Array.Empty<object[]>());
            });
            clear.Name = "clearHistory";
            clear.Click += (_, _) => clear.Enabled = false;

            void Display(string message, WindowsCodes? result = null, bool invalid = false)
            {
                output.ForeColor = invalid && !UiTheme.UseSystemColors ? Color.Firebrick : UiTheme.Ink;
                output.Text = message;
                text = result?.ToString() ?? (invalid ? message : "");
                copy.Enabled = text.Length != 0;
                fields.SuspendLayout();
                try
                {
                    int count = result?.Fields.Count ?? 0;
                    fields.Visible = result != null;
                    while (rows.Count < count)
                    {
                        int row = fields.RowCount++;
                        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                        var caption = Status("");
                        caption.Margin = new Padding(5, 5, 24, 5);
                        var number = new TextBox
                        {
                            ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Window,
                            ForeColor = row == 0 ? UiTheme.Accent : UiTheme.Ink,
                            Margin = new Padding(4, 5, 4, 5), Anchor = AnchorStyles.Left | AnchorStyles.Right
                        };
                        fields.Controls.Add(caption, 0, row);
                        fields.Controls.Add(number, 1, row);
                        rows.Add((caption, number));
                    }
                    for (int row = 0; row < rows.Count; row++)
                    {
                        var (caption, number) = rows[row];
                        caption.Visible = number.Visible = row < count;
                        if (row >= count) continue;
                        var (name, value) = result!.Fields[row];
                        caption.Text = number.AccessibleName = name;
                        number.Text = value;
                    }
                }
                finally { fields.ResumeLayout(); }
            }

            void ConvertCode()
            {
                try
                {
                    var result = new WindowsCodes(code.Text, kind.SelectedIndex == 0);
                    Display(result.Message, result);
                    if (selecting) return;
                    var key = code.Text.Trim();
                    int index = recent.FindIndex(row => (string)row[0] == kind.Text && (string)row[1] == key);
                    selecting = true;
                    try
                    {
                        if (index < 0)
                        {
                            recent.Insert(0, new object[] { kind.Text, key });
                            if (recent.Count > 40) recent.RemoveAt(40);
                            history.ShowRows(recent.ToArray());
                        }
                        else
                        {
                            history.CurrentCell = history[0, index];
                        }
                    }
                    finally { selecting = false; }
                    clear.Enabled = true;
                }
                catch (Exception e) when (e is FormatException || e is Win32Exception)
                {
                    Display(e.Message, invalid: true);
                }
            }

            void ResetResult()
            {
                if (selecting) return;
                history.CurrentCell = null;
                Display(Choose("输入错误码后按 Enter 查询。", "Enter an error code and press Enter."));
            }
            kind.SelectedIndexChanged += (_, _) => ResetResult();
            code.TextChanged += (_, _) => ResetResult();
            history.CurrentCellChanged += (_, _) =>
            {
                if (selecting || history.Selected is not object[] row) return;
                selecting = true;
                try
                {
                    kind.SelectedItem = row[0];
                    code.Text = (string)row[1];
                    ConvertCode();
                }
                finally { selecting = false; }
            };
            code.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ConvertCode(); } };
            foreach (DataGridViewColumn column in history.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;

            var query = Section(Choose("错误码查询", "Error lookup"),
                Choose("支持十进制、负数和 0x 开头的十六进制", "Accepts decimal, signed decimal and 0x hex"), 0);
            var input = Columns(0, -145, 0, 100, 0);
            input.AutoSize = true;
            var label = Status(Choose("错误码", "Code"));
            label.Margin = new Padding(14, 3, 5, 3);
            input.Controls.Add(Status(kind.AccessibleName!), 0, 0);
            input.Controls.Add(kind, 1, 0);
            input.Controls.Add(label, 2, 0);
            input.Controls.Add(Input(code, label.Text), 3, 0);
            var lookup = Button(Choose("查询", "Look up"), ConvertCode, true);
            lookup.Name = "lookupCode";
            input.Controls.Add(lookup, 4, 0);
            query.Controls.Add(input, 0, 1);

            var body = Columns(35, 65);
            body.Margin = new Padding(0, 12, 0, 0);
            var recents = Section(Choose("查询历史", "History"), clear, 100);
            recents.Margin = new Padding(0, 0, 12, 0);
            recents.Controls.Add(history, 0, 1);
            var details = Section(Choose("查询结果", "Result"), copy, 100, 0);
            var message = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Canvas, Padding = new Padding(12) };
            message.Controls.Add(output);
            details.Controls.Add(message, 0, 1);
            details.Controls.Add(fields, 0, 2);
            body.Controls.Add(recents, 0, 0);
            body.Controls.Add(details, 1, 0);
            layout.Controls.Add(query, 0, 0);
            layout.Controls.Add(body, 0, 1);
            page.Controls.Add(layout);
            page.SetFooter(Status(Choose("消息来自本机 Windows。部分私有错误码、NTSTATUS 和未安装组件可能没有对应消息。",
                "Messages come from Windows. Private codes, NTSTATUS and missing components may have no message.")));
            ConvertCode();
            return page;
        }
    }

    internal sealed class WindowsCodes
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

        public List<(string Label, string Value)> Fields { get; } = new List<(string, string)>();
        public string Message { get; }

        public WindowsCodes(string input, bool hresult)
        {
            uint code = ReadCode(input);
            uint facility = (code >> 16) & 0x7FF;
            bool wrapped = (code & 0xFFFF0000U) == 0x80070000U;
            Fields.Add((Choose("十六进制", "Hex"), $"0x{code:X8}"));
            Fields.Add((Choose("有符号十进制", "Signed"), unchecked((int)code).ToString()));
            Fields.Add((Choose("无符号十进制", "Unsigned"), code.ToString()));
            if (hresult)
            {
                Fields.Add((Choose("状态", "Status"), (code >> 31) == 1 ? Choose("失败", "Failure") : Choose("成功", "Success")));
                Fields.Add(("Facility", facility + (facility == 7 ? " (WIN32)" : "")));
                Fields.Add((Choose("低 16 位代码", "Low 16 bits"), (code & 65535).ToString()));
            }
            if (wrapped && hresult) Fields.Add(("Win32", (code & 65535).ToString()));
            if (!hresult && code > 0 && code <= 65535) Fields.Add(("HRESULT", $"0x{(0x80070000 | code):X8}"));
            Message = new Win32Exception(unchecked((int)(hresult && wrapped ? code & 65535 : code))).Message;
        }

        public static string Explain(string input, bool hresult) => new WindowsCodes(input, hresult).ToString();

        public override string ToString()
        {
            var lines = new List<string>();
            foreach (var (label, value) in Fields) lines.Add(label + "\t" + value);
            lines.Add("");
            lines.Add(Choose("Windows 本机消息", "Message from this copy of Windows"));
            lines.Add(Message);
            return string.Join(Environment.NewLine, lines);
        }
    }
}
