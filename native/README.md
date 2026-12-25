# ErrorReportMain.dll 开发指南

`ErrorReportMain.dll` 是 [ER Launcher Next](../README.md) 使用的 Windows 弹窗库。你可以在程序中直接调用它，显示系统错误样式的对话框、标准消息框或自定义窗口。调用会等待用户选择，再返回结果。异常捕获、日志记录、终止程序和启动调试器等操作由调用方负责。

**选择与调用进程同架构的 DLL。** 即使运行在 64 位 Windows 上，32 位应用也要用 Win32 构建。ER Launcher Next 使用 x64 版本。

## 构建 DLL

安装带「使用 C++ 的桌面开发」工作负载的 Visual Studio 或 Build Tools。在开发者命令提示符中进入**仓库根目录**，按需运行以下命令。本文中的命令都从仓库根目录执行。

```cmd
msbuild native\ErrorReportMain.vcxproj /m /p:Configuration=Release /p:Platform=x64
msbuild native\ErrorReportMain.vcxproj /m /p:Configuration=Release /p:Platform=Win32
```

也可以在 Visual Studio 中打开 [ErrorReportMain.slnx](ErrorReportMain.slnx)。解决方案中的 `x86` 对应工程的 `Win32`。

| 调用进程 | Release 输出目录 |
| --- | --- |
| 64 位 | `native\bin\x64\Release\` |
| 32 位 | `native\bin\Win32\Release\` |

运行时把 `ErrorReportMain.dll` 放在调用程序旁边。C 和 C++ 链接时还需要同目录的导入库 `ErrorReportMain.lib` 以及 [公共头文件](include/ErrorReport.h)。`ErrorReportMain.pdb` 用于调试。

## 调用示例

### C++

将以下代码保存为仓库根目录的 `demo.cpp`，在 x64 开发者命令提示符中编译。示例 EXE 会生成在 DLL 旁边。

```cpp
#include <ErrorReport.h>

int main() {
    int result = DllMissingError(L"Demo.exe", L"MSVCP140.dll");
    return result == 0 ? 1 : 0;
}
```

```cmd
cl /nologo /utf-8 /EHsc /Inative\include demo.cpp native\bin\x64\Release\ErrorReportMain.lib /Fonative\bin\x64\Release\demo.obj /Fenative\bin\x64\Release\demo.exe
native\bin\x64\Release\demo.exe
```

### C#

把项目的目标平台设为 x64 或 x86，复制对应 DLL 到程序输出目录。下面的消息框返回 `6`（是）、`7`（否）或 `2`（取消）。

```csharp
using System.Runtime.InteropServices;

internal static class Program
{
    [DllImport("ErrorReportMain.dll", CharSet = CharSet.Unicode,
        ExactSpelling = true, CallingConvention = CallingConvention.Cdecl)]
    private static extern int CustomMessageBox(
        string title, string text, string icon, string buttons);

    private static void Main()
    {
        int answer = CustomMessageBox("保存文档", "是否保存更改？", "question", "yesnocancel");
        System.Console.WriteLine(answer);
    }
}
```

### Python

将与 Python 解释器位数相同的 DLL 放在脚本旁边。自定义按钮按从左到右的顺序编号。

```python
import ctypes
from pathlib import Path

dll_path = Path(__file__).resolve().with_name("ErrorReportMain.dll")
dll = ctypes.CDLL(str(dll_path))
dll.CustomError.argtypes = [ctypes.c_wchar_p] * 4 + [ctypes.c_int]
dll.CustomError.restype = ctypes.c_int

choice = dll.CustomError("示例", "请选择一个操作。", "info", "继续|取消", 0)
print(choice)  # 0 = 继续，1 = 取消，-1 = 关闭，-2 = 失败
```

## 六个导出函数

所有接口使用 C 链接、`__cdecl` 调用约定，返回 `int`。字符串参数为以空字符结尾的 Windows 宽字符串（`const wchar_t*`）。完整声明见 [ErrorReport.h](include/ErrorReport.h)。

| 函数 | 参数顺序 | 返回值 |
| --- | --- | --- |
| `DllMissingError` | `ErrorProgram`、`MissingDll` | `IDOK`，失败为 `0` |
| `ExeError` | `ErrorProgram`、`ErrorName`、`ErrorCode`、`Address` | `IDOK` 或 `IDCANCEL`，失败为 `0` |
| `MemoryError` | `ErrorProgram`、`Operate`、`Address`、`CannotBe` | `IDOK` 或 `IDCANCEL`，失败为 `0` |
| `CustomMessageBox` | `Title`、`Text`、`Icon`、`Buttons` | Windows 按钮 ID，显示失败为 `0`，按钮组合无效为 `-2` |
| `CustomError` | `Title`、`Text`、`Icon`、`Buttons`、`HideCloseButton` | 从 `0` 开始的按钮索引，关闭为 `-1`，失败为 `-2` |
| `CustomErrorWithIcon` | `Title`、`Text`、`IconImage`、`IconSize`、`Buttons`、`HideCloseButton` | 同 `CustomError` |

**判断结果时注意 `0` 的含义。** 对最后两个接口，`0` 表示选中第一个按钮。对其余四个接口，`0` 表示显示失败。

### 系统错误样式

前三个函数用 `ErrorProgram` 生成标题。内置文案在 Windows 显示语言为简体中文时使用中文，其他情况下使用英文。空指针或空字符串会触发默认值。

| 参数 | 含义 | 简体中文环境下的默认值 |
| --- | --- | --- |
| `ErrorProgram` | 标题中的程序名 | 未知程序 |
| `MissingDll` | 缺少的 DLL 或模块名 | 未知模块 |
| `ErrorName` | 异常名称或编号 | 未知异常 |
| `ErrorCode` | 附加错误码或描述 | 未知代码 |
| `Address`（`ExeError`） | 出错位置 | 未知地址 |
| `Operate`（`MemoryError`） | 指令地址 | `0x00000000` |
| `Address`（`MemoryError`） | 被引用的内存地址 | `0x00000000` |
| `CannotBe` | 访问类型，例如 `read` 或 `written` | `read` |

### 标准消息框

`CustomMessageBox` 使用 Windows 的标准按钮组合。按钮文字跟随系统语言，默认组合为 `ok`。可以追加 `|help`，例如 `yesno|help`。点击「帮助」触发系统帮助事件，消息框继续等待用户选择。

| `Buttons` | 按钮 ID |
| --- | --- |
| `ok` | 确定 1 |
| `okcancel` | 确定 1、取消 2 |
| `abortretryignore` | 中止 3、重试 4、忽略 5 |
| `yesnocancel` | 是 6、否 7、取消 2 |
| `yesno` | 是 6、否 7 |
| `retrycancel` | 重试 4、取消 2 |
| `canceltrycontinue` | 取消 2、再试一次 10、继续 11 |

### 自定义窗口

`CustomError` 和 `CustomErrorWithIcon` 用 `|` 分隔按钮文字，例如 `L"重试|取消"`。空段会被忽略，未提供有效按钮时默认显示「确定」。最多支持 8 个按钮，超过时返回 `-2`。用 `&` 标记快捷键，显示字面上的 `&` 时写成 `&&`。正文较长时可滚动阅读。

- Enter 激活默认按钮，初始为第一个按钮。
- 当 `HideCloseButton` 为 `0` 时，Esc 选择最后一个按钮，点击关闭按钮或按 Alt+F4 返回 `-1`。
- 当 `HideCloseButton` 为非零整数时，窗口隐藏关闭按钮，忽略 Alt+F4 和 Esc。

### 标题、正文和图标

三个 `Custom` 接口的标题默认为「错误」或「Error」，正文默认为空。`CustomMessageBox` 和 `CustomError` 的 `Icon` 可用 `error`、`warning`、`info`（或 `information`）、`question`、`none`，忽略大小写。省略图标或传入未知名称时不显示图标。提示音由系统声音方案决定。

[CustomErrorWithIcon](include/ErrorReport/CustomError.h) 接收单幅 `RT_ICON` 图像。`IconImage` 是指向 DIB 或 PNG 数据的 `const unsigned char*`，`IconSize` 是以字节计的 `unsigned int`。从 `.ico` 文件中选取一幅图像时，只传入对应图像的数据，去掉文件头和图像目录。空指针或长度为零时返回 `-2`。

## 链接与兼容性

- **动态加载**。用 `LoadLibraryW` 加载可信路径的 DLL，再用 `GetProcAddress` 查找函数。函数指针签名应与头文件一致。[ErrorReportMain.def](ErrorReportMain.def) 固定了 x86 和 x64 的导出名，兼容 `DLL_MISSING_ERROR`、`EXE_ERROR`、`MEMORY_ERROR`、`CUSTOM_ERROR` 和 `CUSTOM_MESSAGEBOX`。可运行 `dumpbin /exports native\bin\x64\Release\ErrorReportMain.dll` 检查。
- **直接编入程序**。定义 `ERRORREPORTMAIN_STATIC`，添加 `native` 和 `native\include` 到包含目录，递归编译 [src/](src/) 中除 `dllmain.cpp` 之外的实现文件。C++ 流程播放器采用这种方式。DLL 工程使用 C++20、Unicode、UTF-8 和静态 CRT，公共头文件也支持 C17。
- **系统主题和缩放**。窗口跟随宿主程序的控件主题。要启用当前系统主题，请在宿主 EXE 的 manifest 中声明 `Microsoft.Windows.Common-Controls` 6.0。自定义窗口按显示器 DPI 布局，宿主的 DPI 感知设置也会影响缩放。
- **Windows 7 SP1**。工程将 Win32 API 目标设为 `0x0601`，运行时查找较新的 DPI 接口，并在不可用时使用旧版 API。实际兼容性仍需在目标机器验证。

本项目采用 [MIT 许可证](../LICENSE)。
