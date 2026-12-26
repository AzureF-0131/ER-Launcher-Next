using System.Windows.Forms;

namespace ErrorReportLauncher
{
    // Stable, language-independent command IDs. Never include command arguments or user text.
    internal enum LauncherAction
    {
        NewProject, OpenProject, OpenRecent, RecoverDraft, SaveProject, SaveAs, OpenFolder, SaveAndExit,
        ChooseSequential, ChooseCpp, AddPopup, EditPopup, CopyPopup, DeletePopup, MovePopup, UndoList, RedoList,
        EnableLoop, DisableLoop, BrowseLogs, LogsBesideExe, LogsInFolder, GenerateExe,
        ChooseExeIcon, ResetExeIcon, LanguageSystem, LanguageChinese, LanguageEnglish, About, Repository,
        ChoosePopupType, ChoosePopupIcon, ImportPopupIcon, ResetPopupIcon, ChooseButtonSet,
        ToggleOk, ToggleCancel, ToggleYes, ToggleNo, ToggleRetry, ToggleIgnore, ToggleAbort, ToggleContinue,
        ToggleHelp, ToggleClose, ConfirmPopup, CancelPopup, ApplyRename, CancelRename,
        UndoCode, RedoCode, // 51 and 52 retired.
        RestoreTemplate = 53, ClearCode, ExportPackage,
        ChooseCompilerFolder, ChooseCompilerFile, TestCompiler, BuildCpp, DebugCpp, ShowDetails,
        ContinueDebug, StepOver, StepInto, StepOut, StopDebug, LocateCode, CopyOutput, CloseDetails,
        ReplacePopups, CompareProjects, OpenPlaybackLog, OpenInEditor, EditWave, ComposeChime, LookupError, ConvertUnit
    }

    internal static class LauncherActionExtensions
    {
        public static void RecordAction(this Control source, LauncherAction action)
        {
            Form? window = source.FindForm();
            if (window == null || window.IsDisposed) return;
            for (Form? owner = window; owner != null; owner = owner.Owner)
            {
                if (owner is MainForm main)
                {
                    main.Gestures.Record(window, action.ToString());
                    return;
                }
            }
        }

        public static void BindAction(this ButtonBase button, LauncherAction action) =>
            button.Click += (_, _) => button.RecordAction(action);
    }
}
