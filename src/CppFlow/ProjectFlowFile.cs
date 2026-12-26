using System;
using System.IO;
using System.Text;

namespace ErrorReportLauncher
{
    // The editor uses LF internally. Keep the project's encoding, BOM and newline style
    // when replacing the file, including files saved by older versions of Notepad.
    internal sealed class ProjectFlowFile
    {
        private readonly Encoding _encoding;
        private readonly string _newline;
        internal string Code { get; }

        private ProjectFlowFile(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(UiStrings.FlowFileLink);
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            // Detect the BOM before decoding the body. StreamReader's BOM detection
            // replaces the strict decoder, so explicitly decode the detected format.
            var prefix = new byte[4];
            int count = input.Read(prefix, 0, prefix.Length);
            if (count >= 4 && BitConverter.ToUInt32(prefix, 0) == 0x0000feff)
                _encoding = new UTF32Encoding(false, true, true);
            else if (count >= 4 && BitConverter.ToUInt32(prefix, 0) == 0xfffe0000)
                _encoding = new UTF32Encoding(true, true, true);
            else if (count >= 2 && prefix[0] == 0xff && prefix[1] == 0xfe)
                _encoding = new UnicodeEncoding(false, true, true);
            else if (count >= 2 && prefix[0] == 0xfe && prefix[1] == 0xff)
                _encoding = new UnicodeEncoding(true, true, true);
            else
                _encoding = new UTF8Encoding(count >= 3 && prefix[0] == 0xef && prefix[1] == 0xbb && prefix[2] == 0xbf, true);
            // Let the strict reader consume exactly one preamble.
            input.Position = 0;
            using var body = new StreamReader(input, _encoding, detectEncodingFromByteOrderMarks: false);
            string raw = body.ReadToEnd();
            if (raw.IndexOf('\0') >= 0) throw new InvalidDataException(UiStrings.Utf8SourceRequired);
            _newline = raw.Contains("\r\n") ? "\r\n" : raw.Contains("\r") ? "\r" : "\n";
            Code = CppFlowProject.NormalizeCode(raw);
        }

        internal static ProjectFlowFile Read(string path) => new ProjectFlowFile(path);

        internal static void Write(string path, string code, ProjectFlowFile? expected)
        {
            string pending = Path.Combine(Path.GetDirectoryName(path)!, ".flow-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                string text = expected == null ? code : code.Replace("\n", expected._newline);
                File.WriteAllText(pending, text, expected?._encoding ?? new UTF8Encoding(false, true));
                if (expected == null)
                {
                    // Recreate a missing flow.cpp only after confirmation. Never replace a returning file.
                    File.Move(pending, path);
                    return;
                }
                using var guard = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var current = Read(path);
                if (current.Code != expected.Code || current._newline != expected._newline ||
                    current._encoding.CodePage != expected._encoding.CodePage ||
                    current._encoding.GetPreamble().Length != expected._encoding.GetPreamble().Length)
                    throw new IOException(UiStrings.FlowSourceConflict);
                File.Replace(pending, path, null);
            }
            finally { File.Delete(pending); }
        }
    }
}
