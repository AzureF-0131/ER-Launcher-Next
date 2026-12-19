using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ErrorReportLauncher
{
    internal sealed class CppPopupRename
    {
        public string OriginalCode { get; }
        public string UpdatedCode { get; }
        public int CallCount { get; }
        public IReadOnlyList<int> Lines { get; }

        private CppPopupRename(string originalCode, string updatedCode, int callCount, List<int> lines)
        {
            OriginalCode = originalCode;
            UpdatedCode = updatedCode;
            CallCount = callCount;
            Lines = lines;
        }

        public static CppPopupRename Create(string code, string oldName, string newName)
        {
            var tokens = new List<Match>();
            int directiveEnd = -1;
            foreach (Match token in CppCodeEditor.Tokenize(code))
            {
                if (token.Index < directiveEnd)
                {
                    if (token.Index + token.Length > directiveEnd)
                    {
                        directiveEnd = EndOfDirective(code, token.Index + token.Length);
                    }
                    continue;
                }
                if (token.Groups["comment"].Success) continue;
                if (token.Groups["directive"].Success || token.Value == "#")
                {
                    // Keep the directive as a boundary, and skip its macro body and continuations.
                    directiveEnd = EndOfDirective(code, token.Index + token.Length);
                }
                tokens.Add(token);
            }

            var lines = new List<int>();
            var updated = new StringBuilder();
            int copyFrom = 0;
            int line = 1;
            int scanned = 0;
            int calls = 0;
            foreach (Match argument in PopupArguments(tokens))
            {
                int nameStart = LiteralNameStart(argument, oldName);
                if (nameStart < 0) continue;
                while (scanned < nameStart)
                {
                    if (code[scanned++] == '\n') line++;
                }
                if (lines.Count == 0 || lines[lines.Count - 1] != line) lines.Add(line);
                updated.Append(code, copyFrom, nameStart - copyFrom).Append(newName);
                copyFrom = nameStart + oldName.Length;
                calls++;
            }
            string updatedCode = calls == 0 ? code : updated.Append(code, copyFrom, code.Length - copyFrom).ToString();
            return new CppPopupRename(code, updatedCode, calls, lines);
        }

        private static IEnumerable<Match> PopupArguments(List<Match> tokens)
        {
            var scopes = new Stack<bool>();
            bool shadowed = false;
            bool parameterShadows = false;
            for (int index = 0; index + 3 < tokens.Count; index++)
            {
                // Follow block-local declarations. Parameters and lambda captures bind in the
                // following body, whereas a forward declaration ends at its semicolon.
                switch (tokens[index].Value)
                {
                    case "{":
                        scopes.Push(shadowed);
                        shadowed |= parameterShadows;
                        parameterShadows = false;
                        continue;
                    case "[":
                    case "(":
                        // A function pointer declarator binds in the enclosing scope.
                        if (tokens[index].Value == "(" && index > 0 && index + 4 < tokens.Count && scopes.Count > 0 &&
                            tokens[index + 1].Value is "*" or "&" && tokens[index + 2].Value == "show" &&
                            tokens[index + 3].Value == ")" && tokens[index + 4].Value == "(" &&
                            IsTypeCandidate(tokens[index - 1])) shadowed = true;
                        scopes.Push(shadowed);
                        continue;
                    case ")":
                    case "]":
                        bool outer = scopes.Count > 0 && scopes.Pop();
                        parameterShadows |= shadowed && !outer;
                        shadowed = outer;
                        continue;
                    case "}":
                        shadowed = scopes.Count > 0 && scopes.Pop();
                        parameterShadows = false;
                        continue;
                    case ";":
                        parameterShadows = false;
                        continue;
                    case "show":
                        break;
                    default:
                        continue;
                }

                // A using-declaration can import another show or restore ::show.
                if (index >= 2 && tokens[index - 1].Value == "::" && tokens[index + 1].Value == ";")
                {
                    int start = index - 2;
                    while (start >= 0 && (tokens[start].Value == "::" ||
                        (tokens[start].Groups["word"].Success && tokens[start].Value != "using"))) start--;
                    if (start >= 0 && tokens[start].Value == "using") shadowed = start != index - 2;
                    continue;
                }
                if (IsDeclaration(tokens, index))
                {
                    if (scopes.Count > 0) shadowed = true;
                    continue;
                }
                if ((shadowed || parameterShadows) && (index == 0 || tokens[index - 1].Value != "::")) continue;
                if (tokens[index + 1].Value == "(" && tokens[index + 3].Value == ")" &&
                    IsPopupCall(tokens, index)) yield return tokens[index + 2];
            }
        }

        public string PreviewLines()
        {
            int line = 1;
            int start = 0;
            var preview = new StringBuilder();
            foreach (int changedLine in Lines)
            {
                while (line < changedLine)
                {
                    start = UpdatedCode.IndexOf('\n', start) + 1;
                    line++;
                }
                int end = UpdatedCode.IndexOf('\n', start);
                if (end < 0) end = UpdatedCode.Length;
                preview.Append(changedLine.ToString(CultureInfo.CurrentCulture)).Append(" | ")
                    .Append(UpdatedCode, start, end - start).AppendLine();
            }
            return preview.ToString();
        }

        // show takes std::string_view. C++17 ordinary and u8 literals are narrow, including
        // their raw forms. Replace only the name, preserving any prefix and raw delimiter.
        private static int LiteralNameStart(Match token, string name)
        {
            if (!token.Groups["literal"].Success || token.Groups["unfinished"].Success) return -1;
            string value = token.Value;
            int prefix = value.StartsWith("u8", StringComparison.Ordinal) ? 2 : 0;
            Group delimiter = token.Groups["delimiter"];
            int start = prefix + 1;
            int suffix = 1;
            if (delimiter.Success && value[prefix] == 'R')
            {
                start = prefix + 3 + delimiter.Length;
                suffix = delimiter.Length + 2;
            }
            else if (value[prefix] != '"') return -1;
            return value.Length == start + name.Length + suffix &&
                string.CompareOrdinal(value, start, name, 0, name.Length) == 0 ? token.Index + start : -1;
        }

        private static bool IsDeclaration(List<Match> tokens, int index)
        {
            if (index == 0) return false;
            Match previous = tokens[index - 1];
            string next = tokens[index + 1].Value;
            if (previous.Value is "[" or "," && next == "=") return true;
            if (next is not ("(" or "=" or "{" or ";" or ")" or "," or ":")) return false;
            if (next != "(")
            {
                int before = index - 1;
                while (before > 0 && tokens[before].Value is "*" or "&") before--;
                previous = tokens[before];
                if (previous.Value == ">") return true;
            }
            return IsTypeCandidate(previous);
        }

        private static bool IsTypeCandidate(Match previous) =>
            previous.Groups["word"].Success && previous.Value is not
                ("return" or "co_return" or "co_yield" or "co_await" or "else" or "throw" or "case" or "do" or
                 "sizeof" or "not" or "and" or "or" or "xor" or "bitand" or "bitor" or "compl");

        private static bool IsPopupCall(List<Match> tokens, int index)
        {
            if (index == 0) return true;
            if (tokens[index - 1].Value is "." or "->" or "~" or "\\") return false;
            if (index == 1 || tokens[index - 1].Value != "::") return true;

            Match beforeScope = tokens[index - 2];
            // A global ::show is valid after control-flow keywords and punctuation.
            if (beforeScope.Value is "return" or "co_return" or "co_yield" or "co_await" or "else" or "throw") return true;
            if (beforeScope.Value is "]" or ">" or "\\") return false;
            if (beforeScope.Value == ")")
            {
                int depth = 1;
                for (int i = index - 3; i >= 1; i--)
                {
                    if (tokens[i].Value == ")") depth++;
                    if (tokens[i].Value == "(" && --depth == 0) return tokens[i - 1].Value != "decltype";
                }
            }
            return !beforeScope.Groups["word"].Success;
        }

        private static int EndOfDirective(string code, int start)
        {
            while (true)
            {
                int end = code.IndexOf('\n', start);
                if (end < 0) return code.Length;
                int last = end > 0 && code[end - 1] == '\r' ? end - 2 : end - 1;
                if (last < 0 || code[last] != '\\') return end;
                start = end + 1;
            }
        }
    }
}
