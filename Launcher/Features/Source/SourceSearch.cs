using System;
using System.Text;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal sealed class SourceSearch
    {
        private readonly string _query;
        private readonly StringComparison _comparison;
        private readonly bool _word;

        public SourceSearch(string query, bool matchCase, bool word)
        {
            if (query.Length == 0) throw new FormatException(Choose("请输入要查找的文本。", "Enter text to find."));
            _query = query;
            _comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            _word = word;
        }

        private static bool Identifier(char c) => c == '_' || char.IsLetterOrDigit(c);

        public bool Matches(string text, int start, int length)
        {
            int end = start + length;
            return length == _query.Length && start >= 0 && end <= text.Length &&
                string.Compare(text, start, _query, 0, length, _comparison) == 0 &&
                (!_word || ((start == 0 || !Identifier(text[start - 1])) && (end == text.Length || !Identifier(text[end]))));
        }

        private int Next(string text, int start)
        {
            int match;
            while ((match = text.IndexOf(_query, start, _comparison)) >= 0)
            {
                if (!_word || Matches(text, match, _query.Length)) return match;
                start = match + 1;
            }
            return -1;
        }

        private int Previous(string text, int end)
        {
            while (end >= _query.Length)
            {
                int match = text.LastIndexOf(_query, end - 1, end, _comparison);
                if (match < 0 || !_word || Matches(text, match, _query.Length)) return match;
                end = match + _query.Length - 1;
            }
            return -1;
        }

        public int Find(string text, int start, int length, bool reverse)
        {
            int match = reverse ? Previous(text, start) : Next(text, start + length);
            return match >= 0 ? match : reverse ? Previous(text, text.Length) : Next(text, 0);
        }

        public string ReplaceAll(string text, string replacement, out int count)
        {
            int offset = 0;
            count = 0;
            var result = new StringBuilder(text.Length);
            int match;
            while ((match = Next(text, offset)) >= 0)
            {
                if ((long)result.Length + match - offset + replacement.Length > SourceDocument.Limit)
                    throw new FormatException(Choose("替换后超过 524,288 字符，未作修改。",
                        "Replacement would exceed 524,288 characters. No changes made."));
                result.Append(text, offset, match - offset).Append(replacement);
                count++;
                offset = match + _query.Length;
            }
            string output = result.Append(text, offset, text.Length - offset).ToString();
            SourceDocument.Validate(output);
            return output;
        }
    }
}
