using System;
using System.IO;
using System.Runtime.Serialization;
using System.Security;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    internal static class ToolFile
    {
        // DataContractJsonSerializer on .NET Framework does not consume an editor's UTF-8 signature.
        public static void SkipUtf8Bom(Stream stream)
        {
            long start = stream.Position;
            if (stream.ReadByte() != 0xef || stream.ReadByte() != 0xbb || stream.ReadByte() != 0xbf)
                stream.Position = start;
        }

        internal static void Write(string path, string extension, bool allowReplace, Action<Stream> write)
        {
            if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Choose("文件扩展名应为 ", "Use a file ending in ") + extension);
            bool exists = File.Exists(path);
            if (exists && !allowReplace)
                throw new IOException(Choose("该文件已存在，请使用新文件名。", "This file exists. Choose a new name."));
            string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    write(stream);
                    stream.Flush(true);
                }
                if (exists) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                created = false;
            }
            finally { if (created) File.Delete(temporary); }
        }

        public static void SaveText(string path, string extension, string contents, bool allowReplace = true)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(contents);
            Write(path, extension, allowReplace, file => file.Write(bytes, 0, bytes.Length));
        }

        public static bool Try(Control owner, Action run)
        {
            try { run(); return true; }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is SecurityException ||
                e is UnauthorizedAccessException || e is ArgumentException || e is SerializationException ||
                e is XmlException || e is NotSupportedException || e is FormatException)
            {
                string message = e is SerializationException || e is XmlException
                    ? Choose("无法读取文件，请检查格式和版本。", "Cannot read this file. Check the format and version.") : e.Message;
                MessageBox.Show(owner, message, Choose("文件操作失败", "File operation failed"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
    }
}
