using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security;
using System.Xml;

namespace ErrorReportLauncher
{
    [DataContract]
    internal sealed class ProjectDraft
    {
        [DataMember(IsRequired = true)] public LauncherProject Settings { get; set; } = new LauncherProject();
        [DataMember(IsRequired = true)] public DateTime SavedAtUtc { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? ProjectPath { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? SettingsFingerprint { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? FlowCode { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? FlowBaseline { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? ExternalSourcePath { get; set; }
        [DataMember(EmitDefaultValue = false)] public string? PackagePath { get; set; }
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, string>? FlowPackage { get; set; }
    }

    internal sealed class ProjectDraftStore
    {
        internal sealed class Lease : IDisposable
        {
            private readonly string _path;
            private readonly FileStream _lock;

            internal Lease(string path, FileStream fileLock)
            {
                _path = path;
                _lock = fileLock;
            }

            public ProjectDraft Read()
            {
                using var file = File.OpenRead(_path);
                if (CreateSerializer().ReadObject(file) is not ProjectDraft draft || draft.Settings is null)
                {
                    throw new InvalidDataException(UiStrings.InvalidProjectData);
                }
                return draft;
            }

            public void Save(ProjectDraft draft)
            {
                string pending = _path + ".tmp";
                try
                {
                    using (var file = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        CreateSerializer().WriteObject(file, draft);
                        file.Flush(flushToDisk: true);
                    }
                    if (File.Exists(_path))
                    {
                        File.Replace(pending, _path, null);
                    }
                    else
                    {
                        File.Move(pending, _path);
                    }
                }
                finally
                {
                    File.Delete(pending);
                }
            }

            public void Delete() => File.Delete(_path);

            public void Dispose() => _lock.Dispose();
        }

        internal sealed class Entry
        {
            public Guid Id { get; }
            public DateTime SavedAtUtc { get; }
            public string? ProjectPath { get; }
            public ProjectMode Mode { get; }

            public Entry(Guid id, ProjectDraft draft)
            {
                Id = id;
                SavedAtUtc = draft.SavedAtUtc;
                ProjectPath = draft.ProjectPath;
                Mode = draft.Settings.Mode;
            }
        }

        private readonly string _directory;

        public ProjectDraftStore(string directory) => _directory = directory;

        public Lease Create()
        {
            Directory.CreateDirectory(_directory);
            return OpenLease(Guid.NewGuid());
        }

        public Lease? TryOpen(Guid id)
        {
            if (!File.Exists(DraftPath(id))) return null;
            try
            {
                Lease lease = OpenLease(id);
                if (File.Exists(DraftPath(id))) return lease;
                lease.Dispose();
            }
            catch (Exception error) when (IsStorageError(error)) { }
            return null;
        }

        public List<Entry> ListAvailable()
        {
            var drafts = new List<Entry>();
            try
            {
                if (!Directory.Exists(_directory)) return drafts;
                foreach (string path in Directory.EnumerateFiles(_directory, "*.json"))
                {
                    if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out Guid id)) continue;
                    using Lease? lease = TryOpen(id);
                    if (lease is null) continue;
                    try
                    {
                        ProjectDraft draft = lease.Read();
                        if (Enum.IsDefined(typeof(ProjectMode), draft.Settings.Mode)) drafts.Add(new Entry(id, draft));
                    }
                    catch (Exception error) when (IsStorageError(error)) { }
                }
            }
            catch (Exception error) when (IsStorageError(error)) { }
            drafts.Sort((left, right) => right.SavedAtUtc.CompareTo(left.SavedAtUtc));
            return drafts;
        }

        public static bool IsStorageError(Exception error) => error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
            error is SerializationException || error is XmlException || error is SecurityException;

        private string DraftPath(Guid id) => Path.Combine(_directory, id.ToString("N") + ".json");

        private Lease OpenLease(Guid id)
        {
            string path = DraftPath(id);
            var fileLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                bufferSize: 1, FileOptions.DeleteOnClose);
            return new Lease(path, fileLock);
        }

        private static DataContractJsonSerializer CreateSerializer() => new DataContractJsonSerializer(
            typeof(ProjectDraft), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
    }
}
