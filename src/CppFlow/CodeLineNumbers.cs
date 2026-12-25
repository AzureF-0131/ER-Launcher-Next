using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using static ErrorReportLauncher.UiTheme;

namespace ErrorReportLauncher
{
    internal sealed class CodeLineNumbers : Control
    {
        private readonly CppCodeEditor _editor;
        private int _digitWidth;

        public CodeLineNumbers(CppCodeEditor editor)
        {
            _editor = editor;
            Dock = DockStyle.Left;
            BackColor = editor.BackColor;
            ForeColor = MutedInk;
            TabStop = false;
            DoubleBuffered = true;
            _editor.HandleCreated += (_, _) => UpdateMetrics();
            _editor.FontChanged += (_, _) => UpdateMetrics();
            _editor.TextChanged += (_, _) => UpdateWidth();
            _editor.ViewportChanged += (_, _) => Invalidate();
            UpdateMetrics();
        }

        private void UpdateMetrics()
        {
            Font = _editor.Font;
            int width = TextRenderer.MeasureText("0000", Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            _digitWidth = Math.Max(1, (int)Math.Ceiling(width / 4F));
            UpdateWidth();
        }

        private void UpdateWidth()
        {
            int digits = Math.Max(2, _editor.LineCount.ToString(CultureInfo.InvariantCulture).Length);
            Width = (digits + 3) * _digitWidth;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int separator = ClientSize.Width - _digitWidth;
            if (separator <= 0 || !_editor.IsHandleCreated)
            {
                return;
            }
            using var border = new Pen(Line);
            e.Graphics.DrawLine(border, separator, 0, separator, ClientSize.Height);

            int viewportHeight = Math.Min(ClientSize.Height, _editor.ClientSize.Height);
            int lineHeight = Math.Max(_editor.LineHeight, Font.Height);
            int lineCount = _editor.LineCount;
            for (int line = _editor.FirstVisibleLine; line < lineCount; line++)
            {
                int character = _editor.GetFirstCharIndexFromLine(line);
                if (character < 0)
                {
                    break;
                }
                int top = _editor.GetPositionFromCharIndex(character).Y;
                if (top >= viewportHeight)
                {
                    break;
                }
                var bounds = new Rectangle(0, top, Math.Max(1, separator - _digitWidth), lineHeight);
                TextRenderer.DrawText(e.Graphics, (line + 1).ToString(CultureInfo.InvariantCulture), Font, bounds, ForeColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
    }
}
