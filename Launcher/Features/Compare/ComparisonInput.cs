using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    // Only inspect the files used by a saved project. Never follow paths from legacy settings.
    internal sealed class ComparisonInput
    {
        private const int FileLimit = 32 * 1024 * 1024;
        private const int TotalLimit = 128 * 1024 * 1024;
        private static readonly string[] Designs = { ".ermgraph", ".ermquiz" };

        [DataContract]
        private sealed class Header
        {
            [DataMember] public int Version { get; set; }
            [DataMember] public ProjectMode Mode { get; set; }
            [DataMember] public bool HasFlowFile { get; set; }
        }

        public string FileName { get; }
        public LauncherProject Project { get; }
        public Dictionary<string, string> SourceHashes { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public Dictionary<string, string> DesignHashes { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        private ComparisonInput(string file, LauncherProject project)
        {
            FileName = Path.GetFileName(file);
            Project = project;
        }

        private static bool ValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return false;
            string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$") return false;
            return !(device.Length == 4 &&
                (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)) &&
                "0123456789¹²³".Contains(device[3]));
        }

        private static FileStream Open(string path)
        {
            var dirs = new Stack<DirectoryInfo>();
            for (var d = new FileInfo(path).Directory; d != null; d = d.Parent) dirs.Push(d);
            if (dirs.Any(dir => (File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0) ||
                (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException(Choose("请选择不含链接的普通项目文件。", "Select regular project files without links."));
            var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length <= FileLimit) return input;
            input.Dispose();
            throw new InvalidDataException(Choose("文件超过 32 MiB。", "File exceeds 32 MiB.") + " " + path);
        }

        public static ComparisonInput Read(string projectFile, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(projectFile) || projectFile.Length < 3 || projectFile[1] != ':' ||
                (projectFile[2] != '\\' && projectFile[2] != '/') || !char.IsLetter(projectFile[0]) ||
                !projectFile.EndsWith(LauncherProject.FileExtension, StringComparison.OrdinalIgnoreCase) ||
                !projectFile.Substring(3).Split('\\', '/').All(ValidName))
                throw new InvalidDataException(Choose("请选择本地 .ermproj 项目文件。", "Select a local .ermproj project file."));

            string file = Path.GetFullPath(projectFile);
            string directory = Path.GetDirectoryName(file)!;
            // Hold read locks while the launcher's normal reader reopens the same bounded files.
            using var settings = Open(file);
            var header = new DataContractJsonSerializer(typeof(Header)).ReadObject(settings) as Header ??
                throw new InvalidDataException(UiStrings.InvalidProjectData);
            bool hasCode = header.Version == 3 && (header.HasFlowFile || header.Mode == ProjectMode.CppFlow);
            using var code = hasCode ? Open(Path.Combine(directory, CppFlowProject.FlowFile)) : null;
            var project = LauncherProject.Load(file);
            if (project.Popups.Count > 1000)
                throw new InvalidDataException(Choose("项目弹窗数超过 1,000 项。", "Project exceeds 1,000 popups."));
            var input = new ComparisonInput(file, project);
            long total = settings.Length + (code?.Length ?? 0);
            using var sha = SHA256.Create();
            void Include(Dictionary<string, string> hashes, string name, Stream stream)
            {
                total += stream.Length;
                if (total > TotalLimit) throw new InvalidDataException(Choose("项目超过 128 MiB。", "Project exceeds 128 MiB."));
                token.ThrowIfCancellationRequested();
                hashes.Add(name, Convert.ToBase64String(sha.ComputeHash(stream)));
            }

            void Optional(string path, Dictionary<string, string> hashes, string key)
            {
                try
                {
                    using var data = Open(path);
                    Include(hashes, key, data);
                }
                catch (FileNotFoundException) { }
            }
            if (code != null)
                Optional(Path.Combine(directory, "PopupFlow.h"), input.SourceHashes, "PopupFlow.h");
            if (project.UsesProjectFolder && project.Mode == ProjectMode.CppFlow)
                foreach (string extension in Designs)
                    Optional(Path.ChangeExtension(file, extension), input.DesignHashes, extension);

            if (project.PackagePath is string package)
            {
                foreach (string name in CppFlowProject.GetPackageFileNames())
                {
                    string key = name.Replace('/', '\\');
                    using var data = Open(Path.Combine(package, key));
                    Include(input.SourceHashes, key, data);
                }
            }
            else if (project.FlowPackage != null)
            {
                foreach (var item in project.FlowPackage)
                {
                    if (item.Value == null) throw new InvalidDataException(UiStrings.InvalidProjectData);
                    using var data = new MemoryStream(Convert.FromBase64String(item.Value));
                    Include(input.SourceHashes, item.Key.Replace('/', '\\'), data);
                }
            }
            token.ThrowIfCancellationRequested();
            return input;
        }
    }
}
