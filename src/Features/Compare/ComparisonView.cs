using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ErrorReportLauncher.ToolUi;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    // WinForms Label can wrap before applying its ellipsis, shifting the two
    // project names out of alignment when only one of them is long.
    internal sealed class ComparisonLabel : Control
    {
        public bool IsPath { get; set; }

        public ComparisonLabel()
        {
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            DoubleBuffered = ResizeRedraw = true;
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                (IsPath ? TextFormatFlags.PathEllipsis | TextFormatFlags.Top : TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter));
        }
    }

    internal sealed class ComparisonSide
    {
        private readonly Label _file = Status("");
        private readonly RichTextBox _text = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Canvas, ForeColor = UiTheme.Ink, DetectUrls = false,
            WordWrap = true, ScrollBars = RichTextBoxScrollBars.Vertical, HideSelection = false
        };
        private readonly PictureBox _icon = new PictureBox
        {
            Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage, Visible = false
        };

        public TableLayoutPanel Card { get; }
        public string FileName { set => _file.Text = value; }

        public ComparisonSide(string title)
        {
            var header = Columns(0, 100);
            header.AutoSize = true;
            header.Controls.Add(UiTheme.SectionHeader(title, ""), 0, 0);
            _file.Dock = DockStyle.Fill;
            _file.AutoSize = false;
            _file.AutoEllipsis = true;
            _file.TextAlign = ContentAlignment.MiddleRight;
            _file.Margin = new Padding(8, 3, 5, 11);
            header.Controls.Add(_file, 1, 0);

            Card = UiTheme.NewSection();
            Card.RowCount = 2;
            Card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Card.Controls.Add(header, 0, 0);
            var area = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Canvas, Padding = new Padding(10, 7, 10, 7) };
            _text.AccessibleName = _icon.AccessibleName = title;
            _icon.Disposed += (_, _) => _icon.Image?.Dispose();
            area.Controls.AddRange(new Control[] { _text, _icon });
            Card.Controls.Add(area, 0, 1);
        }

        public void Display(string? value, string? icon)
        {
            _icon.Image?.Dispose();
            _icon.Image = null;
            if (icon != null)
            {
                try { _icon.Image = IconFile.CreatePreview(icon); }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is ExternalException)
                {
                    value = Choose("图标无法预览。", "Icon preview unavailable.");
                }
            }
            _icon.Visible = _icon.Image != null;
            _text.Visible = _icon.Image == null;
            _text.Text = value ?? "";
        }
    }

    internal sealed class ComparisonNotice : Control
    {
        private bool _match;
        private string _detail = "";

        public ComparisonNotice()
        {
            Name = "comparisonEmpty";
            Dock = DockStyle.Fill;
            DoubleBuffered = ResizeRedraw = true;
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.Selectable, false);
        }

        public void ShowMessage(string title, string detail, bool match = false)
        {
            AccessibleName = Text = title;
            AccessibleDescription = _detail = detail;
            _match = match;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            float scale = g.DpiX / 96F;
            int height = (int)Math.Round(52 * scale);
            int top = Math.Max(0, (Height - height - 4 * Font.Height) / 2);
            var state = g.Save();
            g.TranslateTransform(Width / 2F, top);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var ink = new Pen(UiTheme.Accent, 1.8F) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var fill = new SolidBrush(UiTheme.UseSystemColors ? SystemColors.Window : UiTheme.Selection);
            if (_match)
            {
                g.FillEllipse(fill, -21, 4, 42, 42);
                g.DrawEllipse(ink, -21, 4, 42, 42);
                ink.Width = 2.5F;
                g.DrawLines(ink, new[] { new Point(-10, 25), new Point(-3, 32), new Point(11, 18) });
            }
            else
            {
                foreach (int x in new[] { -47, 17 })
                {
                    var sheet = new[] { new Point(x, 6), new Point(x + 20, 6), new Point(x + 30, 16),
                        new Point(x + 30, 45), new Point(x, 45) };
                    g.FillPolygon(fill, sheet);
                    g.DrawPolygon(ink, sheet);
                    g.DrawLines(ink, new[] { new Point(x + 20, 6), new Point(x + 20, 16), new Point(x + 30, 16) });
                    g.DrawLine(ink, x + 7, 24, x + 23, 24);
                    g.DrawLine(ink, x + 7, 31, x + 18, 31);
                }
                g.DrawLines(ink, new[] { new Point(-9, 20), new Point(9, 20), new Point(4, 15) });
                g.DrawLines(ink, new[] { new Point(9, 31), new Point(-9, 31), new Point(-4, 36) });
            }
            g.Restore(state);

            using var heading = new Font(Font.FontFamily, Font.SizeInPoints + 2, FontStyle.Bold);
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix;
            int y = top + height + Font.Height;
            TextRenderer.DrawText(g, Text, heading, new Rectangle(0, y, Width, heading.Height + 4), UiTheme.Ink, flags);
            y += heading.Height + Font.Height / 2;
            if (Height > y) TextRenderer.DrawText(g, _detail, Font, new Rectangle(0, y, Width, Height - y),
                UiTheme.MutedInk, flags | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }
}
