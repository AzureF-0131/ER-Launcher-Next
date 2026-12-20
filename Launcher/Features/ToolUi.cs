using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal static class ToolUi
    {
        // Positive values share the free space. Zero fits content, negative values set a fixed height.
        public static TableLayoutPanel Panel(params float[] rows)
        {
            var panel = UiTheme.NewPanel(1);
            panel.Margin = Padding.Empty;
            panel.RowCount = rows.Length;
            foreach (float weight in rows)
                panel.RowStyles.Add(weight == 0 ? new RowStyle(SizeType.AutoSize) :
                    new RowStyle(weight > 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(weight)));
            return panel;
        }

        public static TableLayoutPanel Columns(params float[] widths)
        {
            var panel = UiTheme.NewPanel(widths.Length);
            panel.Margin = Padding.Empty;
            panel.ColumnStyles.Clear();
            foreach (float weight in widths)
                panel.ColumnStyles.Add(weight == 0 ? new ColumnStyle(SizeType.AutoSize) :
                    new ColumnStyle(weight > 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(weight)));
            panel.RowCount = 1;
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return panel;
        }

        public static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, Margin = new Padding(0, 2, 0, 2)
            };
            row.Controls.AddRange(controls);
            return row;
        }

        public static Button Button(string text, Action action, bool primary = false)
        {
            var button = new Button { Text = text, UseMnemonic = false, Cursor = Cursors.Hand };
            UiTheme.StyleButton(button, primary, 30, 8);
            button.Click += (_, _) => action();
            return button;
        }

        public static Label Label(string text) => new Label
        {
            Text = text, AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left,
            Margin = new Padding(4, 6, 4, 6), ForeColor = UiTheme.Ink
        };

        public static Label Status(string text)
        {
            var label = Label(text);
            label.ForeColor = UiTheme.MutedInk;
            return label;
        }

        public static TextBox Editor(bool readOnly = false)
        {
            var box = new TextBox
            {
                Multiline = true, Dock = DockStyle.Fill, AcceptsTab = true, AcceptsReturn = true,
                ReadOnly = readOnly, WordWrap = false, HideSelection = false, MaxLength = 0,
                BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Both,
                BackColor = readOnly ? UiTheme.Canvas : SystemColors.Window,
                ForeColor = UiTheme.Ink
            };
            var font = new Font("Consolas", 10F);
            box.Font = font;
            box.Disposed += (_, _) => font.Dispose();
            return box;
        }

        public static bool Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try { Clipboard.SetText(text, TextDataFormat.UnicodeText); return true; }
            catch (Exception error) when (error is ExternalException || error is ThreadStateException ||
                error is System.Security.SecurityException || error is ArgumentException)
            {
                MessageBox.Show(Form.ActiveForm, UiLanguage.Choose("暂时无法写入剪贴板，请稍后重试。",
                    "The clipboard is unavailable. Please try again."), UiLanguage.Choose("复制", "Copy"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
    }
}
