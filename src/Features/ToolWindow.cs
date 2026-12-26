using System;
using System.Drawing;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal sealed class ToolWindow : Form
    {
        private readonly IToolCloseGuard? _guard;

        public ToolWindow(MainForm owner, string title, Control body)
        {
            Text = title;
            Icon = owner.Icon;
            Font = owner.Font;
            BackColor = UiTheme.Canvas;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            _guard = body as IToolCloseGuard;

            float scale = DpiHelper.GetScale(owner.Handle);
            var area = Screen.FromControl(owner).WorkingArea;
            int S(int value) => (int)Math.Round(value * scale);
            Size Fit(int width, int height) => new Size(Math.Min(S(width), area.Width), Math.Min(S(height), area.Height));
            bool sectioned = body is ToolPage;
            MinimumSize = sectioned ? Fit(860, 585) : Fit(820, 535);
            Size = Fit(990, 665);

            var layout = ToolUi.Panel(100, 0);
            var view = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            body.Dock = DockStyle.Fill;
            view.Controls.Add(body);
            var close = ToolUi.Button(UiStrings.Close, Close);
            close.Anchor = AnchorStyles.Right;
            if (body is ToolPage page)
            {
                layout.Padding = new Padding(18, 14, 18, 12);
                var footer = ToolUi.Columns(100, 0);
                footer.AutoSize = true;
                footer.Margin = new Padding(0, 10, 0, 0);
                close.MinimumSize = new Size(76, 30);
                footer.Controls.Add(page.Footer, 0, 0);
                footer.Controls.Add(close, 1, 0);
                layout.Controls.Add(view, 0, 0);
                layout.Controls.Add(footer, 0, 1);
            }
            else
            {
                layout.Padding = new Padding(12);
                var card = UiTheme.NewSection();
                card.RowCount = 1;
                card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                card.Controls.Add(view);
                layout.Controls.Add(card, 0, 0);
                close.Margin = new Padding(3, 9, 3, 0);
                layout.Controls.Add(close, 0, 1);
            }
            CancelButton = close;
            Controls.Add(layout);
            if (scale != 1F) layout.Scale(new SizeF(scale, scale));
            view.AutoScrollMinSize = body.MinimumSize = sectioned
                ? new Size(S(800), S(460)) : new Size(S(760), S(430));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && _guard != null && !_guard.ConfirmClose(this)) e.Cancel = true;
        }
    }
}
