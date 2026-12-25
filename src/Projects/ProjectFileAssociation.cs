using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace ErrorReportLauncher
{
    internal static class ProjectFileAssociation
    {
        private const string ProgId = "ErrorReportMain.Project";
        private const uint AssociationChanged = 0x08000000;
        private const uint IdList = 0;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

        public static void Register(string launcherPath)
        {
            try
            {
                using RegistryKey? extension = Registry.ClassesRoot.OpenSubKey(LauncherProject.FileExtension);
                var currentHandler = extension?.GetValue(string.Empty) as string;
                using RegistryKey classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
                if (Register(classes, currentHandler, launcherPath, GetProjectIconPath() ?? launcherPath))
                {
                    SHChangeNotify(AssociationChanged, IdList, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                Trace.TraceWarning("Could not register the project file association: {0}", error.Message);
            }
        }

        private static string? GetProjectIconPath()
        {
            try
            {
                using var resource = typeof(ProjectFileAssociation).Assembly
                    .GetManifestResourceStream("ErrorReportLauncher.Assets.Project.ico")!;
                using var hash = SHA256.Create();
                string version = BitConverter.ToString(hash.ComputeHash(resource)).Replace("-", string.Empty).Substring(0, 16);
                string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ErrorReportMain", "Launcher");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "Project-" + version + ".ico");
                if (!File.Exists(path))
                {
                    string pending = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        resource.Position = 0;
                        using (var file = new FileStream(pending, FileMode.CreateNew))
                        {
                            resource.CopyTo(file);
                        }
                        File.Move(pending, path);
                    }
                    catch (IOException) when (File.Exists(path))
                    {
                        // Another launcher instance installed this icon.
                    }
                    finally
                    {
                        File.Delete(pending);
                    }
                }
                return path;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                Trace.TraceWarning("Could not prepare the project icon: {0}", error.Message);
                return null;
            }
        }

        private static bool Register(RegistryKey classes, string? currentHandler, string launcherPath, string iconPath)
        {
            string executable = $"\"{launcherPath}\"";
            bool changed = SetString(classes, ProgId, string.Empty, UiStrings.ProjectFileTypeName);
            changed |= SetString(classes, $@"{ProgId}\DefaultIcon", string.Empty, $"\"{iconPath}\",0");
            changed |= SetString(classes, $@"{ProgId}\shell\open\command", string.Empty, executable + " \"%1\"");
            changed |= SetString(classes, $@"{LauncherProject.FileExtension}\OpenWithProgids", ProgId, string.Empty);

            // Register the initial handler while preserving any existing association and Windows user choice.
            if (string.IsNullOrEmpty(currentHandler))
            {
                changed |= SetString(classes, LauncherProject.FileExtension, string.Empty, ProgId);
            }
            return changed;
        }

        private static bool SetString(RegistryKey classes, string keyPath, string name, string value)
        {
            using RegistryKey key = classes.CreateSubKey(keyPath);
            if (key.GetValue(name) is string previous && previous == value)
            {
                return false;
            }
            key.SetValue(name, value, RegistryValueKind.String);
            return true;
        }
    }
}
