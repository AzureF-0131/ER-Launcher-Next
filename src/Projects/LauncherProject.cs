using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ErrorReportLauncher
{
    internal enum ProjectMode { Sequential = 1, CppFlow = 2 }

    [DataContract]
    internal sealed class LauncherProject
    {
        private const int CurrentVersion = 3;
        private const string PackageFolder = "cpp-source";
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        public const string Extension = "ermproj";
        public const string FileExtension = "." + Extension;
        public static string Filter => UiStrings.ProjectFileFilterPrefix + FileExtension + ")|*" + FileExtension;

        [DataMember(IsRequired = true)] public int Version { get; private set; } = CurrentVersion;
        [DataMember(IsRequired = true)] public List<PopupDefinition> Popups { get; set; } = new List<PopupDefinition>();
        [DataMember(IsRequired = true)] public string LogFolder { get; set; } = string.Empty;
        [DataMember(IsRequired = true)] public bool UseRuntimeFolder { get; set; }
        [DataMember] public ProjectMode Mode { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? ExecutableIcon { get; set; }
        [DataMember(Name = "CppFlowSelected", EmitDefaultValue = false)] private bool? LegacyCppFlowSelected { get; set; }

        [DataMember(EmitDefaultValue = false)] private bool HasFlowFile { get; set; }
        [DataMember(EmitDefaultValue = false)] private string? SourceFolder { get; set; }
        [DataMember(Name = "FlowCode", EmitDefaultValue = false)] private string? LegacyCode { get; set; }
        [DataMember(Name = "FlowSourcePath", EmitDefaultValue = false)] private string? LegacySource { get; set; }
        [DataMember(Name = "FlowPackage", EmitDefaultValue = false)] private Dictionary<string, string>? LegacyPackage { get; set; }

        public bool UsesProjectFolder => Version == CurrentVersion;
        public string? FlowCode { get; set; }
        public string? FlowSourcePath { get; private set; }
        public string? PackagePath { get; set; }
        public Dictionary<string, string>? FlowPackage { get; set; }
        private byte[]? _savedSettings;

        internal string? SettingsFingerprint
        {
            get
            {
                if (_savedSettings is null) return null;
                using SHA256 hash = SHA256.Create();
                return Convert.ToBase64String(hash.ComputeHash(_savedSettings));
            }
        }

        private static DataContractJsonSerializer CreateSerializer() => new DataContractJsonSerializer(
            typeof(LauncherProject), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

        public static LauncherProject Load(string path)
        {
            byte[] settings = File.ReadAllBytes(path);
            using var file = new MemoryStream(settings);
            var project = CreateSerializer().ReadObject(file) as LauncherProject;
            if (project is null || project.Version < 1 || project.Version > CurrentVersion)
            {
                throw new InvalidDataException(UiStrings.UnsupportedProjectVersion);
            }
            if (project.Version == 1)
            {
                project.Mode = project.LegacyCppFlowSelected switch
                {
                    true => ProjectMode.CppFlow,
                    false => ProjectMode.Sequential,
                    _ => default,
                };
            }
            project.ValidateSettings();
            if (project.UsesProjectFolder)
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
                if (project.HasFlowFile || project.Mode == ProjectMode.CppFlow)
                {
                    project.FlowSourcePath = Path.Combine(directory, CppFlowProject.FlowFile);
                    project.FlowCode = CppFlowProject.ReadCode(project.FlowSourcePath);
                }
                if (project.SourceFolder is string sourceFolder)
                {
                    if (!Regex.IsMatch(sourceFolder, @"\Acpp-source(?:-[0-9]+)?\z"))
                    {
                        throw new InvalidDataException(UiStrings.InvalidCppPackageFolder);
                    }
                    project.PackagePath = Path.Combine(directory, sourceFolder);
                }
            }
            else
            {
                if (project.LegacyCode is null && (project.LegacySource is not null || project.LegacyPackage is not null))
                {
                    throw new InvalidDataException(UiStrings.MissingLegacyFlowSource);
                }
                project.FlowCode = project.LegacyCode;
                project.FlowSourcePath = project.LegacySource;
                project.FlowPackage = project.LegacyPackage;
            }
            project._savedSettings = settings;
            return project;
        }

        internal void ValidateSettings()
        {
            if (!Enum.IsDefined(typeof(ProjectMode), Mode) || LogFolder is null ||
                Popups is null || Popups.Any(popup => !IsValidPopup(popup)))
            {
                throw new InvalidDataException(UiStrings.InvalidProjectData);
            }
            if (ExecutableIcon is string executableIcon) IconFile.Parse(executableIcon);
            foreach (string icon in Popups.Select(popup => popup.CustomIcon).OfType<string>().Distinct())
            {
                using var preview = IconFile.CreatePreview(icon);
            }
        }

        public string SaveNewFolder(string selectedPath)
        {
            string selected = Path.GetFullPath(selectedPath);
            string parent = Path.GetDirectoryName(selected)!;
            string name = Path.GetFileNameWithoutExtension(selected);
            string directory = Path.Combine(parent, name);
            if (Directory.Exists(directory) || File.Exists(directory))
            {
                throw new IOException(UiStrings.ProjectFolderExistsPrefix + directory);
            }
            string pending = TemporaryPath(parent);
            Directory.CreateDirectory(pending);
            try
            {
                if (FlowCode is string code)
                {
                    File.WriteAllText(Path.Combine(pending, CppFlowProject.FlowFile), code, Utf8);
                    CppFlowProject.WriteReferenceHeader(pending);
                }
                SourceFolder = SavePackage(pending, null);
                byte[] settings = SerializeSettings();
                string filename = name + FileExtension;
                File.WriteAllBytes(Path.Combine(pending, filename), settings);
                Directory.Move(pending, directory);
                UseSavedLocation(directory, settings);
                return Path.Combine(directory, filename);
            }
            finally
            {
                if (Directory.Exists(pending))
                {
                    Directory.Delete(pending, recursive: true);
                }
            }
        }

        public void SaveInFolder(string path, LauncherProject previous, string? flowBaseline)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            if (previous._savedSettings is null || !File.ReadAllBytes(path).SequenceEqual(previous._savedSettings))
            {
                throw new IOException(UiStrings.ProjectChangedOnDisk);
            }
            string flow = Path.Combine(directory, CppFlowProject.FlowFile);
            string? diskCode = FlowCode is not null && File.Exists(flow) ? CppFlowProject.ReadCode(flow) : null;
            if (FlowCode is string draft)
            {
                FlowCode = CppFlowProject.ResolveProjectCode(draft, flowBaseline, diskCode);
            }

            SourceFolder = SavePackage(directory, previous);
            byte[] settings = SerializeSettings();
            string? flowBackup = FlowCode is not null && FlowCode != diskCode && diskCode is not null ? TemporaryPath(directory) : null;
            bool wroteFlow = FlowCode is not null && FlowCode != diskCode;
            if (wroteFlow)
            {
                ReplaceFile(flow, Utf8.GetBytes(FlowCode!), diskCode is not null, flowBackup);
            }
            try
            {
                ReplaceFile(path, settings, replace: true, backup: null);
            }
            catch
            {
                if (wroteFlow && File.Exists(flow) && CppFlowProject.ReadCode(flow) == FlowCode)
                {
                    if (flowBackup is null)
                    {
                        File.Delete(flow);
                    }
                    else
                    {
                        File.Replace(flowBackup, flow, null);
                    }
                }
                throw;
            }
            if (flowBackup is not null)
            {
                File.Delete(flowBackup);
            }
            UseSavedLocation(directory, settings);
        }

        private string? SavePackage(string directory, LauncherProject? previous)
        {
            if (PackagePath is null && FlowPackage is null)
            {
                return null;
            }
            if (previous?.PackagePath is string existing && string.Equals(PackagePath, existing, StringComparison.OrdinalIgnoreCase))
            {
                return previous.SourceFolder;
            }
            var package = PackagePath is string source ? CppFlowProject.ReadPackage(source) : FlowPackage!;
            string name = PackageFolder;
            for (int index = 2; Directory.Exists(Path.Combine(directory, name)) || File.Exists(Path.Combine(directory, name)); index++)
            {
                name = PackageFolder + "-" + index.ToString(CultureInfo.InvariantCulture);
            }
            string pending = TemporaryPath(directory);
            try
            {
                CppFlowProject.WritePackageSnapshot(pending, package);
                Directory.Move(pending, Path.Combine(directory, name));
            }
            finally
            {
                if (Directory.Exists(pending))
                {
                    Directory.Delete(pending, recursive: true);
                }
            }
            return name;
        }

        internal bool MatchesSavedSettings(LauncherProject original)
        {
            if (FlowPackage is not null || PackagePath != original.PackagePath || original._savedSettings is null)
                return false;
            var snapshot = (LauncherProject)MemberwiseClone();
            snapshot.SourceFolder = original.SourceFolder;
            // A source-only change must not mark a project dirty just because its
            // JSON has different indentation or line endings (e.g. the bundled example).
            var baseline = (LauncherProject)original.MemberwiseClone();
            return snapshot.SerializeSettings().SequenceEqual(baseline.SerializeSettings());
        }

        private byte[] SerializeSettings()
        {
            Version = CurrentVersion;
            LegacyCppFlowSelected = null;
            LegacyCode = LegacySource = null;
            LegacyPackage = null;
            HasFlowFile = FlowCode is not null;
            using var buffer = new MemoryStream();
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(buffer, Utf8,
                ownsStream: false, indent: true, indentChars: "  "))
            {
                CreateSerializer().WriteObject(writer, this);
            }
            return buffer.ToArray();
        }

        private void UseSavedLocation(string directory, byte[] settings)
        {
            _savedSettings = settings;
            FlowSourcePath = HasFlowFile ? Path.Combine(directory, CppFlowProject.FlowFile) : null;
            PackagePath = SourceFolder is null ? null : Path.Combine(directory, SourceFolder);
            FlowPackage = null;
        }

        private static void ReplaceFile(string path, byte[] bytes, bool replace, string? backup)
        {
            string pending = TemporaryPath(Path.GetDirectoryName(path)!);
            try
            {
                File.WriteAllBytes(pending, bytes);
                if (replace)
                {
                    File.Replace(pending, path, backup);
                }
                else
                {
                    File.Move(pending, path);
                }
            }
            finally
            {
                File.Delete(pending);
            }
        }

        private static string TemporaryPath(string directory) =>
            Path.Combine(directory, ".ermproj-" + Guid.NewGuid().ToString("N") + ".tmp");

        private static bool IsValidPopup(PopupDefinition? popup) =>
            popup is not null && Enum.IsDefined(typeof(ReportFunction), popup.Function) && popup.RepeatCount >= 1 &&
            new[]
            {
                popup.ErrorProgram, popup.MissingDll, popup.ErrorName, popup.ErrorCode, popup.Address,
                popup.Operate, popup.MemoryAddress, popup.CannotBe, popup.Title, popup.Text, popup.Icon,
                popup.Buttons, popup.CallName,
            }.All(value => value is not null);
    }
}
