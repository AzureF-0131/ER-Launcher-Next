using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace ErrorReportLauncher
{
    internal static class RecentProjects
    {
        private const string SettingsKey = @"Software\ErrorReportMain\Launcher";
        private const string Setting = "RecentProjects";
        private const int Limit = 10;
        private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

        public static string[] Load()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(SettingsKey);
                return Read(key);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                Trace.TraceWarning("Could not read recent projects: {0}", error.Message);
                return Array.Empty<string>();
            }
        }

        public static void Record(string path)
        {
            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKey);
                string[] previous = Read(key);
                string[] recent = new[] { path }.Concat(previous).Distinct(PathComparer).Take(Limit).ToArray();
                if (!recent.SequenceEqual(previous, PathComparer))
                {
                    key.SetValue(Setting, recent, RegistryValueKind.MultiString);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is SecurityException)
            {
                Trace.TraceWarning("Could not save recent projects: {0}", error.Message);
            }
        }

        private static string[] Read(RegistryKey? key) =>
            (key?.GetValue(Setting) as string[] ?? Array.Empty<string>())
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(PathComparer).Take(Limit).ToArray();
    }
}
