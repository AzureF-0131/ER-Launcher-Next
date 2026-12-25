#include "PopupFlow.h"
#include "framework.h"
#include "ErrorReport/Detail/MessageBoxError.h"

#include <exception>

std::wstring_view StandardButtonLabel(int result) {
    // Preserve the result strings for flows that compare PopupResult.button directly.
    switch (result) {
    case IDOK: return L"确定";
    case IDCANCEL: return L"取消";
    case IDYES: return L"是";
    case IDNO: return L"否";
    case IDABORT: return L"中止";
    case IDRETRY: return L"重试";
    case IDIGNORE: return L"忽略";
    case IDTRYAGAIN: return L"再试一次";
    case IDCONTINUE: return L"继续";
    default: return {};
    }
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    using errorreport::detail::LocalizedText;
    const wchar_t* title = LocalizedText(L"C++ 弹窗流程错误", L"C++ Popup Flow Error");
    try {
        RunFlow();
        return 0;
    } catch (const std::exception& error) {
        wchar_t message[2048];
        const int capacity = static_cast<int>(sizeof(message) / sizeof(message[0]));
        if (::MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, error.what(), -1, message, capacity) > 0 ||
            ::MultiByteToWideChar(CP_ACP, 0, error.what(), -1, message, capacity) > 0) {
            ::MessageBoxW(nullptr, message, title, MB_OK | MB_ICONERROR);
        } else {
            ::MessageBoxA(nullptr, error.what(), nullptr, MB_OK | MB_ICONERROR);
        }
    } catch (...) {
        ::MessageBoxW(nullptr, LocalizedText(L"运行 C++ 弹窗流程失败。", L"The C++ popup flow failed."), title, MB_OK | MB_ICONERROR);
    }
    return 1;
}
