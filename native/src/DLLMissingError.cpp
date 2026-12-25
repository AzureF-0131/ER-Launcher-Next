#include "pch.h"

#include "ErrorReport/DLLMissingError.h"

#include "ErrorReport/Detail/MessageBoxError.h"

int DllMissingError(const wchar_t* ErrorProgram, const wchar_t* MissingDll) {
    using errorreport::detail::ShowErrorBox;
    using errorreport::detail::ShowFallbackErrorBox;
    using errorreport::detail::ToWString;
    using errorreport::detail::LocalizedText;

    try {
        std::wstring text = LocalizedText(L"无法启动此程序，因为计算机中丢失 ", L"The program cannot start because ");
        text += ToWString(MissingDll, LocalizedText(L"未知模块", L"an unknown module"));
        text += LocalizedText(L"。尝试重新安装该程序以解决此问题。",
            L" is missing from your computer. Try reinstalling the program to fix this problem.");

        return ShowErrorBox(ErrorProgram, LocalizedText(L"系统错误", L"System Error"), text, MB_OK | MB_ICONERROR);
    } catch (...) {
        // 例如内存不足；此时连详细文本都构造不出来，退回固定文本。
        return ShowFallbackErrorBox(MB_OK | MB_ICONERROR);
    }
}
