using System;
using System.IO;
using System.Linq;
using System.Text;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    // RichEdit indexes LF-normalized text. Keep disk bytes separately for exact conflict checks.
    internal sealed class SourceDocument
    {
        public const int Limit = 524288;
        private const int ByteLimit = 4 * 1024 * 1024;
        private const string Patterns = "*.cpp;*.cc;*.c;*.cxx;*.h;*.hpp;*.hxx;*.inl;*.txt";
        private readonly byte[] _bytes;
        private readonly Encoding _encoding;
        private readonly string _terminators;
        private readonly char _defaultEnding;
        public string? FilePath { get; }
        public string Content { get; }
        public string Format { get; }
        public static string Filter => Choose("C/C++ 源码和文本", "C/C++ source and text") +
            "|" + Patterns + "|C++|*.cpp|TXT|*.txt";

        private static void CheckPath(string path)
        {
            if (!Patterns.Split(';').Contains("*" + Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                throw new FormatException(Choose("请选择 C/C++ 源码或文本文件。", "Choose a C/C++ source or text file."));
        }

        public static void Validate(string value)
        {
            if (value.Length > Limit)
                throw new FormatException(Choose("代码长度不能超过 524,288 个字符。", "Limit of 524,288 characters exceeded."));
            if (value.IndexOf('\0') >= 0)
                throw new FormatException(Choose("无法编辑含空字符的文件。", "Cannot edit files containing null characters."));
            for (int index = 0; index < value.Length; index++)
            {
                if (!char.IsSurrogate(value[index])) continue;
                if (!char.IsSurrogatePair(value, index))
                    throw new FormatException(Choose("代码中有不完整的 Unicode 字符。", "The code contains an incomplete Unicode character."));
                index++;
            }
        }

        public static SourceDocument Empty() => new SourceDocument(null, Array.Empty<byte>(), new UTF8Encoding(false, true));

        private SourceDocument(string? path, byte[] bytes, Encoding encoding)
        {
            FilePath = path;
            _bytes = bytes;
            _encoding = encoding;
            int offset = encoding.GetPreamble().Length;
            string raw = encoding.GetString(bytes, offset, bytes.Length - offset);
            Content = CppFlowProject.NormalizeCode(raw);
            Validate(Content);
            var endings = new StringBuilder();
            int crlf = 0, lf = 0, cr = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == '\n') { endings.Append('L'); lf++; }
                else if (raw[i] == '\r')
                {
                    if (i + 1 < raw.Length && raw[i + 1] == '\n') { endings.Append('B'); i++; crlf++; }
                    else { endings.Append('R'); cr++; }
                }
            }
            _terminators = endings.ToString();
            _defaultEnding = lf > crlf && lf >= cr ? 'L' : cr > crlf && cr > lf ? 'R' : 'B';
            string ending = Math.Max(crlf, Math.Max(cr, lf)) != endings.Length
                ? Choose("混合换行", "Mixed endings") : _defaultEnding == 'L' ? "LF" : _defaultEnding == 'R' ? "CR" : "CRLF";
            Format = encoding.WebName.ToUpperInvariant() + (offset == 0 ? "" : " BOM") + " · " + ending;
        }

        private static byte[] Read(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(Choose("请打开源文件本身。", "Open the original source file instead of a link."));
            using var input = File.OpenRead(path);
            if (input.Length > ByteLimit)
                throw new FormatException(Choose("文件超过 4 MB。", "File exceeds 4 MB."));
            using var reader = new BinaryReader(input);
            return reader.ReadBytes((int)input.Length);
        }

        public static SourceDocument Load(string path, bool gb18030)
        {
            CheckPath(path);
            byte[] data = Read(path);
            bool Has(params byte[] prefix) => data.Length >= prefix.Length && data.Take(prefix.Length).SequenceEqual(prefix);
            Encoding encoding;
            if (Has(0xff, 0xfe, 0, 0) || Has(0, 0, 0xfe, 0xff))
                throw new FormatException(Choose("暂不支持 UTF-32。", "UTF-32 is not supported."));
            if (Has(0xef, 0xbb, 0xbf)) encoding = new UTF8Encoding(true, true);
            else if (Has(0xff, 0xfe)) encoding = new UnicodeEncoding(false, true, true);
            else if (Has(0xfe, 0xff)) encoding = new UnicodeEncoding(true, true, true);
            else if (gb18030) encoding = Encoding.GetEncoding(54936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            else encoding = new UTF8Encoding(false, true);
            try { return new SourceDocument(path, data, encoding); }
            catch (DecoderFallbackException error)
            {
                throw new FormatException(Choose("无法解码。请检查文件编码，或切换打开编码后重试。",
                    "Decoding failed. Verify the file or select a different encoding and open it again."), error);
            }
        }

        // Preserve both unchanged ends when edits add or remove lines. New middle lines
        // use the most frequent ending, while edited lines reuse their original ending.
        private string ToDisk(string text)
        {
            int prefix = 0, suffix = 0;
            int shorter = Math.Min(Content.Length, text.Length);
            for (int i = 0; i < shorter && Content[i] == text[i]; i++)
                if (text[i] == '\n') prefix++;
            int count = text.Count(c => c == '\n');
            int available = Math.Min(_terminators.Length, count) - prefix;
            for (int i = 1; i <= shorter && suffix < available && Content[Content.Length - i] == text[text.Length - i]; i++)
                if (text[text.Length - i] == '\n') suffix++;
            int row = 0;
            var result = new StringBuilder(text.Length + count);
            foreach (char ch in text)
            {
                if (ch != '\n') { result.Append(ch); continue; }
                char kind = row >= count - suffix ? _terminators[_terminators.Length + row - count]
                    : row < _terminators.Length - suffix ? _terminators[row] : _defaultEnding;
                // Deleting a row between a CR and LF must not collapse two terminators into one.
                if (kind == 'L' && result.Length != 0 && result[result.Length - 1] == '\r') kind = 'B';
                result.Append(kind == 'L' ? "\n" : kind == 'R' ? "\r" : "\r\n");
                row++;
            }
            return result.ToString();
        }

        public SourceDocument Save(string text) => Write(FilePath ?? throw new InvalidOperationException(), text, true);
        public SourceDocument SaveAs(string path, string text) => Write(path, text, false);

        private SourceDocument Write(string path, string text, bool replace)
        {
            CheckPath(path);
            text = CppFlowProject.NormalizeCode(text);
            Validate(text);
            byte[] data = text == Content ? _bytes : _encoding.GetPreamble().Concat(_encoding.GetBytes(ToDisk(text))).ToArray();
            var updated = new SourceDocument(path, data, _encoding);
            if (updated.Content != text)
                throw new FormatException(Choose("当前编码或换行无法完整保存内容。", "The current encoding or line endings cannot preserve this text."));
            ToolFile.Write(path, Path.GetExtension(path), replace, stream =>
            {
                stream.Write(data, 0, data.Length);
                if (replace && (!File.Exists(path) || !_bytes.SequenceEqual(Read(path))))
                    throw new IOException(Choose("文件已被其他程序修改或移走。请另存为新文件。",
                        "The source changed or moved. Use Save as to keep your edits."));
            });
            return updated;
        }
    }
}
