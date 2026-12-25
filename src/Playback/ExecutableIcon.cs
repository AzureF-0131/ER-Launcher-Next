using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace ErrorReportLauncher
{
    internal static class ExecutableIcon
    {
        private static readonly IntPtr IconImage = new IntPtr(3);
        private static readonly IntPtr IconGroup = new IntPtr(14);

        private delegate bool ResourceNameCallback(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);
        private delegate bool ResourceLanguageCallback(IntPtr module, IntPtr type, IntPtr name, ushort language, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr module);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumResourceNames(IntPtr module, IntPtr type, ResourceNameCallback callback, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumResourceLanguages(IntPtr module, IntPtr type, IntPtr name,
            ResourceLanguageCallback callback, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr BeginUpdateResource(string path, bool deleteExisting);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool UpdateResource(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[] data, uint size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool EndUpdateResource(IntPtr update, bool discard);

        public static void Replace(string path, string encoded)
        {
            IconFile icon = IconFile.Parse(encoded);
            var usedImageIds = new HashSet<ushort>();
            var languages = new List<ushort>();
            IntPtr group = new IntPtr(1);
            string? groupName = null;

            // Load the resource table without running the executable or opening it for execution.
            IntPtr module = LoadLibraryEx(path, IntPtr.Zero, 0x00000002 | 0x00000020);
            if (module == IntPtr.Zero) throw ResourceError();
            try
            {
                EnumResourceNames(module, IconImage, (_, _, name, _) =>
                {
                    if (IsNumericName(name)) usedImageIds.Add((ushort)name.ToInt64());
                    return true;
                }, IntPtr.Zero);
                EnumResourceNames(module, IconGroup, (_, _, name, _) =>
                {
                    if (IsNumericName(name)) group = name;
                    else groupName = Marshal.PtrToStringUni(name);
                    EnumResourceLanguages(module, IconGroup, name, (_, _, _, language, _) =>
                    {
                        languages.Add(language);
                        return true;
                    }, IntPtr.Zero);
                    return false;
                }, IntPtr.Zero);
            }
            finally
            {
                FreeLibrary(module);
            }

            if (languages.Count == 0) languages.Add(0);
            if (groupName is not null) group = Marshal.StringToHGlobalUni(groupName);
            try
            {
                WriteIcon(path, icon, group, languages, usedImageIds);
            }
            finally
            {
                if (groupName is not null) Marshal.FreeHGlobal(group);
            }
        }

        private static void WriteIcon(string path, IconFile icon, IntPtr group, List<ushort> languages, HashSet<ushort> usedImageIds)
        {
            IntPtr update = BeginUpdateResource(path, deleteExisting: false);
            if (update == IntPtr.Zero) throw ResourceError();
            try
            {
                using var directory = new MemoryStream();
                using var writer = new BinaryWriter(directory);
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)icon.Frames.Count);
                int id = 1;
                foreach (IconFile.Frame frame in icon.Frames)
                {
                    while (id <= ushort.MaxValue && usedImageIds.Contains((ushort)id)) id++;
                    if (id > ushort.MaxValue) throw new InvalidDataException(UiStrings.ExecutableIconUpdateFailed);
                    foreach (ushort language in languages)
                    {
                        SaveResource(update, IconImage, new IntPtr(id), language, frame.Image);
                    }
                    writer.Write(frame.DirectoryEntry);
                    writer.Write((ushort)id++);
                }
                byte[] groupData = directory.ToArray();
                foreach (ushort language in languages)
                {
                    SaveResource(update, IconGroup, group, language, groupData);
                }
            }
            catch
            {
                EndUpdateResource(update, discard: true);
                throw;
            }
            if (!EndUpdateResource(update, discard: false)) throw ResourceError();
        }

        private static void SaveResource(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[] data)
        {
            if (!UpdateResource(update, type, name, language, data, (uint)data.Length)) throw ResourceError();
        }

        private static bool IsNumericName(IntPtr name) => (ulong)name.ToInt64() <= ushort.MaxValue;

        private static Win32Exception ResourceError() => new Win32Exception(Marshal.GetLastWin32Error(), UiStrings.ExecutableIconUpdateFailed);
    }
}
