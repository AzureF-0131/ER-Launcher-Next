using System;
using System.IO;

namespace ErrorReportLauncher
{
    internal static class NativePopupLibrary
    {
        public const string FileName = "ErrorReportMain.dll";

        public static string? Find(string baseDirectory)
        {
            string local = Path.Combine(baseDirectory, FileName);
            if (File.Exists(local)) return local;

            // Allow running from a local build when the native project was built afterwards.
            for (DirectoryInfo? root = new DirectoryInfo(baseDirectory); root != null; root = root.Parent)
            {
                if (!File.Exists(Path.Combine(root.FullName, "ERLauncherNext.csproj"))) continue;

                foreach (string configuration in new[] { "Release", "Debug" })
                {
                    string path = Path.Combine(root.FullName, "native", "bin", "x64", configuration, FileName);
                    if (File.Exists(path)) return path;
                }
                break;
            }
            return null;
        }

        public static bool IsX64(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 0x40)
                {
                    return false;
                }

                stream.Seek(0x3C, SeekOrigin.Begin);
                int peOffset = reader.ReadInt32();
                if (peOffset <= 0 || peOffset + 6 > stream.Length)
                {
                    return false;
                }

                stream.Seek(peOffset, SeekOrigin.Begin);
                if (reader.ReadUInt32() != 0x00004550)
                {
                    return false;
                }

                return reader.ReadUInt16() == 0x8664;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
