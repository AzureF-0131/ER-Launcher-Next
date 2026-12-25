#include "pch.h"

#include "ErrorReport/MemoryError.h"

#include "ErrorReport/Detail/MessageBoxError.h"

int MemoryError(const wchar_t* ErrorProgram, const wchar_t* Operate, const wchar_t* Address, const wchar_t* CannotBe) {
    using errorreport::detail::ShowErrorBox;
    using errorreport::detail::ShowFallbackErrorBox;
    using errorreport::detail::ToWString;
    using errorreport::detail::LocalizedText;

    try {
        std::wstring text = LocalizedText(L"\"", L"The instruction at \"");
        text += ToWString(Operate, L"0x00000000");
        text += LocalizedText(L"\" 指令引用的 \"", L"\" referenced memory at \"");
        text += ToWString(Address, L"0x00000000");
        text += LocalizedText(L"\" 内存。该内存不能为 \"", L"\". The memory could not be \"");
        text += ToWString(CannotBe, L"read");
        text += LocalizedText(L"\"。\n\n要终止程序，请单击“确定”。\n要调试程序，请单击“取消”。",
            L"\".\n\nClick OK to terminate the program.\nClick Cancel to debug the program.");

        return ShowErrorBox(ErrorProgram, LocalizedText(L"应用程序错误", L"Application Error"), text, MB_OKCANCEL | MB_ICONERROR);
    } catch (...) {
        // 例如内存不足；此时连详细文本都构造不出来，退回固定文本。
        return ShowFallbackErrorBox(MB_OK | MB_ICONERROR);
    }
}
