# ER Launcher Next

ER Launcher Next 是一款 Windows 弹窗编辑器。你可以按顺序编排弹窗，或用 C++ 根据用户的选择决定下一步。完成后生成一个可独立分发的 EXE。

[使用指南](docs/guide.md) · [音频工具](docs/audio.md) · [从源码构建](#从源码构建) · [DLL 开发指南](native/README.md)

## 第一次使用

启动器需要 **64 位 Windows 和 .NET Framework 4.8**。如果你下载的是仓库源码，请先[构建启动器](#从源码构建)。已有编译好的文件时，把 `ER Launcher Next.exe` 和 x64 版 `ErrorReportMain.dll` 放在同一目录，双击 EXE。

| 选择项目类型 | 适合的场景 | 生成时需要 |
| --- | --- | --- |
| 顺序播放 | 按固定顺序展示一组提示，设置各自的重复次数 | 启动器旁的 x64 DLL |
| C++ 流程 | 根据按钮选择进行分支、循环或计数 | 支持 C++17 的 MinGW-w64 工具链 |

### 生成第一个弹窗

1. 选择「顺序播放」，编辑列表中的示例弹窗。
2. 把弹窗类型改为「自定义窗口」，填写标题和正文，选择按钮并检查预览。
3. 点「确定」回到主窗口。需要多个弹窗时，点「添加弹窗」，拖动左侧手柄调整顺序。
4. 按 **Ctrl+S** 保存项目，再按 **Ctrl+Shift+B** 生成 EXE。运行这个 EXE 即可查看播放效果。

生成的顺序播放器已内嵌 DLL，运行时需要 .NET Framework 4.8。要把项目交给别人继续编辑，请复制包含 `.ermproj` 的整个项目文件夹。

### 打开示例项目

启动器中按 **Ctrl+O** 打开下面的项目。要保留原样，先按 **Ctrl+Shift+S** 另存一份，再修改副本。

| 示例 | 可以尝试的操作 |
| --- | --- |
| [月球邮局](examples/Sequential/Sequential.ermproj) · 顺序播放 | 修改明信片背面的留言，运行生成的 EXE，点「翻面」查看第二个弹窗 |
| [登月任务](examples/ThreeVotes/ThreeVotes.ermproj) · C++ 流程 | 五道题至少三次选「是」就能登月。在同目录的 [flow.cpp](examples/ThreeVotes/flow.cpp) 里修改门槛，再编译看看结果 |

### 根据按钮结果选择下一步

选择「C++ 流程」，先选择上级目录并输入项目名。启动器会创建项目文件夹，里面有 `.ermproj`、`flow.cpp` 和 `PopupFlow.h`。

准备两个弹窗。把第一个设为带「是 / 否」按钮的标准消息框，调用名填 `confirm`。把第二个设为提示窗口，调用名填 `done`。将右侧代码替换为以下内容。

```cpp
#include "PopupFlow.h"

void RunFlow() {
    if (show("confirm") == YES) {
        show("done");
    }
}
```

代码框的修改会自动写入当前项目的 `flow.cpp`。在外部编辑器中保存这份文件后，代码框也会自动更新。按 **Ctrl+S** 保存弹窗和项目设置。

在「编译设置」中选择 MinGW-w64 目录或其中的 `g++.exe`，点「测试编译环境」，通过后点「编译生成 EXE…」。工具链需包含 `windres.exe`、Windows 头文件和链接库。若同目录还有 `gdb.exe`，可按 **F5** 调试，按 **F10** 单步执行。

完整的按钮返回值、外部编辑、导出源码包和调试快捷键见 [C++ 流程指南](docs/guide.md#cpp-flow)。

## 常用操作

| 任务 | 入口 |
| --- | --- |
| 找回未保存的修改 | 「项目 → 恢复草稿…」，有修改时约每 15 秒保存一份本地草稿 |
| 对比两个项目 | 「项目 → 对比项目…」，比较已保存的内容并导出 Markdown 报告 |
| 批量改文案 | **Ctrl+H** 预览替换结果，确认后可以一次撤销 |
| 编辑超过 4000 字符的流程 | **Ctrl+Alt+E** 在 Windows「打开方式」中选择编辑器，直接编辑项目的 `flow.cpp` |
| 修改播放器图标 | 「生成 → 导出的 EXE 图标」选择 `.ico` 文件 |
| 查阅播放结果 | 「工具 → 播放日志查看器」，可筛选出错记录并导出 CSV |
| 剪辑 WAV、制作提示音、查询 Windows 错误码、换算单位 | 直接打开「工具」菜单，无需创建项目 |

启动器支持简体中文和英文。首次启动时跟随系统显示语言，也可从「语言」菜单切换，重启后生效。

## 从源码构建

在 Windows 上安装 .NET SDK 和 .NET Framework 4.8 开发人员工具包。构建顺序播放所需的 DLL 还需要 Visual Studio 或 Build Tools 的「使用 C++ 的桌面开发」工作负载。

在 Visual Studio 开发者命令提示符中进入仓库根目录，依次执行以下命令。

```cmd
msbuild native\ErrorReportMain.vcxproj /m /p:Configuration=Release /p:Platform=x64
dotnet build -c Release
```

第一条命令生成 `native\bin\x64\Release\ErrorReportMain.dll`。第二条命令构建启动器，将已有的同配置 x64 DLL 复制到输出目录。

```text
bin/Release/net48/
├── ER Launcher Next.exe
└── ErrorReportMain.dll
```

如果只开发启动器界面或 C++ 流程，可以单独运行 `dotnet build -c Release`。MinGW-w64 用于编译用户编写的流程。启动器本身使用 C# 和 WinForms。

要构建带项目标记的本地测试版，可指定输出目录。下例会在「关于」中显示 `(beta: Project "Preview")`。

```cmd
dotnet build -c Release -o bin/Preview -p:LauncherBeta=true
```

### 打包便携版

完成上面的 x64 Release DLL 构建后，在仓库根目录运行以下命令。请选择空的输出目录，以免混入旧版文件。

```cmd
dotnet publish -c Release -o artifacts/Launcher -p:DebugType=None -p:DebugSymbols=false
```

将整个 `artifacts/Launcher/` 文件夹打包。除启动器和 DLL 外，便携版还包含 `README.txt` 中英入门说明、`LICENSE`、`docs/` 离线指南和 `examples/` 示例项目。日常 `dotnet build` 不会复制这些附加文件。

打包前可在 Windows PowerShell 中检查文件是否齐全，并验证两份示例项目能否加载。

```powershell
.\tests\Test-ProjectLayout.ps1 -LauncherPath '.\artifacts\Launcher\ER Launcher Next.exe' -Published
```

### 运行测试

从仓库根目录打开 Windows PowerShell，运行以下示例。测试脚本位于 [tests/](tests/)，部分测试还需指定工具链或图标路径。

```powershell
$exe = '.\bin\Release\net48\ER Launcher Next.exe'
.\tests\Test-ProjectLayout.ps1 -LauncherPath $exe
.\tests\Test-Localization.ps1 -LauncherPath $exe
.\tests\Test-Playback.ps1 -LauncherPath $exe
```

## 目录结构

| 路径 | 内容 |
| --- | --- |
| [ERLauncherNext.csproj](ERLauncherNext.csproj) | 启动器工程，可直接用 Visual Studio 打开 |
| [src/](src/) | 程序入口、主窗口、项目管理、弹窗编辑、播放和 C++ 流程 |
| [src/Features/](src/Features/) | 项目对比、批量替换和独立工具 |
| [Assets/](Assets/) | 启动器与项目图标、应用清单和资源 |
| [Templates/CppFlow/](Templates/CppFlow/) | 导出 C++ 源码包时使用的接口和播放器模板 |
| [examples/](examples/) | 可以在启动器中直接打开的顺序播放和 C++ 示例项目 |
| [native/](native/) | ErrorReportMain 原生 DLL 工程、公共头文件和 C++ 实现 |
| [tests/](tests/) · [tools/](tools/) | 回归测试和开发辅助脚本 |
| [docs/](docs/) | 启动器使用指南和音频工具说明 |

本项目采用 [MIT 许可证](LICENSE)。
