# ER Launcher Next

ER Launcher Next 用于在 Windows 上制作弹窗并生成独立的 EXE。可以让弹窗按顺序播放，也可以用 C++ 根据用户点击的按钮决定下一步。启动器还提供项目对比、日志查看和音频剪辑等工具。

- **想直接生成可运行的 EXE**，打开 `ER Launcher Next.exe`，参阅[启动器使用指南](Launcher/README.md)。
- **想在自己的程序中显示弹窗**，使用下面的 DLL 接入示例。公共头文件和 DLL 导入库适用于 C 和 C++，其他语言可以通过 C 接口调用。

## 在程序中使用 DLL

启动器使用的 `ErrorReportMain.dll` 提供经典系统错误样式、自定义弹窗和标准消息框。调用方可以读取用户按下的按钮，并负责提供错误信息、捕获异常、记录和恢复。

选择与**调用进程**同架构的 DLL。链接导入库时，给工程添加 `include/` 包含目录和同架构的 `ErrorReportMain.lib`，运行时将 `ErrorReportMain.dll` 放在应用程序所在目录。

### C++

```cpp
#include <ErrorReport.h>

int main() {
    DllMissingError(L"Demo.exe", L"MSVCP140.dll");
    return 0;
}
```

在仓库根目录打开 Visual Studio 的 x64 开发者命令提示符。完成[构建 DLL](#构建-dll)后，将上述代码保存为 `demo.cpp`，即可编译示例。命令会把示例 EXE 放在 DLL 旁边。

```cmd
cl /nologo /utf-8 /EHsc /Iinclude demo.cpp x64\Release\ErrorReportMain.lib /Fe:x64\Release\demo.exe
```

需要按运行时条件加载 DLL 时，用 `LoadLibraryW` 加载受信任的 DLL 路径，再用 `GetProcAddress` 查找函数。函数指针按对应公共头文件的签名声明，并使用 `__cdecl`。

### C#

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

将调用项目明确设为 x64 或 x86，并选择相应的 DLL。这个示例返回 `6`（是）、`7`（否）或 `2`（取消）。

### Python

将 DLL 放在脚本所在目录。DLL 位数要与运行脚本的 Python 解释器一致。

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

## 接口参考

通过 [`ErrorReport.h`](include/ErrorReport.h) 可包含全部五个接口。字符串参数使用 Windows 宽字符 `const wchar_t*`，返回值类型为 `int`。

| 函数 | 参数顺序 | 用途 | 返回值 |
| --- | --- | --- | --- |
| `DllMissingError` | `ErrorProgram`、`MissingDll` | 显示缺少 DLL 的系统错误 | `IDOK`，显示失败为 `0` |
| `ExeError` | `ErrorProgram`、`ErrorName`、`ErrorCode`、`Address` | 显示应用程序异常及出错地址 | `IDOK` 或 `IDCANCEL`，显示失败为 `0` |
| `MemoryError` | `ErrorProgram`、`Operate`、`Address`、`CannotBe` | 显示内存访问错误 | `IDOK` 或 `IDCANCEL`，显示失败为 `0` |
| `CustomError` | `Title`、`Text`、`Icon`、`Buttons`、`HideCloseButton` | 显示带自定义按钮文字的弹窗 | 从 `0` 开始的按钮索引、`-1`（关闭）或 `-2`（失败） |
| `CustomMessageBox` | `Title`、`Text`、`Icon`、`Buttons` | 用标准 Windows 按钮组合显示消息框 | Windows 按钮 ID、`0`（显示失败）或 `-2`（按钮组合无效） |

### 系统错误样式

前三个接口在标题栏显示「程序名 - 系统错误」或「程序名 - 应用程序错误」。空指针和空字符串会使用默认文本。

| 参数 | 内容 | 默认值 |
| --- | --- | --- |
| `ErrorProgram` | 显示在标题栏的程序名 | `未知程序` |
| `MissingDll` | 缺少的 DLL 或模块名 | `未知模块` |
| `ErrorName` | 异常名称或编号 | `未知异常` |
| `ErrorCode` | 附加错误码或描述 | `未知代码` |
| `Address`（`ExeError`） | 出错地址 | `未知地址` |
| `Operate`（`MemoryError`） | 指令地址 | `0x00000000` |
| `Address`（`MemoryError`） | 被引用的内存地址 | `0x00000000` |
| `CannotBe` | 访问类型，例如 `read` 或 `written` | `read` |

### 自定义弹窗与标准消息框

两个接口都接受标题、正文、系统图标和按钮设置。标题默认为「错误」，正文默认为空。`Icon` 可用 `error`、`warning`、`info`（也可写 `information`）、`question` 或 `none`，大小写均可。省略图标或使用 `none` 时，正文旁不显示图标。提示音由系统声音方案决定。

**`CustomError`** 使用 `|` 分隔按钮，例如 `L"重试|取消"`。最多支持 8 个按钮，按输入顺序排成一行。未指定按钮时使用「确定」。按钮索引从左到右从 `0` 开始，`&` 可标记快捷键，显示字面上的 `&` 时写成 `&&`。正文较长时可以滚动阅读。

| 操作 | 行为 |
| --- | --- |
| Enter | 激活默认按钮。第一个按钮是初始默认项 |
| Esc | 允许关闭时选中最后一个按钮 |
| X 或 Alt+F4 | 允许关闭时返回 `-1` |
| `HideCloseButton` 为非零 | 隐藏关闭按钮并忽略关闭操作及 Esc |

**`CustomMessageBox`** 接受 `ok`、`okcancel`、`abortretryignore`、`yesnocancel`、`yesno`、`retrycancel` 和 `canceltrycontinue`。默认使用 `ok`。按钮文字跟随 Windows 语言，可以在组合末尾加 `|help`。点击「帮助」会触发系统帮助事件，消息框会继续等待。

常见 Windows 返回值为 `IDOK`（`1`）、`IDCANCEL`（`2`）、`IDYES`（`6`）和 `IDNO`（`7`）。其余组合返回 `IDABORT`、`IDRETRY`、`IDIGNORE`、`IDTRYAGAIN` 或 `IDCONTINUE`。

### 导出名称与兼容调用

[`ErrorReportMain.def`](ErrorReportMain.def) 固定了 x86 和 x64 的 C 导出名。旧的 `DLL_MISSING_ERROR`、`EXE_ERROR`、`MEMORY_ERROR`、`CUSTOM_ERROR` 和 `CUSTOM_MESSAGEBOX` 仍可作为别名调用。

## 构建 DLL

在 Windows 上安装带「使用 C++ 的桌面开发」工作负载的 Visual Studio 或 Build Tools，然后在开发者命令提示符中进入仓库根目录。DLL 工程使用 C++20、Unicode、UTF-8 和静态 CRT，公共头文件也可由 C17 调用。

```powershell
# x64
msbuild ErrorReportMain.vcxproj /m /p:Configuration=Release /p:Platform=x64

# x86
msbuild ErrorReportMain.vcxproj /m /p:Configuration=Release /p:Platform=Win32
```

也可以打开 [`ErrorReportMain.slnx`](ErrorReportMain.slnx) 在 Visual Studio 中构建。解决方案把 32 位平台写作 `x86`，直接构建 `.vcxproj` 时使用 `Win32`。

| 架构 | Release 输出目录 | 文件 |
| --- | --- | --- |
| x64 | `x64\Release\` | `ErrorReportMain.dll`、`ErrorReportMain.lib`、`ErrorReportMain.pdb` |
| x86 | `Release\` | `ErrorReportMain.dll`、`ErrorReportMain.lib`、`ErrorReportMain.pdb` |

可用 `dumpbin /exports x64\Release\ErrorReportMain.dll` 检查导出名。x86 输出若出现等号，左侧是调用方使用的导出名。

若要将弹窗直接编入自己的程序，可以编译 `src/` 中除 `dllmain.cpp` 外的实现文件，并定义 `ERRORREPORTMAIN_STATIC`。仓库中的 C++ 流程播放器使用这种方式。

## 窗口外观与兼容性

- 弹窗跟随**宿主程序**的 Windows 控件主题。需要使用当前系统主题时，在宿主 EXE 中加入 `Microsoft.Windows.Common-Controls` 6.0 manifest。启动器和生成的播放器已经包含相应声明。可参考[启动器的 manifest](Launcher/app.manifest)。
- 自定义弹窗打开时按所属显示器的 DPI 布局。宿主声明的 DPI 感知方式也会影响显示效果。
- DLL 工程以 Windows 7 所用的 Win32 API 级别为目标，通过运行时查找调用新版本的 DPI API，缺失时回退到 GDI。Windows 7 SP1 的实际运行情况仍需在目标机器验证。启动器和两类播放器的要求见[启动器指南](Launcher/README.md#运行要求)。

## 仓库结构

| 位置 | 内容 |
| --- | --- |
| [`include/`](include/) | 公共头文件 |
| [`src/`](src/) | 原生弹窗实现 |
| [`ErrorReportMain.vcxproj`](ErrorReportMain.vcxproj) | DLL 构建配置 |
| [`Launcher/`](Launcher/) | WinForms 启动器、项目文件和播放器生成 |
| [`Launcher/CppFlow/`](Launcher/CppFlow/) | C++ 流程接口与原生播放器入口 |

本项目采用 [MIT 许可证](LICENSE)。
