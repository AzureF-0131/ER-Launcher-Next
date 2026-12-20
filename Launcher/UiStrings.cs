using System.Globalization;

namespace ErrorReportLauncher
{
    internal static class UiStrings
    {
        public static string RenamePopupCall => UiLanguage.Choose("重命名弹窗调用名", "Rename Popup Call Name");
        public static string RenameAffectedLines => UiLanguage.Choose("受影响的源码行", "Affected Source Lines");
        public static string RenameApply => UiLanguage.Choose("确认改名", "Confirm Rename");
        public static string RenameCallCount(int calls, int lines) => string.Format(CultureInfo.CurrentCulture,
            UiLanguage.Choose("将更新 flow.cpp 中的 {0} 处直接调用，涉及 {1} 行。变量、宏和其他文件中的引用需要手动更新。",
                "Update {0} direct calls across {1} lines in flow.cpp. Update references in variables, macros, and other files manually."), calls, lines);
        public static string RenameNoCalls => UiLanguage.Choose("flow.cpp 中没有找到旧名称的直接调用。变量、宏和其他文件中的引用需要手动更新。",
            "No direct calls to the old name were found in flow.cpp. Update references in variables, macros, and other files manually.");
        public static string RenameReloadSource => UiLanguage.Choose("项目中的 flow.cpp 已在外部更新。请先刷新源码，再进行改名。",
            "flow.cpp changed outside the launcher. Refresh the source before renaming.");
        public static string RenameInSourcePackage => UiLanguage.Choose("此源码包由 popups.cpp 定义调用名。请在源码包中更新定义和引用。",
            "This package defines call names in popups.cpp. Update the name and its references in the source package.");
        public static string RenameHistorySourceChanged => UiLanguage.Choose(
            "C++ 代码已继续修改。请先撤销改名之后的代码编辑，再恢复这次改名。",
            "The C++ code has changed since the rename. Undo the later code edits before restoring this rename.");
        public static string RecoverProjectDraft => UiLanguage.Choose("恢复草稿…", "Recover Draft…");
        public static string NoProjectDrafts => UiLanguage.Choose("没有可恢复的草稿", "No Drafts to Recover");
        public static string ProjectDraftPrompt => UiLanguage.Choose(
            "找到了自动保存的草稿。选择「是」恢复，「否」丢弃这份草稿，或「取消」保留到以后处理。",
            "An autosaved draft is available. Choose Yes to recover it, No to discard it, or Cancel to keep it for later.");
        public static string ProjectDraftRestored => UiLanguage.Choose("已恢复草稿。保存项目后写入正式文件。",
            "Draft recovered. Save the project to write the project files.");
        public static string DraftPackageRestored => UiLanguage.Choose("源码包已更改或不可用，已使用草稿中的副本。",
            "The source package changed or is unavailable. Using the copy saved in the draft.");
        public static string DraftOriginalChanged => UiLanguage.Choose(
            "原项目已变更或无法打开。草稿已作为未命名项目恢复，可以另存为新项目。",
            "The original project changed or could not be opened. The draft was recovered as an untitled project that you can save separately.");
        public static string ProjectDraftError => UiLanguage.Choose("无法处理这份项目草稿。", "Could not process this project draft.");
        public static string UndoPopupList => UiLanguage.Choose("撤销弹窗列表操作", "Undo Popup List Change");
        public static string RedoPopupList => UiLanguage.Choose("重做弹窗列表操作", "Redo Popup List Change");
        public static string CustomPopupIcon => UiLanguage.Choose("自定义弹窗图标", "Custom popup icon");
        public static string ChooseIco => UiLanguage.Choose("选择 ICO 图标…", "Choose ICO Icon…");
        public static string IcoFilter => UiLanguage.Choose("图标文件 (*.ico)|*.ico", "Icon files (*.ico)|*.ico");
        public static string InvalidIco => UiLanguage.Choose("无法读取图标。请选择有效且不超过 2 MB 的 .ico 文件。",
            "Could not read the icon. Choose a valid .ico file no larger than 2 MB.");
        public static string UseSystemPopupIcon => UiLanguage.Choose("使用系统图标", "Use System Icon");
        public static string ExecutableIcon => UiLanguage.Choose("导出的 EXE 图标", "Exported EXE Icon");
        public static string ResetExecutableIcon => UiLanguage.Choose("恢复默认图标", "Restore Default Icon");
        public static string ExecutableIconUpdateFailed => UiLanguage.Choose("无法写入 EXE 图标。", "Could not write the EXE icon.");
        public static string CustomPopupIconNeedsDll => UiLanguage.Choose("自定义弹窗图标需要新版 ErrorReportMain.dll。",
            "Custom popup icons require an updated ErrorReportMain.dll.");
        public static string LanguageMenu => UiLanguage.Choose("语言(&L)", "&Language");
        public static string LanguageTitle => UiLanguage.Choose("界面语言", "Display Language");
        public static string FollowSystemLanguage => UiLanguage.Choose("跟随系统", "Use System Language");
        public const string SimplifiedChineseLanguage = "简体中文";
        public const string EnglishLanguage = "English";
        public static string RestartForLanguage => UiLanguage.Choose(
            "下次打开启动器时将使用所选语言。", "The selected language will be used the next time you open the launcher.");
        public static string LanguageSaveFailed => UiLanguage.Choose(
            "无法保存语言设置。", "Could not save the language preference.");
        public static string SampleAccessViolation => UiLanguage.Choose("访问冲突", "Access violation");
        public static string OpenEasterEggFailed => UiLanguage.Choose("无法打开彩蛋页面。", "Could not open the Easter egg page.");

        public static string DebugFlow => UiLanguage.Choose("调试流程…", "Debug Flow…");
        public static string DebugTitle => UiLanguage.Choose("C++ 流程调试", "C++ Flow Debugger");
        public static string BuildingDebugPlayer => UiLanguage.Choose("正在构建调试程序…", "Building the debug player…");
        public static string DebugBuildFailed => UiLanguage.Choose("无法启动调试", "Could Not Start Debugging");
        public static string GdbNotFound => UiLanguage.Choose("找不到 gdb.exe", "gdb.exe Not Found");
        public static string GdbRequiredHelp => UiLanguage.Choose(
            "请使用包含 gdb.exe 的 MinGW-w64 工具链，且 gdb.exe 应与当前 g++.exe 位于同一目录。",
            "Select a MinGW-w64 toolchain that includes gdb.exe in the same folder as g++.exe.");
        public static string GdbStartFailed => UiLanguage.Choose("无法启动 GDB。", "Could not start GDB.");
        public static string GdbClosed => UiLanguage.Choose("GDB 已退出。", "GDB exited.");
        public static string GdbCommandFailed => UiLanguage.Choose("GDB 无法执行命令。", "GDB could not execute the command.");
        public static string GdbCommandTimeout => UiLanguage.Choose("GDB 没有及时响应。", "GDB did not respond in time.");
        public static string GdbStopTimeout => UiLanguage.Choose("GDB 未能及时退出。", "GDB did not exit in time.");
        public static string DebugStarting => UiLanguage.Choose("正在启动 GDB 并等待 RunFlow()…", "Starting GDB and waiting for RunFlow()…");
        public static string DebugRunning => UiLanguage.Choose("正在运行。若弹窗正在等待，关闭或选择按钮后才会继续。",
            "Running. If a popup is waiting, close it or choose a button to continue.");
        public static string DebugAt(string file, int line) => string.Format(CultureInfo.CurrentCulture,
            UiLanguage.Choose("暂停于 {0} 第 {1} 行", "Paused at {0}, line {1}"), file, line);
        public static string DebugNoLine => UiLanguage.Choose("已暂停，当前位置没有可用的源码行。", "Paused. No source line is available here.");
        public static string DebugSourceUnavailable => UiLanguage.Choose("当前位置的源码不在调试构建中。", "Source for this location is outside the debug build.");
        public static string DebugFlowCompleted => UiLanguage.Choose("流程执行完毕。", "Flow completed.");
        public static string DebugExited => UiLanguage.Choose("被调试的程序已退出。", "The debugged program has exited.");
        public static string DebugEnded => UiLanguage.Choose("调试会话已结束。", "Debugging session ended.");
        public static string DebugFailed => UiLanguage.Choose("调试失败", "Debugging Failed");
        public static string DebugStopping => UiLanguage.Choose("正在停止调试…", "Stopping the debugger…");
        public static string DebugContinue => UiLanguage.Choose("继续 (F5)", "Continue (F5)");
        public static string DebugStepOver => UiLanguage.Choose("下一步 (F10)", "Step Over (F10)");
        public static string DebugStepInto => UiLanguage.Choose("步入 (F11)", "Step Into (F11)");
        public static string DebugStepOut => UiLanguage.Choose("步出 (Shift+F11)", "Step Out (Shift+F11)");
        public static string DebugStop => UiLanguage.Choose("停止 (Shift+F5)", "Stop (Shift+F5)");

        public static string LinkerStage =>
            UiLanguage.Choose("链接阶段", "Linker");
        public static string SourceNearTheDiagnostic =>
            UiLanguage.Choose("出错位置附近的代码", "Source near the diagnostic");
        public static string GoToCode =>
            UiLanguage.Choose("定位到代码", "Go to Code");
        public static string ErrorCount(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} 个错误 · ", "Errors: {0} · "), value0);
        public static string WarningCount(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} 个警告", "Warnings: {0}"), value0);
        public static string CppFlowBuildFailed =>
            UiLanguage.Choose("C++ 流程编译失败", "C++ Flow Build Failed");
        public static string RawOutput =>
            UiLanguage.Choose("原始输出", "Raw Output");
        public static string RawCompilerOutput =>
            UiLanguage.Choose("编译器原始输出", "Raw compiler output");
        public static string CopyRawOutput =>
            UiLanguage.Choose("复制原始输出", "Copy Raw Output");
        public static string Close =>
            UiLanguage.Choose("关闭", "Close");
        public static string Diagnostics =>
            UiLanguage.Choose("问题列表", "Diagnostics");
        public static string CompilerMessage =>
            UiLanguage.Choose("编译器消息", "Compiler Message");
        public static string Severity =>
            UiLanguage.Choose("类别", "Severity");
        public static string Location =>
            UiLanguage.Choose("位置", "Location");
        public static string Error =>
            UiLanguage.Choose("错误", "Error");
        public static string Warning =>
            UiLanguage.Choose("警告", "Warning");
        public static string Note =>
            UiLanguage.Choose("说明", "Note");
        public static string DiagnosticLine(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose(" · 第 {0} 行", " · Line {0}"), value0);
        public static string DiagnosticColumn(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("，第 {0} 列", ", column {0}"), value0);
        public static string ClipboardUnavailable =>
            UiLanguage.Choose("剪贴板暂时不可用。", "The clipboard is temporarily unavailable.");
        public static string CopyFailed =>
            UiLanguage.Choose("复制失败", "Copy Failed");
        public static string SelectCompilerHelp =>
            UiLanguage.Choose("点击「选目录…」选择完整的 MinGW-w64 根目录或 bin 目录，也可以点「选 g++.exe…」直接选择编译器。", "Choose the MinGW-w64 installation or its bin folder, or select g++.exe directly.");
        public static string CompilerRequired =>
            UiLanguage.Choose("请先选择编译器", "Choose a compiler first");
        public static string InvalidCompilerPathCharacters =>
            UiLanguage.Choose("编译器路径包含无效字符。", "The compiler path contains invalid characters.");
        public static string InvalidCompilerPath =>
            UiLanguage.Choose("编译器路径无效", "Invalid Compiler Path");
        public static string InvalidCompilerPathHelp =>
            UiLanguage.Choose("请用浏览按钮重新选择 MinGW-w64 目录，或填写有效的 Windows 路径，例如 C:\\mingw64。", "Select MinGW-w64 again, or enter a valid Windows path such as C:\\mingw64.");
        public static string GppNotFound =>
            UiLanguage.Choose("找不到 g++.exe", "g++.exe Not Found");
        public static string WindresExeNotFound =>
            UiLanguage.Choose("缺少 windres.exe", "windres.exe Not Found");
        public static string MissingWindresHelp =>
            UiLanguage.Choose("请重新选择完整的 MinGW-w64 工具链。g++.exe 和用于处理 Windows 资源的 windres.exe 应位于同一个 bin 目录。", "Select a complete MinGW-w64 installation. g++.exe and windres.exe must be in the same bin folder.");
        public static string UnsupportedCompilerTarget =>
            UiLanguage.Choose("编译器的目标平台不适用", "Unsupported Compiler Target");
        public static string UnsupportedCompilerTargetHelp =>
            UiLanguage.Choose("请选择可生成 Windows x86 或 x64 EXE 的 MinGW-w64 工具链。", "Choose MinGW-w64 that targets Windows x86 or x64.");
        public static string CurrentTarget =>
            UiLanguage.Choose("当前目标平台：", "Current target: ");
        public static string StartBuildToolFailed =>
            UiLanguage.Choose("无法启动编译工具。", "Could not start the build tool.");
        public static string ToolTimedOutSuffix =>
            UiLanguage.Choose(" 执行超时。", " timed out.");
        public static string ToolExitCode(object value0, object value1) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} 执行失败（退出码 {1}）。", "{0} failed (exit code {1})."), value0, value1);
        public static string ToolchainTestDescription =>
            UiLanguage.Choose("测试会用所选编译器编译一个内置的小程序，检查生成 Windows EXE 所需的配套文件。", "Builds a small Windows program to check whether the selected toolchain can generate an EXE.");
        public static string CodeLimitWarning(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("只预览前 {0} 个字符。请用长代码编辑器修改。", "Preview limited to {0} characters. Use the full editor to make changes."), value0);
        public static string EditLimitWarning(int limit) => UiLanguage.Choose(
            $"输入已取消，超过 {limit} 字符。请用长代码编辑器继续。",
            $"Input canceled. Use the full editor for more than {limit} characters.");
        public static string OpenLongSource => UiLanguage.Choose("长代码编辑器…", "Full editor…");
        public static string ExternalEditorWarning => UiLanguage.Choose(
            "超出长代码编辑器上限。已保留全文，请导出后编辑。",
            "Too large for the full editor. All code is retained. Export it to edit externally.");
        public static string SourceApplied => UiLanguage.Choose("代码已应用，请在主窗口保存项目。", "Code applied. Save the project in the main window.");
        public static string ViewDetails =>
            UiLanguage.Choose("查看详情", "View Details");
        public static string CallName =>
            UiLanguage.Choose("调用名", "Call Name");
        public static string Popup =>
            UiLanguage.Choose("弹窗", "Popup");
        public static string Popups =>
            UiLanguage.Choose("弹窗列表", "Popups");
        public static string EditCallNameHint =>
            UiLanguage.Choose("点「编辑」可修改调用名", "Edit a popup to change its call name");
        public static string Edit =>
            UiLanguage.Choose("编辑", "Edit");
        public static string Duplicate =>
            UiLanguage.Choose("复制", "Duplicate");
        public static string DuplicatePopup =>
            UiLanguage.Choose("复制弹窗", "Duplicate Popup");
        public static string Delete =>
            UiLanguage.Choose("删除", "Delete");
        public static string AddPopupButton =>
            UiLanguage.Choose("＋ 添加弹窗", "＋ Add Popup");
        public static string CppFlowCode =>
            UiLanguage.Choose("C++ 流程代码", "C++ Flow Code");
        public static string CodeLimitTitle(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("编辑上限 {0} 字符", "{0}-character limit"), value0);
        public static string ClearCode =>
            UiLanguage.Choose("清空代码", "Clear Code");
        public static string ConfirmClearImportedCode =>
            UiLanguage.Choose("将清空代码并解除导入，原文件会保留。是否继续？", "Clear the code and detach the import? The original file will be kept.");
        public static string ConfirmClearCode =>
            UiLanguage.Choose("将清空编辑框中的代码。是否继续？", "Clear the code in the editor?");
        public static string ResetTemplate =>
            UiLanguage.Choose("恢复模板", "Reset Template");
        public static string ConfirmResetImportedTemplate =>
            UiLanguage.Choose("将解除导入并替换编辑框中的代码，用当前弹窗列表重新生成模板。原文件会保留。是否继续？", "Detach the import and replace the editor contents with a template for the current popups? The original file will be kept.");
        public static string ConfirmResetTemplate =>
            UiLanguage.Choose("将丢弃编辑框中的改动，用当前弹窗列表重新生成模板。是否继续？", "Discard edits and rebuild the template for the current popups?");
        public static string ExportCppPackage =>
            UiLanguage.Choose("导出 C++ 源码包…", "Export C++ Package…");
        public static string BuildSettings =>
            UiLanguage.Choose("编译设置", "Build Settings");
        public static string ReloadSource =>
            UiLanguage.Choose("刷新源码", "Reload Source");
        public static string FlowSource =>
            UiLanguage.Choose("流程源码", "Flow Source");
        public static string ImportCppFile =>
            UiLanguage.Choose("导入 C++ 文件…", "Import C++ File…");
        public static string CompilerPath =>
            UiLanguage.Choose("编译器目录", "Compiler");
        public static string ChooseFolder =>
            UiLanguage.Choose("选目录…", "Choose Folder…");
        public static string ChooseGExe =>
            UiLanguage.Choose("选 g++.exe…", "Choose g++.exe…");
        public static string TestToolchain =>
            UiLanguage.Choose("测试编译环境", "Test Toolchain");
        public static string BuildEXE =>
            UiLanguage.Choose("编译生成 EXE…", "Build EXE…");
        public static string FlowEditorHint =>
            UiLanguage.Choose("可直接编辑简短流程，或导入 C++ 文件。", "Edit the flow here or import a C++ file.");
        public static string UndoCodeEdit =>
            UiLanguage.Choose("撤销代码编辑", "Undo Code Edit");
        public static string RedoCodeEdit =>
            UiLanguage.Choose("重做代码编辑", "Redo Code Edit");
        public static string ProjectOpened =>
            UiLanguage.Choose("已打开项目。", "Project opened.");
        public static string SelectCompilerHint =>
            UiLanguage.Choose("请先选择 MinGW-w64 目录或 g++.exe，再测试编译环境或生成 EXE。", "Select MinGW-w64 or g++.exe to test the toolchain or build an EXE.");
        public static string PopupOrPackageRequired =>
            UiLanguage.Choose("添加弹窗或导入完整源码包中的流程文件后，可导出源码包或生成 EXE。", "Add a popup or import a complete C++ package to enable export and build.");
        public static string FlowCodeRequired =>
            UiLanguage.Choose("填写或导入流程代码后，即可编译生成 EXE。", "Enter or import flow code to build an EXE.");
        public static string ToolchainRequirementsHint =>
            UiLanguage.Choose("测试编译环境：试编译一个内置小程序，检查编译器、头文件、库和链接器。", "The toolchain test checks the compiler, headers, libraries, and linker.");
        public static string CodeCleared =>
            UiLanguage.Choose("已清空，可以从头编写流程。", "Code cleared.");
        public static string ExportParentFolder =>
            UiLanguage.Choose("选择源码包的上级文件夹", "Select a parent folder for the C++ package");
        public static string PackageExported =>
            UiLanguage.Choose("已导出完整源码。", "C++ package exported.");
        public static string ExportFailed =>
            UiLanguage.Choose("导出失败", "Export Failed");
        public static string CppFileFilter =>
            UiLanguage.Choose("C++ 流程源码 (*.cpp)|*.cpp", "C++ flow source (*.cpp)|*.cpp");
        public static string ConfirmReloadSource =>
            UiLanguage.Choose("刷新会丢弃编辑框中的改动，并重新读取磁盘上的源码。是否继续？", "Reload the source from disk and discard edits in the editor?");
        public static string ConfirmImportSource => UiLanguage.Choose(
            "导入会替换当前流程代码，未保存的编辑将丢失。是否继续？",
            "Importing replaces the current flow code and discards unsaved edits. Continue?");
        public static string ProjectFlowReloaded =>
            UiLanguage.Choose("已重新读取项目中的 flow.cpp。", "Reloaded the project's flow.cpp.");
        public static string ReadProjectSourceFailed =>
            UiLanguage.Choose("无法读取项目源码", "Could Not Read Project Source");
        public static string TemplateRestored =>
            UiLanguage.Choose("已恢复生成的模板。", "Template restored.");
        public static string ImportedSourceReloaded =>
            UiLanguage.Choose("已重新读取原文件。", "Original file reloaded.");
        public static string SourceImported =>
            UiLanguage.Choose("已导入。框内编辑仅用于本次编译或导出。", "Source imported. Editor changes are used for builds and exports.");
        public static string ReadSourceFailed =>
            UiLanguage.Choose("无法读取源码", "Could Not Read Source");
        public static string Utf8SourceRequired =>
            UiLanguage.Choose("请将 C++ 文件另存为 UTF-8 后重试。", "Save the C++ file as UTF-8 and try again.");
        public static string OriginalSourceNotFound =>
            UiLanguage.Choose("找不到原始源码", "Original Source Not Found");
        public static string OriginalSourceMissingHelp =>
            UiLanguage.Choose("可重新导入文件，或继续使用项目中的代码。", "Import the file again or keep using the project copy.");
        public static string SelectToolchainFolder =>
            UiLanguage.Choose("选择 MinGW-w64 的根目录或 bin 目录", "Select the MinGW-w64 installation or bin folder");
        public static string CompilerFileFilter =>
            UiLanguage.Choose("MinGW-w64 C++ 编译器 (g++.exe)|g++.exe", "MinGW-w64 C++ compiler (g++.exe)|g++.exe");
        public static string BuildingTheTestProgram =>
            UiLanguage.Choose("正在编译测试程序…", "Building the test program…");
        public static string ToolchainTestPassed(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("测试通过 · 可生成 Windows {0} EXE", "Test passed · can build Windows {0} EXEs"), value0);
        public static string ToolchainTestSuccessHelp =>
            UiLanguage.Choose("内置测试程序已成功编译。可以点击「编译生成 EXE」来编译你的流程。", "The test program built successfully. Choose Build EXE to compile your flow.");
        public static string SaveNativePlayer =>
            UiLanguage.Choose("保存原生播放器", "Save Native Player");
        public static string ExecutableFileFilter =>
            UiLanguage.Choose("可执行文件 (*.exe)|*.exe", "Executable files (*.exe)|*.exe");
        public static string Building =>
            UiLanguage.Choose("正在编译…", "Building…");
        public static string BuiltFilePrefix =>
            UiLanguage.Choose("已生成 ", "Built ");
        public static string ToolchainTestFailed =>
            UiLanguage.Choose("编译环境测试失败", "Toolchain Test Failed");
        public static string BuildFailed =>
            UiLanguage.Choose("编译失败", "Build Failed");
        public static string TestBuildFailedTitle =>
            UiLanguage.Choose("测试程序未能生成", "Could Not Build the Test Program");
        public static string PlayerBuildFailedTitle =>
            UiLanguage.Choose("播放器未能生成", "Could Not Build the Player");
        public static string ToolchainFailureHelp =>
            UiLanguage.Choose("请核对所选 MinGW-w64 是否包含 Windows 头文件、库和链接器，再重试。", "Check that MinGW-w64 includes Windows headers, libraries, and a linker, then try again.");
        public static string BuildFailureHelp =>
            UiLanguage.Choose("请按下方诊断调整流程代码、编译设置或输出位置，再重试。", "Review the diagnostics below and check the flow code, build settings, or output path.");
        public static string CopyableDiagnostics =>
            UiLanguage.Choose("诊断信息（可复制）", "Diagnostics");
        public static string FlowSourceConflict =>
            UiLanguage.Choose("编辑框和磁盘上的 flow.cpp 都有修改。请先另存为备份，或刷新源码后继续编辑。", "Both the editor and flow.cpp on disk have changes. Save a backup or reload the source before continuing.");
        public static string MissingPackageFilePrefix =>
            UiLanguage.Choose("源码包缺少文件，请重新导入完整源码包中的流程文件：", "The package is missing a file. Reimport the flow from a complete package: ");
        public static string PopupRequired =>
            UiLanguage.Choose("请先添加至少一个弹窗。", "Add at least one popup.");
        public static string InvalidCallNameWithValue(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("调用名“{0}”只能包含英文字母、数字和下划线，并以字母或下划线开头。", "The call name \"{0}\" must start with an ASCII letter or underscore and contain only ASCII letters, digits, or underscores."), value0);
        public static string DuplicateCallName(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("调用名“{0}”已被使用。", "The call name \"{0}\" is already in use."), value0);
        public static string TemplateResult(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// show() 返回 PopupResult。用 == 或 != 比较下面的常量。", "// show() returns a PopupResult. Compare it with the values below using == or !=.");
        public static string TemplateCommonButtons(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// OK 确定 | CANCEL 取消 | YES 是 | NO 否 | RETRY 重试", "// OK | CANCEL | YES | NO | RETRY");
        public static string TemplateOtherButtons(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// ABORT 中止 | PopupButton::Ignore 忽略 | CONTINUE 继续", "// ABORT | PopupButton::Ignore | CONTINUE");
        public static string TemplateHelpButtons(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// PopupButton::TryAgain 再试一次 | HELP 自定义的“帮助”按钮", "// PopupButton::TryAgain | HELP (custom Help button)");
        public static string TemplateClosed(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// CLOSED 表示通过 X 或 Alt+F4 关闭自定义窗口。允许关闭时，Esc 选择最后一个按钮。", "// CLOSED means a custom window was closed with X or Alt+F4. When closing is enabled, Esc picks the last button.");
        public static string TemplateStandardHelp(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// 标准消息框的“帮助”只触发系统帮助事件，show() 会继续等待。", "// In a standard message box, Help raises a system help event and show() keeps waiting.");
        public static string TemplateCustomButtons(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// 自定义常用按钮也识别对应英文，忽略大小写。其他自定义按钮用 .button 比较文字。", "// Common custom buttons match their English and Chinese labels. Compare other button text with .button.");
        public static string TemplateRawCode(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// .code 是原始编号，自定义按钮从 0 开始，标准消息框使用 Windows 按钮 ID。", "// .code is the raw result: custom buttons start at 0, and standard boxes use Windows button IDs.");
        public static string TemplateExample(bool useChinese) =>
            UiLanguage.Choose(useChinese, "// popup1 配置为“是/否”后，可以写 while (show(\"popup1\") != NO) {}", "// With popup1 set to Yes/No, use while (show(\"popup1\") != NO) {}");
        public static string Ok =>
            UiLanguage.Choose("确定", "OK");
        public static string UnknownPopupType =>
            UiLanguage.Choose("未知的弹窗类型。", "Unknown popup type.");
        public static string LauncherNotFound =>
            UiLanguage.Choose("找不到启动器自身。", "Could not find the launcher executable.");
        public static string DllNotFound =>
            UiLanguage.Choose("找不到 ErrorReportMain.dll。", "Could not find ErrorReportMain.dll.");
        public static string TheOutputPathIsEmpty =>
            UiLanguage.Choose("输出路径为空。", "The output path is empty.");
        public static string CannotOverwriteLauncher =>
            UiLanguage.Choose("输出文件不能覆盖正在运行的启动器。", "The output cannot replace the running launcher.");
        public static string OutputFolderUnavailable =>
            UiLanguage.Choose("无法确定输出目录。", "Could not determine the output folder.");
        public static string ProjectFileFilterPrefix =>
            UiLanguage.Choose("ErrorReportMain 项目 (*", "ErrorReportMain projects (*");
        public static string UnsupportedProjectVersion =>
            UiLanguage.Choose("当前启动器无法读取此项目版本。", "This launcher cannot read this project version.");
        public static string InvalidProjectData =>
            UiLanguage.Choose("项目缺少必要数据，或其中的弹窗配置无效。", "The project is incomplete or contains an invalid popup configuration.");
        public static string InvalidCppPackageFolder =>
            UiLanguage.Choose("C++ 源码包目录无效。", "The C++ package folder is invalid.");
        public static string MissingLegacyFlowSource =>
            UiLanguage.Choose("旧项目缺少 C++ 流程源码。", "The old project is missing its C++ flow source.");
        public static string ProjectFolderExistsPrefix =>
            UiLanguage.Choose("同名项目文件夹已存在，请选择其他位置或名称：", "A project folder with this name already exists. Choose a different name or location: ");
        public static string ProjectChangedOnDisk =>
            UiLanguage.Choose("项目配置已在外部修改。请重新打开项目，或将当前修改另存为新项目。", "The project was changed outside the launcher. Reopen it or save your changes as a new project.");
        public static string Browse =>
            UiLanguage.Choose("浏览…", "Browse…");
        public static string ChooseLogFolder =>
            UiLanguage.Choose("选择日志文件夹", "Choose Log Folder");
        public static string SaveLogsBesideTheEXE =>
            UiLanguage.Choose("日志生成在运行文件夹", "Save logs beside the EXE");
        public static string RuntimeLogExplanation =>
            UiLanguage.Choose("勾选后，生成的程序会把日志写在它自己所在的文件夹。\n", "When checked, the player writes logs beside its own executable.\n");
        public static string FixedLogExplanation =>
            UiLanguage.Choose("取消勾选则日志固定写到指定的日志文件夹。", "Otherwise it uses the selected log folder.");
        public static string GenerateEXE =>
            UiLanguage.Choose("生成 EXE…", "Generate EXE…");
        public static string SelectAndSortPopups =>
            UiLanguage.Choose("点击选中一行 · 拖动手柄排序", "Click to select · drag the handle to reorder");
        public static string LogSettings =>
            UiLanguage.Choose("日志设置", "Log Settings");
        public static string LogFolder =>
            UiLanguage.Choose("日志文件夹", "Log Folder");
        public static string ChooseAProjectType =>
            UiLanguage.Choose("选择项目类型", "Choose a Project Type");
        public static string SequentialMode =>
            UiLanguage.Choose("顺序播放", "Sequential");
        public static string CppFlowMode =>
            UiLanguage.Choose("C++ 流程", "C++ Flow");
        public static string SequentialModeDescription =>
            UiLanguage.Choose("按列表顺序弹窗，可设置重复次数。", "Play popups in order with optional repeats.");
        public static string CppFlowModeDescription =>
            UiLanguage.Choose("用 C++ 根据按钮结果决定下一步。", "Use C++ to branch based on button choices.");
        public static string RowNumber =>
            UiLanguage.Choose("序号", "No.");
        public static string Repeats =>
            UiLanguage.Choose("弹出次数", "Repeats");
        public static string LoopForever =>
            UiLanguage.Choose("无限循环", "Loop Forever");
        public static string Actions =>
            UiLanguage.Choose("操作", "Actions");
        public static string OpenPopupEditorFailed =>
            UiLanguage.Choose("无法打开弹窗编辑器", "Could Not Open the Popup Editor");
        public static string InvalidCallNameHelp =>
            UiLanguage.Choose("调用名只能包含英文字母、数字和下划线，且必须以字母或下划线开头，例如 confirm。", "A call name must start with an ASCII letter or underscore and contain only ASCII letters, digits, or underscores, for example confirm.");
        public static string DuplicateCallNameInstruction(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("调用名“{0}”已被其他弹窗使用，请换一个名字。", "The call name \"{0}\" is already in use. Choose a different name."), value0);
        public static string ConfirmDeletePopup(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("删除第 {0} 个弹窗？", "Delete popup {0}?"), value0);
        public static string InfinitePopupMustBeLast =>
            UiLanguage.Choose("错误：无限循环弹窗必须是最后一个。", "A popup that loops forever must be last.");
        public static string PopupCount(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} 个弹窗", "Popups: {0}"), value0);
        public static string PopupCountWithoutLogs(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} 个弹窗（无限循环，日志已禁用）", "Popups: {0} (looping enabled, logs disabled)"), value0);
        public static string SelectPlayerLogFolder =>
            UiLanguage.Choose("选择日志输出文件夹", "Select a folder for player logs");
        public static string LogFolderRequired =>
            UiLanguage.Choose("请填写日志文件夹。", "Enter a log folder.");
        public static string InvalidLogFolderPrefix =>
            UiLanguage.Choose("日志文件夹路径无效：\n", "Invalid log folder path:\n");
        public static string ConfirmCreateLogFolder(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("日志文件夹不存在：\n{0}\n\n是否创建？", "The log folder does not exist:\n{0}\n\nCreate it?"), value0);
        public static string CreateLogFolderFailedPrefix =>
            UiLanguage.Choose("无法创建日志文件夹：\n", "Could not create the log folder:\n");
        public static string InfinitePopupOrderHelp =>
            UiLanguage.Choose("无限循环弹窗必须是最后一个。\n\n它后面的弹窗永远不会执行，请调整顺序。", "A popup that loops forever must be last.\n\nAny popup after it will never run.");
        public static string InvalidRepeatCount(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("第 {0} 个弹窗的弹出次数必须是正整数。", "The repeat count for popup {0} must be a positive integer."), value0);
        public static string MissingDllIntro =>
            UiLanguage.Choose("找不到 ErrorReportMain.dll。\n\n", "ErrorReportMain.dll was not found.\n\n");
        public static string DllLocationInstruction =>
            UiLanguage.Choose("请先构建 x64 Release 版本的 DLL，并把 DLL 放在启动器同目录，", "Build the x64 Release DLL and put it beside the launcher, ");
        public static string AlternateDllLocation =>
            UiLanguage.Choose("或者放在项目的 x64\\Release 目录。", "or in the project's x64\\Release folder.");
        public static string WrongDllArchitectureIntro =>
            UiLanguage.Choose("找到的 ErrorReportMain.dll 不是 x64 版本。\n\n", "The selected ErrorReportMain.dll is not x64.\n\n");
        public static string UseX64DllInstruction =>
            UiLanguage.Choose("当前启动器是 x64，请使用 x64 Release 构建的 DLL。", "Use the x64 Release DLL with this launcher.");
        public static string GeneratePlayer =>
            UiLanguage.Choose("生成播放器", "Generate Player");
        public static string Canceled =>
            UiLanguage.Choose("已取消", "Canceled");
        public static string GeneratedFilePrefix =>
            UiLanguage.Choose("已生成：", "Generated: ");
        public static string GenerationFailedPrefix =>
            UiLanguage.Choose("生成失败：\n", "Could not generate the player:\n");
        public static string EditMenu =>
            UiLanguage.Choose("编辑(&E)", "&Edit");
        public static string GenerateMenu =>
            UiLanguage.Choose("生成(&G)", "&Generate");
        public static string AddPopupMenuItem =>
            UiLanguage.Choose("添加弹窗…", "Add Popup…");
        public static string EditPopupMenuItem =>
            UiLanguage.Choose("编辑弹窗…", "Edit Popup…");
        public static string DeletePopupMenuItem =>
            UiLanguage.Choose("删除弹窗…", "Delete Popup…");
        public static string HelpMenu =>
            UiLanguage.Choose("帮助(&H)", "&Help");
        public static string AboutMenuItem =>
            UiLanguage.Choose("关于 ErrorReportMain…", "About ErrorReportMain…");
        public static string OpenGitHubRepository =>
            UiLanguage.Choose("打开 GitHub 仓库", "Open GitHub Repository");
        public static string AboutTitle =>
            UiLanguage.Choose("关于 ErrorReportMain", "About ErrorReportMain");
        public static string LauncherName =>
            UiLanguage.Choose("ErrorReportMain 官方启动器", "ErrorReportMain Launcher");
        public static string LauncherDescription =>
            UiLanguage.Choose("制作 Windows 弹窗并生成可独立运行的 EXE，支持顺序播放和 C++ 流程。", "Create Windows popups and generate standalone EXEs. Supports Sequential and C++ Flow projects.");
        public static string BuildVersion =>
            UiLanguage.Choose("构建版本", "Build Version");
        public static string Maintainers =>
            UiLanguage.Choose("维护者", "Maintainers");
        public static string License =>
            UiLanguage.Choose("许可证", "License");
        public static string Runtime =>
            UiLanguage.Choose("运行环境", "Runtime");
        public static string Unknown =>
            UiLanguage.Choose("未知", "Unknown");
        public static string BrowserFailurePrefix =>
            UiLanguage.Choose("无法打开默认浏览器。\n\n", "Could not open the default browser.\n\n");
        public static string SaveProject =>
            UiLanguage.Choose("保存项目", "Save Project");
        public static string SaveProjectAs =>
            UiLanguage.Choose("项目另存为…", "Save Project As…");
        public static string OpenProjectFolder =>
            UiLanguage.Choose("打开项目文件夹", "Open Project Folder");
        public static string SaveAndExit =>
            UiLanguage.Choose("保存并退出", "Save and Exit");
        public static string ProjectMenu =>
            UiLanguage.Choose("项目(&P)", "&Project");
        public static string NewProject =>
            UiLanguage.Choose("新建项目", "New Project");
        public static string OpenProjectMenuItem =>
            UiLanguage.Choose("打开项目…", "Open Project…");
        public static string RecentProjects =>
            UiLanguage.Choose("最近打开的项目", "Recent Projects");
        public static string NoRecentProjects =>
            UiLanguage.Choose("暂无最近打开的项目", "No recent projects");
        public static string OpenProjectTitle =>
            UiLanguage.Choose("打开 ErrorReportMain 项目", "Open ErrorReportMain Project");
        public static string OpenProjectFailedPrefix =>
            UiLanguage.Choose("无法打开项目。\n\n", "Could not open the project.\n\n");
        public static string OpenProjectFailed =>
            UiLanguage.Choose("打开项目失败", "Open Project Failed");
        public static string SelectProjectParentAndName =>
            UiLanguage.Choose("选择项目文件夹的上级目录和项目名", "Choose the parent folder and enter a project name");
        public static string SaveProjectFailedPrefix =>
            UiLanguage.Choose("无法保存项目。\n\n", "Could not save the project.\n\n");
        public static string SaveProjectFailed =>
            UiLanguage.Choose("保存项目失败", "Save Project Failed");
        public static string ProjectFolderUnavailable =>
            UiLanguage.Choose("项目文件夹已移动、删除或无法访问。", "The project folder was moved, deleted, or is inaccessible.");
        public static string OpenProjectFolderFailed =>
            UiLanguage.Choose("无法打开项目文件夹", "Could Not Open the Project Folder");
        public static string NewProjectWindowTitle =>
            UiLanguage.Choose("新建项目 — ErrorReportMain 官方启动器", "New Project — ErrorReportMain Launcher");
        public static string UntitledProject =>
            UiLanguage.Choose("未命名项目", "Untitled Project");
        public static string ProjectWindowTitle(object value0, object value1, object value2) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0}{1} · {2} — ErrorReportMain 官方启动器", "{0}{1} · {2} — ErrorReportMain Launcher"), value0, value1, value2);
        public static string ConfirmSaveChanges =>
            UiLanguage.Choose("当前项目有未保存的修改。现在保存吗？", "The current project has unsaved changes. Save them now?");
        public static string ExecutablePathRequired =>
            UiLanguage.Choose("可执行文件路径为空。", "The executable path is empty.");
        public static string TooManyPopups =>
            UiLanguage.Choose("弹窗数量过多。", "The project contains too many popups.");
        public static string ShowPopupFailedPrefix =>
            UiLanguage.Choose("播放弹窗失败：\n", "Could not show the popup:\n");
        public static string NativePopupFailed(int index, string function, int result) => UiLanguage.Choose(
            $"第 {index} 个弹窗显示失败，{function} 返回 {result}。已停止播放。",
            $"Popup {index} could not be displayed. {function} returned {result}. Playback stopped.");
        public static string PlaySequenceFailedPrefix =>
            UiLanguage.Choose("播放弹窗组失败：\n", "Could not play the popup sequence:\n");
        public static string EmptyPopupSequence =>
            UiLanguage.Choose("弹窗组为空。", "The popup sequence is empty.");
        public static string PositiveRepeatCountRequired =>
            UiLanguage.Choose("弹窗次数必须是正整数。", "The repeat count must be a positive integer.");
        public static string InfinitePopupOrderError =>
            UiLanguage.Choose("无限循环弹窗必须是最后一个；它后面的弹窗永远不会执行。", "A popup that loops forever must be last because subsequent popups never run.");
        public static string EmptyLogFolder =>
            UiLanguage.Choose("日志文件夹为空。", "The log folder is empty.");
        public static string LoadLibraryFailedPrefix =>
            UiLanguage.Choose("无法加载 ", "Could not load ");
        public static string MissingDllExportPrefix =>
            UiLanguage.Choose("找不到 DLL 导出函数：", "DLL export not found: ");
        public static string UnknownProgram =>
            UiLanguage.Choose("未知程序", "Unknown program");
        public static string UnknownModule =>
            UiLanguage.Choose("未知模块", "Unknown module");
        public static string UnknownException =>
            UiLanguage.Choose("未知异常", "Unknown exception");
        public static string EditPopup =>
            UiLanguage.Choose("编辑弹窗", "Edit Popup");
        public static string AddPopup =>
            UiLanguage.Choose("添加弹窗", "Add Popup");
        public static string MissingDllPopupType =>
            UiLanguage.Choose("DllMissingError — 缺少 DLL", "DllMissingError — Missing DLL");
        public static string ApplicationExceptionPopupType =>
            UiLanguage.Choose("ExeError — 应用程序异常", "ExeError — Application Exception");
        public static string MemoryErrorPopupType =>
            UiLanguage.Choose("MemoryError — 内存错误", "MemoryError — Memory Error");
        public static string CustomDialogPopupType =>
            UiLanguage.Choose("CustomError — 自定义窗口", "CustomError — Custom Dialog");
        public static string StandardMessageBoxPopupType =>
            UiLanguage.Choose("CustomMessageBox — 标准消息框", "CustomMessageBox — Standard Message Box");
        public static string CustomError =>
            UiLanguage.Choose("自定义错误", "Custom Error");
        public static string DefaultCustomMessage =>
            UiLanguage.Choose("这里是可以自定义的正文。\r\n可以换行。", "Enter your own message here.\r\nMultiple lines are supported.");
        public static string None =>
            UiLanguage.Choose("无", "None");
        public static string Information =>
            UiLanguage.Choose("信息", "Information");
        public static string Question =>
            UiLanguage.Choose("问号", "Question");
        public static string ShowHelpButton =>
            UiLanguage.Choose("显示帮助按钮", "Show Help Button");
        public static string HideCloseButton =>
            UiLanguage.Choose("隐藏右上角关闭按钮", "Hide Close Button");
        public static string Cancel =>
            UiLanguage.Choose("取消", "Cancel");
        public static string Yes =>
            UiLanguage.Choose("是", "Yes");
        public static string No =>
            UiLanguage.Choose("否", "No");
        public static string Retry =>
            UiLanguage.Choose("重试", "Retry");
        public static string Ignore =>
            UiLanguage.Choose("忽略", "Ignore");
        public static string Abort =>
            UiLanguage.Choose("中止", "Abort");
        public static string Continue =>
            UiLanguage.Choose("继续", "Continue");
        public static string CustomButtonHelp =>
            UiLanguage.Choose("填写按钮文字，用 | 分隔，最多 8 个。留空时使用上面的常用按钮。", "Enter up to 8 labels separated by |. Leave blank to use the selected buttons above.");
        public static string RuntimeLogDisablesFolderExplanation =>
            UiLanguage.Choose("勾选后，生成的程序会把日志写在它自己所在的文件夹，此时日志文件夹输入框被禁用；\n", "When checked, the player writes logs beside its executable and the log folder field is disabled.\n");
        public static string SelectedLogFolderExplanation =>
            UiLanguage.Choose("取消勾选则日志固定写在上面指定的日志文件夹。", "Otherwise it uses the selected log folder.");
        public static string GeneratePopupExe =>
            UiLanguage.Choose("生成 .exe", "Generate EXE");
        public static string PopupSettings =>
            UiLanguage.Choose("弹窗设置", "Popup Settings");
        public static string LivePreview =>
            UiLanguage.Choose("实时预览", "Live Preview");
        public static string InvalidCallName =>
            UiLanguage.Choose("调用名无效", "Invalid Call Name");
        public static string MaximumCustomButtons =>
            UiLanguage.Choose("最多可配置 8 个按钮。", "A popup can have up to 8 buttons.");
        public static string PopupType =>
            UiLanguage.Choose("弹窗类型", "Popup Type");
        public static string Program =>
            UiLanguage.Choose("程序名", "Program");
        public static string MissingModule =>
            UiLanguage.Choose("缺失模块", "Missing Module");
        public static string ExceptionName =>
            UiLanguage.Choose("异常名", "Exception Name");
        public static string ErrorCode =>
            UiLanguage.Choose("错误代码", "Error Code");
        public static string Address =>
            UiLanguage.Choose("地址", "Address");
        public static string InstructionAddress =>
            UiLanguage.Choose("指令地址", "Instruction Address");
        public static string ReferencedAddress =>
            UiLanguage.Choose("被引用地址", "Referenced Address");
        public static string AccessType =>
            UiLanguage.Choose("访问类型", "Access Type");
        public static string Title =>
            UiLanguage.Choose("标题", "Title");
        public static string Message =>
            UiLanguage.Choose("正文", "Message");
        public static string Icon =>
            UiLanguage.Choose("图标", "Icon");
        public static string Buttons =>
            UiLanguage.Choose("按钮", "Buttons");
        public static string CustomButtons =>
            UiLanguage.Choose("自定义按钮", "Custom Buttons");
        public static string Options =>
            UiLanguage.Choose("选项", "Options");
        public static string ButtonSet =>
            UiLanguage.Choose("按钮组合", "Button Set");
        public static string SystemErrorTitle(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} - 系统错误", "{0} - System Error"), value0);
        public static string MissingDllBody(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("无法启动此程序，因为计算机中丢失 {0}。尝试重新安装该程序以解决此问题。", "The program cannot start because {0} is missing from your computer. Try reinstalling the program to fix this problem."), value0);
        public static string UnknownCode =>
            UiLanguage.Choose("未知代码", "Unknown code");
        public static string UnknownAddress =>
            UiLanguage.Choose("未知地址", "Unknown address");
        public static string ApplicationErrorTitle(object value0) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("{0} - 应用程序错误", "{0} - Application Error"), value0);
        public static string ApplicationErrorBody(object value0, object value1, object value2) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("应用程序发生异常 {0} ({1})，位置为 {2}。\r\n\r\n", "The application encountered an exception {0} ({1}) at {2}.\r\n\r\n"), value0, value1, value2);
        public static string TerminateOrDebugInstructions =>
            UiLanguage.Choose("要终止程序，请单击“确定”。\r\n要调试程序，请单击“取消”。", "Click OK to terminate the program.\r\nClick Cancel to debug the program.");
        public static string MemoryErrorBody(object value0, object value1, object value2) =>
            string.Format(CultureInfo.CurrentCulture, UiLanguage.Choose("\"{0}\" 指令引用的 \"{1}\" 内存。该内存不能为 \"{2}\"。\r\n\r\n", "The instruction at \"{0}\" referenced memory at \"{1}\". The memory could not be \"{2}\".\r\n\r\n"), value0, value1, value2);
        public static string OkCancelButtons =>
            UiLanguage.Choose("确定|取消", "OK|Cancel");
        public static string YesNoButtons =>
            UiLanguage.Choose("是|否", "Yes|No");
        public static string YesNoCancelButtons =>
            UiLanguage.Choose("是|否|取消", "Yes|No|Cancel");
        public static string RetryCancelButtons =>
            UiLanguage.Choose("重试|取消", "Retry|Cancel");
        public static string AbortRetryIgnoreButtons =>
            UiLanguage.Choose("中止|重试|忽略", "Abort|Retry|Ignore");
        public static string CancelTryAgainContinueButtons =>
            UiLanguage.Choose("取消|再试一次|继续", "Cancel|Try Again|Continue");
        public static string Help =>
            UiLanguage.Choose("帮助", "Help");
        public static string DragToReorder =>
            UiLanguage.Choose("拖动排序", "Drag to Reorder");
        public static string ProjectFileTypeName =>
            UiLanguage.Choose("ErrorReportMain 项目", "ErrorReportMain Project");
    }
}
