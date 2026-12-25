using System;
using System.Drawing;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal static class UiTheme
    {
        /// <summary>
        /// Windows 7/8/8.1 没有 Win11 的圆角输入框样式，
        /// 这里退回标准 Win32 EDIT，让输入框跟随系统视觉样式。
        /// </summary>
        public static bool UseNativeTextStyle { get; } = UseLegacyNativeTextStyle();

        public static bool UseLegacyNativeTextStyle()
        {
            Version version = Environment.OSVersion.Version;
            return version.Major < 10;
        }

        public static readonly bool UseSystemColors = UiTheme.UseNativeTextStyle || SystemInformation.HighContrast;
        public static readonly Color Canvas = UseSystemColors ? SystemColors.Control : Color.FromArgb(246, 248, 251);
        public static readonly Color Ink = UseSystemColors ? SystemColors.WindowText : Color.FromArgb(27, 37, 54);
        public static readonly Color MutedInk = UseSystemColors ? SystemColors.WindowText : Color.FromArgb(77, 91, 110);
        public static readonly Color Accent = UseSystemColors ? SystemColors.Highlight : Color.FromArgb(0, 90, 178);
        public static readonly Color Line = UseSystemColors ? SystemColors.ControlDark : Color.FromArgb(211, 220, 231);
        public static readonly Color Selection = UseSystemColors ? SystemColors.Highlight : Color.FromArgb(227, 240, 255);
        public static readonly Color SelectionText = UseSystemColors ? SystemColors.HighlightText : Ink;
        private static readonly Color DisabledButtonBackground = Color.FromArgb(237, 241, 246);

        public static TableLayoutPanel NewPanel(int columns)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns };
            if (columns == 1)
            {
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            }
            return panel;
        }

        public static TableLayoutPanel NewPage()
        {
            var page = NewPanel(1);
            page.BackColor = Canvas;
            page.ForeColor = Ink;
            page.Padding = new Padding(18, 14, 18, 14);
            page.RowCount = 3;
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return page;
        }

        public static TableLayoutPanel NewSection(int columns = 1)
        {
            var section = new SectionPanel
            {
                Dock = DockStyle.Fill, ColumnCount = columns, BackColor = SystemColors.Window, Padding = new Padding(12),
            };
            if (columns == 1)
            {
                section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            }
            return section;
        }

        public static Control SectionHeader(string title, string detail)
        {
            var label = NewLabel(title);
            label.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            if (detail.Length == 0)
            {
                label.Margin = new Padding(6, 3, 6, 11);
                return label;
            }

            var header = NewPanel(2);
            header.AutoSize = true;
            header.Margin = new Padding(3, 0, 3, 8);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var note = NewLabel(detail);
            note.ForeColor = MutedInk;
            header.Controls.Add(label, 0, 0);
            header.Controls.Add(note, 1, 0);
            return header;
        }

        private sealed class SectionPanel : TableLayoutPanel
        {
            public SectionPanel()
            {
                ResizeRedraw = true;
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
                using var pen = new Pen(Line);
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        public static Label NewLabel(string text) =>
            new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

        public static Button NewButton(string text, Action action, LauncherAction? command = null)
        {
            var button = new Button { Text = text };
            StyleButton(button);
            if (command.HasValue) button.BindAction(command.Value);
            button.Click += (_, _) => action();
            return button;
        }

        public static ToolStripMenuItem MenuItemForButton(Button button, Keys shortcut = Keys.None)
        {
            var item = new ToolStripMenuItem(button.Text, null, (_, _) => button.PerformClick(), shortcut)
            {
                Enabled = button.Enabled,
            };
            button.EnabledChanged += (_, _) => item.Enabled = button.Enabled;
            return item;
        }

        public static void StyleButton(Button button, bool primary = false, int height = 30, int horizontalPadding = 9)
        {
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(0, height);
            button.Padding = new Padding(horizontalPadding, 0, horizontalPadding, 0);
            if (UseSystemColors)
            {
                return;
            }
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0, 74, 147) : Canvas;
            button.EnabledChanged += (_, _) => UpdateColors();
            UpdateColors();

            void UpdateColors()
            {
                button.FlatAppearance.BorderColor = button.Enabled && primary ? Accent : Line;
                button.BackColor = button.Enabled ? (primary ? Accent : SystemColors.Window) : DisabledButtonBackground;
                button.ForeColor = button.Enabled ? (primary ? Color.White : Ink) : SystemColors.GrayText;
            }
        }

        public static FlowLayoutPanel NewButtons(params Control[] buttons)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            panel.Controls.AddRange(buttons);
            return panel;
        }

        public static TableLayoutPanel NewFooter(Label status, params Control[] actions)
        {
            var footer = NewPanel(1 + actions.Length);
            footer.AutoSize = true;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            status.Dock = DockStyle.Fill;
            status.AutoEllipsis = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.ForeColor = MutedInk;
            footer.Controls.Add(status, 0, 0);
            for (int index = 0; index < actions.Length; index++)
            {
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                footer.Controls.Add(actions[index], index + 1, 0);
            }
            return footer;
        }

        public static void AddPathRow(TableLayoutPanel paths, int row, string label, TextBox value, Control browse)
        {
            paths.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            paths.Controls.Add(NewLabel(label), 0, row);
            paths.Controls.Add(NewPathField(value, label), 1, row);
            paths.Controls.Add(browse, 2, row);
        }

        public static Control NewPathField(TextBox value, string label) => new PathField(value)
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Size = new Size(0, 30),
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(6, 3, 6, 3),
            AccessibleName = label,
        };

        private sealed class PathField : Panel
        {
            private readonly TextBox _input;

            public PathField(TextBox input)
            {
                _input = input;
                _input.BorderStyle = BorderStyle.None;
                _input.ForeColor = Ink;
                _input.Enter += InputFocusChanged;
                _input.Leave += InputFocusChanged;
                _input.EnabledChanged += InputEnabledChanged;
                Controls.Add(input);
                UpdateBackground();
            }

            private void InputFocusChanged(object? sender, EventArgs e) => Invalidate();

            private void InputEnabledChanged(object? sender, EventArgs e) => UpdateBackground();

            private void UpdateBackground()
            {
                BackColor = _input.BackColor = _input.Enabled ? SystemColors.Window : Canvas;
                Invalidate();
            }

            public override Size GetPreferredSize(Size proposedSize) =>
                new Size(0, _input.PreferredHeight + Padding.Vertical);

            protected override void OnLayout(LayoutEventArgs levent)
            {
                base.OnLayout(levent);
                int height = _input.Multiline ? Math.Max(0, ClientSize.Height - Padding.Vertical) : _input.PreferredHeight;
                int top = _input.Multiline ? Padding.Top : Math.Max(0, (ClientSize.Height - height) / 2);
                _input.SetBounds(Padding.Left, top,
                    Math.Max(0, ClientSize.Width - Padding.Horizontal), height);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using var pen = new Pen(_input.Focused ? Accent : Line);
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _input.Enter -= InputFocusChanged;
                    _input.Leave -= InputFocusChanged;
                    _input.EnabledChanged -= InputEnabledChanged;
                }
                base.Dispose(disposing);
            }
        }
    }
}
