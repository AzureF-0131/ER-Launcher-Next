using System;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    internal interface IToolCloseGuard
    {
        bool ConfirmClose(IWin32Window owner);
    }

    internal static class ToolDrop
    {
        private static readonly ConditionalWeakTable<Control, Action<string[]>> Targets =
            new ConditionalWeakTable<Control, Action<string[]>>();

        public static void Attach(Control page, Action<string[]> load)
        {
            Targets.Add(page, load);
            page.AllowDrop = true;
            page.DragEnter += (_, e) => e.Effect = page.Enabled &&
                e.Data.GetData(DataFormats.FileDrop, false) is string[] paths && paths.Length == 1
                    ? DragDropEffects.Copy & e.AllowedEffect : DragDropEffects.None;
            page.DragDrop += (_, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop, false) is string[] paths && paths.Length == 1)
                    page.BeginInvoke((Action)(() => TryOpen(page, paths)));
            };
        }

        public static bool Accepts(Control page) => Targets.TryGetValue(page, out _);

        public static bool TryOpen(Control page, string[] paths)
        {
            if (page.IsDisposed || !page.Enabled || paths.Length != 1 || !Targets.TryGetValue(page, out var load)) return false;
            return ToolFile.Try(page, () => load(paths));
        }
    }
}
