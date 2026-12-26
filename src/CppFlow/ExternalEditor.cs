using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal static class ExternalEditor
    {
        private const uint OaifExec = 0x04, OaifHideRegistration = 0x20;
        private const int Cancelled = unchecked((int)0x800704C7), Aborted = unchecked((int)0x80004004);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenAsInfo
        {
            public string File;
            public IntPtr Class;
            public uint Flags;
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHOpenWithDialog(IntPtr owner, [In] ref OpenAsInfo info);

        public static void OpenWith(IWin32Window owner, string path)
        {
            string file = Path.GetFullPath(path);
            if (!string.Equals(Path.GetFileName(file), CppFlowProject.FlowFile, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(file))
                throw new FileNotFoundException(null, file);

            var info = new OpenAsInfo { File = file, Flags = OaifExec | OaifHideRegistration };
            int result = SHOpenWithDialog(owner.Handle, ref info);
            if (result != Cancelled && result != Aborted) Marshal.ThrowExceptionForHR(result);
        }
    }
}
