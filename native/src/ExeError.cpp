#include "pch.h"

#include "ErrorReport/ExeError.h"

#include "ErrorReport/Detail/MessageBoxError.h"

int ExeError(const wchar_t* ErrorProgram, const wchar_t* ErrorName, const wchar_t* ErrorCode, const wchar_t* Address) {
    using errorreport::detail::ShowErrorBox;
    using errorreport::detail::ShowFallbackErrorBox;
    using errorreport::detail::ToWString;
    using errorreport::detail::LocalizedText;

    try {
        std::wstring text = LocalizedText(L"应用程序发生异常 ", L"The application encountered an exception ");
        text += ToWString(ErrorName, LocalizedText(L"未知异常", L"unknown exception"));
        text += L" (";
        text += ToWString(ErrorCode, LocalizedText(L"未知代码", L"unknown code"));
        text += LocalizedText(L")，位置为 ", L") at ");
        text += ToWString(Address, LocalizedText(L"未知地址", L"an unknown address"));
        text += LocalizedText(L"。\n\n要终止程序，请单击“确定”。\n要调试程序，请单击“取消”。",
            L".\n\nClick OK to terminate the program.\nClick Cancel to debug the program.");

        return ShowErrorBox(ErrorProgram, LocalizedText(L"应用程序错误", L"Application Error"), text, MB_OKCANCEL | MB_ICONERROR);
    } catch (...) {
        // 例如内存不足；此时连详细文本都构造不出来，退回固定文本。
        return ShowFallbackErrorBox(MB_OK | MB_ICONERROR);
    }
}
