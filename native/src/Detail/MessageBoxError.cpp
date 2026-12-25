#include "pch.h"

#include "ErrorReport/Detail/MessageBoxError.h"

namespace errorreport::detail {
HWND GetErrorMessageOwner() noexcept {
    if (HWND active = ::GetActiveWindow(); active != nullptr) {
        return active;
    }

    const HWND foreground = ::GetForegroundWindow();
    if (foreground == nullptr) {
        return nullptr;
    }

    DWORD processId = 0;
    ::GetWindowThreadProcessId(foreground, &processId);
    return processId == ::GetCurrentProcessId() ? foreground : nullptr;
}

std::wstring ToWString(const wchar_t* value, const wchar_t* fallback) {
    if (value != nullptr && value[0] != L'\0') {
        return std::wstring(value);
    }
    return std::wstring(fallback != nullptr ? fallback : L"");
}

std::wstring MakeErrorTitle(const wchar_t* errorProgram, const wchar_t* category) {
    std::wstring title = ToWString(errorProgram, LocalizedText(L"未知程序", L"Unknown program"));
    title += L" - ";
    title += ToWString(category, LocalizedText(L"错误", L"Error"));
    return title;
}

int ShowErrorBox(const wchar_t* errorProgram, const wchar_t* category, const std::wstring& text, unsigned int flags) {
    const std::wstring title = MakeErrorTitle(errorProgram, category);
    return ::MessageBoxW(GetErrorMessageOwner(), text.c_str(), title.c_str(), flags);
}

int ShowFallbackErrorBox(unsigned int flags) noexcept {
    return ::MessageBoxW(GetErrorMessageOwner(),
        LocalizedText(L"发生错误，但无法显示详细信息。", L"An error occurred and its details could not be displayed."),
        LocalizedText(L"应用程序错误", L"Application Error"), flags);
}

} // namespace errorreport::detail
