using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    // The flow editor's tokenizer runs over an entire document. Long files use plain
    // RichEdit instead, including native multi-level undo and plain-text-only paste.
    internal sealed class SourceEditor : RichTextBox
    {
        private const int WmPaste = 0x0302, WmPaint = 0x000f, EmReplaceSel = 0x00c2, EmStopGroupTyping = 0x0458;
        private readonly Font _codeFont = new Font("Consolas", 10F);
        private readonly List<int> _lineStarts = new List<int> { 0 };
        public string CurrentText { get; private set; } = "";
        public int LineCount => _lineStarts.Count;
        public int LineOffset(int line) => _lineStarts[line];
        public event Action<string>? Error;
        public event Action? ViewportChanged;
        public Func<Keys, bool>? Shortcut { get; set; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, string? text);

        public SourceEditor()
        {
            Name = "source";
            AccessibleName = Choose("源代码", "Source code");
            Dock = DockStyle.Fill;
            Font = _codeFont;
            DetectUrls = WordWrap = HideSelection = ShortcutsEnabled = false;
            AcceptsTab = true;
            ScrollBars = RichTextBoxScrollBars.Both;
            BackColor = SystemColors.Window;
            ForeColor = UiTheme.Ink;
            BorderStyle = BorderStyle.None;
            MaxLength = SourceDocument.Limit;
        }

        // RichEdit wraps extremely long lines internally even with WordWrap disabled.
        // Logical source lines must agree with compiler diagnostics, including the final LF.
        protected override void OnTextChanged(EventArgs e)
        {
            CurrentText = Text;
            _lineStarts.Clear();
            _lineStarts.Add(0);
            for (int i = 0; i < CurrentText.Length; i++)
                if (CurrentText[i] == '\n') _lineStarts.Add(i + 1);
            base.OnTextChanged(e);
        }

        public int LineFromOffset(int offset)
        {
            int index = _lineStarts.BinarySearch(offset);
            return index < 0 ? Math.Max(0, ~index - 1) : index;
        }

        public void ReplaceSelection(string value)
        {
            string text = CppFlowProject.NormalizeCode(value);
            if (text.Length > MaxLength - TextLength + SelectionLength)
                throw new FormatException(Choose("编辑后将超过 524,288 个字符。", "This edit would exceed 524,288 characters."));
            SourceDocument.Validate(text);
            SendMessage(Handle, EmStopGroupTyping, IntPtr.Zero, null);
            SendMessage(Handle, EmReplaceSel, new IntPtr(1), text);
            SendMessage(Handle, EmStopGroupTyping, IntPtr.Zero, null);
        }

        private void PasteCode()
        {
            try
            {
                string text = Clipboard.GetText(TextDataFormat.UnicodeText);
                if (text.Length > 0) ReplaceSelection(text);
            }
            catch (FormatException error) { Error?.Invoke(error.Message); }
            catch (Exception error) when (error is ExternalException or System.Threading.ThreadStateException or System.Security.SecurityException)
            {
                Error?.Invoke(Choose("无法读取剪贴板。", "Cannot read the clipboard."));
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmPaste) { PasteCode(); return; }
            base.WndProc(ref message);
            if (message.Msg == WmPaint) ViewportChanged?.Invoke();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (Shortcut?.Invoke(keys) == true) return true;
            switch (keys)
            {
                case Keys.Control | Keys.V:
                case Keys.Shift | Keys.Insert: PasteCode(); return true;
                case Keys.Control | Keys.A: SelectAll(); return true;
                case Keys.Control | Keys.C:
                case Keys.Control | Keys.Insert: ToolUi.Copy(SelectedText.Replace("\n", "\r\n")); return true;
                case Keys.Control | Keys.X:
                case Keys.Shift | Keys.Delete:
                    if (ToolUi.Copy(SelectedText.Replace("\n", "\r\n"))) ReplaceSelection("");
                    return true;
                case Keys.Control | Keys.Z: if (CanUndo) Undo(); return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z: if (CanRedo) Redo(); return true;
                default: return base.ProcessCmdKey(ref message, keys);
            }
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (TextLength >= MaxLength && SelectionLength == 0 &&
                (!char.IsControl(e.KeyChar) || e.KeyChar == '\r' || e.KeyChar == '\t'))
            {
                Error?.Invoke(Choose("已达到 524,288 字符上限。", "The 524,288-character limit has been reached."));
                e.Handled = true;
            }
            else base.OnKeyPress(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) _codeFont.Dispose();
        }
    }

    internal sealed class SourceGutter : Control
    {
        private readonly SourceEditor _editor;

        public SourceGutter(SourceEditor editor)
        {
            _editor = editor;
            Name = "lines";
            TabStop = false;
            DoubleBuffered = true;
            Dock = DockStyle.Left;
            Font = editor.Font;
            BackColor = UiTheme.Canvas;
            Width = TextRenderer.MeasureText("000000 ", Font).Width;
            editor.ViewportChanged += Invalidate;
            editor.TextChanged += (_, _) => Invalidate();
            editor.SelectionChanged += (_, _) => Invalidate();
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            // The point font already measures in device pixels at the system DPI.
            base.ScaleControl(factor, specified & ~BoundsSpecified.Width);
            Width = TextRenderer.MeasureText("000000 ", Font).Width;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_editor.IsHandleCreated || _editor.IsDisposed || Width < 6) return;
            int first = _editor.LineFromOffset(_editor.GetCharIndexFromPosition(Point.Empty));
            int current = _editor.LineFromOffset(_editor.SelectionStart);
            int previous = int.MinValue;
            for (int row = first; row < _editor.LineCount; row++)
            {
                int index = _editor.LineOffset(row);
                int top = _editor.GetPositionFromCharIndex(index).Y;
                if (top <= previous || top >= _editor.ClientSize.Height) break;
                previous = top;
                var bounds = new Rectangle(0, top, Width - 6, Font.Height);
                TextRenderer.DrawText(e.Graphics, (row + 1).ToString(CultureInfo.InvariantCulture), Font, bounds,
                    row == current ? UiTheme.Accent : UiTheme.MutedInk, TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
        }
    }
}
