using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    // The five Tools pages provide their own sections. The host keeps the footer
    // visible even when a small display needs to scroll the workspace.
    internal class ToolPage : UserControl
    {
        internal TableLayoutPanel Footer { get; private set; } = null!;

        public ToolPage()
        {
            AutoScaleMode = AutoScaleMode.None;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Ink;
        }

        internal void SetFooter(Label status, params Control[] actions)
        {
            status.AutoSize = false;
            status.Size = new Size(0, 30);
            status.Margin = new Padding(3, 0, 6, 0);
            foreach (var action in actions) action.Anchor = AnchorStyles.Right;
            Footer = UiTheme.NewFooter(status, actions);
            Footer.Margin = Padding.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Footer is { Parent: null }) Footer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class ToolUi
    {
        public static TableLayoutPanel Section(string title, string detail, params float[] rows) =>
            Section(UiTheme.SectionHeader(title, detail), rows);

        public static TableLayoutPanel Section(string title, Control detail, params float[] rows)
        {
            var header = Columns(100, 0);
            header.AutoSize = true;
            header.Margin = new Padding(0, 0, 0, 7);
            var heading = UiTheme.SectionHeader(title, string.Empty);
            heading.Margin = new Padding(4, 3, 4, 3);
            detail.Anchor = AnchorStyles.Right;
            header.Controls.Add(heading, 0, 0);
            header.Controls.Add(detail, 1, 0);
            return Section(header, rows);
        }

        private static TableLayoutPanel Section(Control header, float[] rows)
        {
            var card = UiTheme.NewSection();
            card.Margin = Padding.Empty;
            card.AutoSize = Array.TrueForAll(rows, weight => weight <= 0);
            card.RowCount = rows.Length + 1;
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            card.Controls.Add(header, 0, 0);
            AddRows(card, rows);
            return card;
        }

        public static Control Input(TextBox input, string label)
        {
            input.AccessibleName = label;
            var field = UiTheme.NewPathField(input, label);
            field.Margin = new Padding(3);
            field.MinimumSize = new Size(0, 30);
            return field;
        }

        public static ComboBox Dropdown(string name, string label) => new ComboBox
        {
            Name = name, AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, ForeColor = UiTheme.Ink
        };

        public static TextBox Readout(string name, string description) => new TextBox
        {
            Name = name, AccessibleName = description, Dock = DockStyle.Fill,
            Multiline = true, ReadOnly = true, HideSelection = false,
            BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical,
            BackColor = UiTheme.Canvas, ForeColor = UiTheme.Ink
        };

        // Positive values share the free space. Zero fits content, negative values set a fixed height.
        private static void AddRows(TableLayoutPanel panel, float[] rows)
        {
            foreach (float weight in rows)
                panel.RowStyles.Add(weight == 0 ? new RowStyle(SizeType.AutoSize) :
                    new RowStyle(weight > 0 ? SizeType.Percent : SizeType.Absolute, Math.Abs(weight)));
        }

        public static TableLayoutPanel Panel(params float[] rows)
        {
            var panel = UiTheme.NewPanel(1);
            panel.Margin = Padding.Empty;
            panel.RowCount = rows.Length;
            AddRows(panel, rows);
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
