#pragma once

#include <string_view>

enum class PopupButton {
    Ok, Cancel, Yes, No, Retry, Abort, Ignore, TryAgain, Continue, Help, Closed,
};

inline constexpr auto OK = PopupButton::Ok;
inline constexpr auto CANCEL = PopupButton::Cancel;
inline constexpr auto YES = PopupButton::Yes;
inline constexpr auto NO = PopupButton::No;
inline constexpr auto RETRY = PopupButton::Retry;
inline constexpr auto ABORT = PopupButton::Abort;
inline constexpr auto CONTINUE = PopupButton::Continue;
inline constexpr auto HELP = PopupButton::Help;
inline constexpr auto CLOSED = PopupButton::Closed;

struct PopupResult {
    int code;
    std::wstring_view button;
};

namespace popup_flow_detail {

constexpr bool MatchesLabel(std::wstring_view label, std::wstring_view chinese, std::wstring_view english) noexcept {
    if (label == chinese) {
        return true;
    }
    if (label.size() != english.size()) {
        return false;
    }
    for (std::size_t i = 0; i < label.size(); ++i) {
        wchar_t ch = label[i];
        if (ch >= L'A' && ch <= L'Z') {
            ch += L'a' - L'A';
        }
        if (ch != english[i]) {
            return false;
        }
    }
    return true;
}

} // namespace popup_flow_detail

constexpr bool operator==(PopupResult result, PopupButton choice) noexcept {
    using popup_flow_detail::MatchesLabel;
    switch (choice) {
    case PopupButton::Ok: return MatchesLabel(result.button, L"确定", L"ok");
    case PopupButton::Cancel: return MatchesLabel(result.button, L"取消", L"cancel");
    case PopupButton::Yes: return MatchesLabel(result.button, L"是", L"yes");
    case PopupButton::No: return MatchesLabel(result.button, L"否", L"no");
    case PopupButton::Retry: return MatchesLabel(result.button, L"重试", L"retry");
    case PopupButton::Abort: return MatchesLabel(result.button, L"中止", L"abort");
    case PopupButton::Ignore: return MatchesLabel(result.button, L"忽略", L"ignore");
    case PopupButton::TryAgain: return MatchesLabel(result.button, L"再试一次", L"try again");
    case PopupButton::Continue: return MatchesLabel(result.button, L"继续", L"continue");
    case PopupButton::Help: return MatchesLabel(result.button, L"帮助", L"help");
    case PopupButton::Closed: return result.code == -1 && result.button.empty();
    }
    return false;
}

constexpr bool operator==(PopupButton choice, PopupResult result) noexcept {
    return result == choice;
}

constexpr bool operator!=(PopupResult result, PopupButton choice) noexcept {
    return !(result == choice);
}

constexpr bool operator!=(PopupButton choice, PopupResult result) noexcept {
    return result != choice;
}

// 名称在启动器里设置。每次调用显示一次窗口，并等待用户操作。
// code 是原始返回值。自定义窗口关闭时为 -1，button 为空。
PopupResult show(std::string_view name);

void RunFlow();
