using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal sealed class CppCodeEditor : RichTextBox
    {
        private const int TabColumns = 4;
        private const int EmGetFirstVisibleLine = 0x00CE;
        private const int EmGetOleInterface = 0x043C;
        private const int EmSetParaFormat = 0x0447;
        private const int EmGetScrollPos = 0x04DD;
        private const int EmSetScrollPos = 0x04DE;
        private const int WmPaint = 0x000F;
        private const int WmPaste = 0x0302;
        private const int WmImeStartComposition = 0x010D;
        private const int WmImeEndComposition = 0x010E;
        private const uint PfmTabStops = 0x00000010;
        private const uint PfmLineSpacing = 0x00000100;
        private const byte ExactLineSpacing = 4;
        private const int TomSuspend = -9999995;
        private const int TomResume = -9999994;

        private const string HeaderSpace = @"(?:[ \t]|\\\r?\n|/\*(?:[^*]|\*(?!/))*\*/)*";
        private const string EscapedCharacter = @"\\(?:\r?\n|[^\r\n])";
        private const string DecimalDigits = @"[0-9](?:'?[0-9])*";
        private const string HexDigits = @"[0-9a-fA-F](?:'?[0-9a-fA-F])*";
        private const string DecimalNumber = @"(?:" + DecimalDigits + @"(?:\.(?:" + DecimalDigits + @")?)?|\." + DecimalDigits +
            @")(?:[eE][+-]?" + DecimalDigits + @")?";
        private const string HexNumber = @"0[xX](?:" + HexDigits + @"(?:\.(?:" + HexDigits + @")?)?|\." + HexDigits +
            @")(?:[pP][+-]?" + DecimalDigits + @")?";

        private static readonly Regex Tokens = new Regex(
            @"(?<comment>//(?:\\\r?\n|[^\r\n])*|/\*[\s\S]*?(?:\*/|\z))" +
            @"|(?<header>(?<=^[ \t]*#[ \t]*include(?:_next)?\b" + HeaderSpace +
            @"|\b__has_include[ \t]*\(" + HeaderSpace + @")<[^>\r\n]*(?:>|(?<unfinished>(?=\r?$))))" +
            @"|(?<literal>(?:u8|u|U|L)?(?:R""(?<delimiter>[^ ()\\\t\r\n]{0,16})\([\s\S]*?(?:\)\k<delimiter>""|(?<unfinished>\z))|" +
            @"""(?:" + EscapedCharacter + @"|[^""\\\r\n])*(?:""|(?<unfinished>\\?(?=\r?$)))|" +
            @"'(?:" + EscapedCharacter + @"|[^'\\\r\n])*(?:'|(?<unfinished>\\?(?=\r?$)))))" +
            @"|(?<directive>^[ \t]*#[ \t]*\w+)" +
            @"|(?<number>(?<!\w)(?:" + HexNumber + @"|0[bB][01](?:'?[01])*|" + DecimalNumber + @")[fFlLuUzZ]*(?!\w))" +
            @"|(?<button>(?<=\bPopupButton[ \t]*::[ \t]*)(?:Ok|Cancel|Yes|No|Retry|Abort|Ignore|TryAgain|Continue|Help|Closed)\b)" +
            @"|(?<word>[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{Nd}\p{Mn}\p{Mc}\p{Pc}]*)|(?<brace>[{}])" +
            @"|::|->|<=>|<=|>=|[^\s]", RegexOptions.Multiline);

        internal static MatchCollection Tokenize(string code) => Tokens.Matches(code);

        private static readonly HashSet<string> Keywords = new HashSet<string>((
            "alignas alignof and and_eq asm auto bitand bitor bool break case catch char char8_t char16_t char32_t class compl concept const constexpr " +
            "consteval constinit const_cast continue co_await co_return co_yield decltype default delete do double dynamic_cast " +
            "else enum explicit export extern false float for friend goto if inline int long mutable namespace new noexcept " +
            "not not_eq nullptr operator or or_eq private protected public register reinterpret_cast requires return short signed sizeof static " +
            "static_assert static_cast struct switch template this thread_local throw true try typedef typeid typename union " +
            "unsigned using virtual void volatile wchar_t while xor xor_eq").Split(' '), StringComparer.Ordinal);

        private static readonly HashSet<string> ButtonConstants = new HashSet<string>(
            new[] { "OK", "CANCEL", "YES", "NO", "RETRY", "ABORT", "CONTINUE", "HELP", "CLOSED" }, StringComparer.Ordinal);

        private readonly Timer _highlightTimer = new Timer { Interval = 110 };
        private ParagraphFormat _paragraphFormat;
        private bool _formatting;
        private bool _composing;

        public event EventHandler? ViewportChanged;
        public event EventHandler? EditLimitReached;

        private bool CanReplace(int replaced, int added)
        {
            if (MaxLength == 0 || added <= MaxLength - TextLength + replaced) return true;
            EditLimitReached?.Invoke(this, EventArgs.Empty);
            return false;
        }

        public override string SelectedText
        {
            get => base.SelectedText;
            set
            {
                string replacement = CppFlowProject.NormalizeCode(value ?? string.Empty);
                if (CanReplace(SelectionLength, replacement.Length)) base.SelectedText = replacement;
            }
        }

        public bool HighlightEnabled { get; set; } = true;
        public int LineHeight { get; private set; }
        public int LineCount => IsHandleCreated ? GetLineFromCharIndex(TextLength) + 1 : 1;
        public int FirstVisibleLine => IsHandleCreated
            ? SendMessage(Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32() : 0;

        public CppCodeEditor()
        {
            _highlightTimer.Tick += (_, _) => HighlightSyntax();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ParagraphFormat
        {
            public uint Size;
            public uint Mask;
            public ushort Numbering, Effects;
            public int StartIndent, RightIndent, Offset;
            public ushort Alignment;
            public short TabCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public int[] Tabs;
            public int SpaceBefore, SpaceAfter, LineSpacing;
            public short Style;
            public byte LineSpacingRule, OutlineLevel;
            public ushort ShadingWeight, ShadingStyle, NumberingStart, NumberingStyle, NumberingTab;
            public ushort BorderSpace, BorderWidth, Borders;
        }

        // Methods are declared in the native dual interface's vtable order, up to Undo.
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface ITextDocument
        {
            [PreserveSig] int GetName(out IntPtr name);
            [PreserveSig] int GetSelection(out IntPtr selection);
            [PreserveSig] int GetStoryCount(out int count);
            [PreserveSig] int GetStoryRanges(out IntPtr ranges);
            [PreserveSig] int GetSaved(out int saved);
            [PreserveSig] int SetSaved(int saved);
            [PreserveSig] int GetDefaultTabStop(out float points);
            [PreserveSig] int SetDefaultTabStop(float points);
            [PreserveSig] int New();
            [PreserveSig] int Open(IntPtr variant, int flags, int codePage);
            [PreserveSig] int Save(IntPtr variant, int flags, int codePage);
            [PreserveSig] int Freeze(out int count);
            [PreserveSig] int Unfreeze(out int count);
            [PreserveSig] int BeginEditCollection();
            [PreserveSig] int EndEditCollection();
            [PreserveSig] int Undo(int count, out int actual);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, ref ParagraphFormat format);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, out IntPtr ole);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, ref Point point);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, IntPtr data);

        public void ApplyParagraphStyle()
        {
            using Graphics graphics = CreateGraphics();
            var bounds = new Size(int.MaxValue, int.MaxValue);
            const TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int width = TextRenderer.MeasureText(graphics, new string('0', TabColumns), Font, bounds, measureFlags).Width;
            int tabTwips = (int)Math.Round(width * 1440F / graphics.DpiX);
            // The fallback for Chinese glyphs can be taller than the editor font's Latin glyphs.
            int mixedHeight = TextRenderer.MeasureText(graphics, "Mg中文", Font, bounds, measureFlags).Height;
            LineHeight = Math.Max(Font.Height, mixedHeight) + (int)Math.Ceiling(graphics.DpiY / 48F);
            _paragraphFormat = new ParagraphFormat
            {
                Size = (uint)Marshal.SizeOf<ParagraphFormat>(),
                Mask = PfmLineSpacing | PfmTabStops,
                TabCount = 32,
                Tabs = new int[32],
                LineSpacingRule = ExactLineSpacing,
                LineSpacing = (int)Math.Round(LineHeight * 1440F / graphics.DpiY),
            };
            for (int i = 0; i < _paragraphFormat.Tabs.Length; i++)
            {
                _paragraphFormat.Tabs[i] = (i + 1) * tabTwips;
            }
            SelectAll();
            SelectionFont = Font;
            SendMessage(Handle, EmSetParaFormat, IntPtr.Zero, ref _paragraphFormat);
            Select(0, 0);
            ViewportChanged?.Invoke(this, EventArgs.Empty);
        }

        public void HighlightSyntax()
        {
            _highlightTimer.Stop();
            if (!IsHandleCreated || !HighlightEnabled || _composing || _formatting || TextLength == 0)
            {
                return;
            }

            SendMessage(Handle, EmGetOleInterface, IntPtr.Zero, out IntPtr ole);
            if (ole == IntPtr.Zero)
            {
                return;
            }
            object richEdit;
            try
            {
                richEdit = Marshal.GetObjectForIUnknown(ole);
            }
            finally
            {
                Marshal.Release(ole);
            }
            try
            {
                if (richEdit is ITextDocument document && document.Undo(TomSuspend, out _) >= 0)
                {
                    ApplyColors(document);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(richEdit);
            }
        }

        private void ApplyColors(ITextDocument document)
        {
            int start = SelectionStart;
            int length = SelectionLength;
            var scrollPosition = Point.Empty;
            SendMessage(Handle, EmGetScrollPos, IntPtr.Zero, ref scrollPosition);
            bool frozen = document.Freeze(out _) >= 0;
            _formatting = true;
            try
            {
                string code = Text;
                SelectAll();
                SelectionFont = Font;
                SelectionColor = ForeColor;
                if (_paragraphFormat.Size != 0)
                {
                    // RichEdit can give inserted paragraphs their default spacing during a paste.
                    SendMessage(Handle, EmSetParaFormat, IntPtr.Zero, ref _paragraphFormat);
                }
                // Older Windows versions use native control colors without requiring monochrome code.
                if (!SystemInformation.HighContrast)
                {
                    Match[] tokens = Tokens.Matches(code).Cast<Match>().ToArray();
                    HashSet<string> typeNames = CollectTypeNames(tokens);
                    for (int index = 0; index < tokens.Length; index++)
                    {
                        Match token = tokens[index];
                        Color color = GetTokenColor(tokens, index, typeNames);
                        if (!color.IsEmpty)
                        {
                            Select(token.Index, token.Length);
                            SelectionColor = color;
                        }
                    }
                }
            }
            finally
            {
                Select(start, length);
                SendMessage(Handle, EmSetScrollPos, IntPtr.Zero, ref scrollPosition);
                if (frozen)
                {
                    document.Unfreeze(out _);
                }
                document.Undo(TomResume, out _);
                _formatting = false;
            }
        }

        private static Color GetTokenColor(Match[] tokens, int index, HashSet<string> typeNames)
        {
            Match token = tokens[index];
            if (token.Groups["comment"].Success) return Color.FromArgb(55, 105, 78);
            if (token.Groups["literal"].Success || token.Groups["header"].Success) return Color.FromArgb(145, 57, 32);
            if (token.Groups["number"].Success || token.Groups["button"].Success || ButtonConstants.Contains(token.Value)) return Color.FromArgb(112, 56, 151);
            if (token.Groups["directive"].Success || Keywords.Contains(token.Value)) return Color.FromArgb(0, 90, 178);
            if (token.Groups["word"].Success)
            {
                if (typeNames.Contains(token.Value)) return Color.FromArgb(22, 105, 105);
                if (LooksLikeCallable(tokens, index)) return Color.FromArgb(0, 90, 178);
            }
            return Color.Empty;
        }

        private static HashSet<string> CollectTypeNames(Match[] tokens)
        {
            var names = new HashSet<string>(StringComparer.Ordinal) { "PopupButton", "PopupResult" };
            for (int index = 0; index < tokens.Length; index++)
            {
                string keyword = tokens[index].Value;
                if (keyword is not ("class" or "struct" or "union" or "enum" or "using"))
                {
                    continue;
                }
                int name = NextCodeToken(tokens, index);
                if (name == tokens.Length || !tokens[name].Groups["word"].Success || Keywords.Contains(tokens[name].Value))
                {
                    continue;
                }
                int afterName = NextCodeToken(tokens, name);
                if (keyword != "using" || (afterName < tokens.Length && tokens[afterName].Value == "="))
                {
                    names.Add(tokens[name].Value);
                }
            }
            return names;
        }

        private static int NextCodeToken(Match[] tokens, int index)
        {
            do
            {
                index++;
            }
            while (index < tokens.Length && tokens[index].Groups["comment"].Success);
            return index;
        }

        private static bool LooksLikeCallable(Match[] tokens, int name)
        {
            int next = NextCodeToken(tokens, name);
            if (next == tokens.Length)
            {
                return false;
            }
            if (tokens[next].Value == "(")
            {
                return !LooksLikeVariableInitialization(tokens, name, next);
            }
            // In expressions, a spaced '<' is more likely to be a comparison.
            if (tokens[next].Value != "<" || tokens[next].Index != tokens[name].Index + tokens[name].Length)
            {
                return false;
            }
            int angleDepth = 1;
            int expressionDepth = 0;
            for (int index = NextCodeToken(tokens, next); index < tokens.Length; index = NextCodeToken(tokens, index))
            {
                string value = tokens[index].Value;
                switch (value)
                {
                    case "(":
                    case "[":
                        expressionDepth++;
                        break;
                    case ")":
                    case "]":
                        if (expressionDepth == 0) return false;
                        expressionDepth--;
                        break;
                    case "<" when expressionDepth == 0:
                        angleDepth++;
                        break;
                    case ">" when expressionDepth == 0:
                        if (--angleDepth == 0)
                        {
                            int after = NextCodeToken(tokens, index);
                            return after < tokens.Length && tokens[after].Value == "(";
                        }
                        break;
                    case ";":
                    case "{":
                    case "}":
                        return false;
                }
            }
            return false;
        }

        private static bool LooksLikeVariableInitialization(Match[] tokens, int name, int opening)
        {
            int argument = NextCodeToken(tokens, opening);
            if (argument == tokens.Length)
            {
                return false;
            }
            Match firstArgument = tokens[argument];
            if (!firstArgument.Groups["literal"].Success && !firstArgument.Groups["number"].Success &&
                firstArgument.Value is not ("true" or "false" or "nullptr"))
            {
                return false;
            }
            // A literal in the first argument position is an initializer when a type precedes the name.
            int beforeName = name - 1;
            while (beforeName >= 0 && tokens[beforeName].Groups["comment"].Success)
            {
                beforeName--;
            }
            if (beforeName < 0 || !tokens[beforeName].Groups["word"].Success)
            {
                return false;
            }
            string type = tokens[beforeName].Value;
            return !Keywords.Contains(type) || type is "auto" or "bool" or "char" or "char8_t" or "char16_t" or
                "char32_t" or "double" or "float" or "int" or "long" or "short" or "signed" or "unsigned" or "wchar_t";
        }

        protected override void OnTextChanged(EventArgs e)
        {
            if (_formatting)
            {
                return;
            }
            base.OnTextChanged(e);
            ScheduleHighlight();
        }

        private void ScheduleHighlight()
        {
            _highlightTimer.Stop();
            if (IsHandleCreated && !_composing)
            {
                _highlightTimer.Start();
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmPaste)
            {
                PasteText();
                return;
            }
            if (message.Msg == WmImeStartComposition)
            {
                _composing = true;
                _highlightTimer.Stop();
            }
            base.WndProc(ref message);
            if (message.Msg == WmPaint)
            {
                ViewportChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (message.Msg == WmImeEndComposition)
            {
                _composing = false;
                ScheduleHighlight();
            }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert))
            {
                PasteText();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override bool IsInputKey(Keys keyData) =>
            (!ReadOnly && (keyData == Keys.Tab || keyData == Keys.Enter)) || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!ReadOnly && !_composing && (e.KeyData == Keys.Tab || e.KeyData == Keys.Enter))
            {
                e.SuppressKeyPress = true;
                if (e.KeyData == Keys.Tab)
                {
                    InsertIndent();
                }
                else
                {
                    InsertIndentedLine();
                }
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.Handled || ReadOnly || _composing)
            {
                return;
            }

            // Some input methods send a newline character without a separate Enter key event.
            if (e.KeyChar == '\r' || e.KeyChar == '\n')
            {
                InsertIndentedLine();
                e.Handled = true;
            }
            else if (TryCompleteDelimiter(e.KeyChar) ||
                     (!char.IsControl(e.KeyChar) && !CanReplace(SelectionLength, 1)))
            {
                e.Handled = true;
            }
        }

        private static int LineStart(string code, int index) =>
            index > 0 ? code.LastIndexOf('\n', index - 1) + 1 : 0;

        private static int CountColumns(string code, int start, int end)
        {
            int column = 0;
            for (int i = start; i < end; i++)
            {
                column += code[i] == '\t' ? TabColumns - column % TabColumns : 1;
            }
            return column;
        }

        private void InsertIndent()
        {
            int caret = SelectionStart;
            string code = Text;
            int column = CountColumns(code, LineStart(code, caret), caret);
            SelectedText = new string(' ', TabColumns - column % TabColumns);
        }

        private void InsertIndentedLine()
        {
            string code = Text;
            int start = SelectionStart;
            int end = start + SelectionLength;
            int first = LineStart(code, start);
            int indent = LeadingIndent(code, first, start);
            int previous = start - 1;
            while (previous >= first && (code[previous] == ' ' || code[previous] == '\t'))
            {
                previous--;
            }
            char close = previous >= first ? ClosingBracket(code[previous]) : '\0';
            bool opensBlock = close != '\0' && IsCodeAt(code, previous);
            if (indent == 0)
            {
                indent = BlockIndentAt(code, opensBlock ? previous : start);
            }
            if (opensBlock)
            {
                while (end < code.Length && (code[end] == ' ' || code[end] == '\t'))
                {
                    end++;
                }
                if (end < code.Length && code[end] == close && IsCodeAt(code, end))
                {
                    if (!CanReplace(end - start, 2 + 2 * indent + TabColumns)) return;
                    Select(start, end - start);
                    SelectedText = "\n" + new string(' ', indent + TabColumns) + "\n" + new string(' ', indent);
                    if (!ReadOnly)
                    {
                        Select(start + 1 + indent + TabColumns, 0);
                    }
                    return;
                }
            }
            SelectedText = "\n" + new string(' ', opensBlock ? indent + TabColumns : indent);
        }

        private static int LeadingIndent(string code, int first, int end)
        {
            int leading = first;
            while (leading < end && (code[leading] == ' ' || code[leading] == '\t'))
            {
                leading++;
            }
            return CountColumns(code, first, leading);
        }

        private static int BlockIndentAt(string code, int position)
        {
            var openings = new Stack<int>();
            foreach (Match token in Tokens.Matches(code))
            {
                if (token.Index >= position)
                {
                    break;
                }
                if (!token.Groups["brace"].Success)
                {
                    continue;
                }
                if (token.Value[0] == '{')
                {
                    openings.Push(token.Index);
                }
                else if (openings.Count > 0)
                {
                    openings.Pop();
                }
            }
            if (openings.Count == 0)
            {
                return 0;
            }

            int opening = openings.Peek();
            return Math.Max(LeadingIndent(code, LineStart(code, opening), opening) + TabColumns,
                openings.Count * TabColumns);
        }

        private bool TryCompleteDelimiter(char key)
        {
            bool quote = key == '"' || key == '\'';
            char close = quote ? key : ClosingBracket(key);
            bool isCloser = key == ')' || key == ']' || key == '}';
            if (close == '\0' && !isCloser)
            {
                return false;
            }

            string code = Text;
            int start = SelectionStart;
            int length = SelectionLength;
            bool inCode = IsCodeAt(code, start);
            if (length == 0 && start < code.Length && code[start] == key
                && (isCloser && inCode || quote && IsClosingQuote(code, start)))
            {
                Select(start + 1, 0);
                return true;
            }
            if (!inCode || close == '\0' || (key == '\'' && start > 0 && char.IsDigit(code[start - 1])))
            {
                return false;
            }

            if (!CanReplace(0, 2)) return true;
            SelectedText = key + SelectedText + close;
            if (!ReadOnly)
            {
                Select(start + 1, length);
            }
            return true;
        }

        private static char ClosingBracket(char opening) => opening switch
        {
            '(' => ')',
            '[' => ']',
            '{' => '}',
            _ => '\0',
        };

        private static bool IsCodeAt(string code, int index)
        {
            foreach (Match token in Tokens.Matches(code))
            {
                if (token.Index >= index)
                {
                    break;
                }
                int end = token.Index + token.Length;
                if (token.Groups["comment"].Success
                    && (index < end || (index == end && (!token.Value.EndsWith("*/", StringComparison.Ordinal)
                        || token.Value.StartsWith("//", StringComparison.Ordinal)))))
                {
                    return false;
                }
                if ((token.Groups["literal"].Success || token.Groups["header"].Success) &&
                    (index < end || (index == end && token.Groups["unfinished"].Success)))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsClosingQuote(string code, int index)
        {
            foreach (Match token in Tokens.Matches(code))
            {
                if (token.Index >= index)
                {
                    break;
                }
                if (token.Index + token.Length == index + 1 && token.Groups["literal"].Success
                    && !token.Groups["unfinished"].Success)
                {
                    return true;
                }
            }
            return false;
        }

        private void PasteText()
        {
            if (ReadOnly) return;
            string text;
            try { text = Clipboard.GetText(TextDataFormat.UnicodeText); }
            catch (ExternalException) { return; } // Clipboard is busy.
            // Check and insert the same text, so native paste cannot truncate a replacement.
            if (text.Length != 0) SelectedText = text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _highlightTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
