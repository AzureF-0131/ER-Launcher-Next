using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace ErrorReportLauncher
{
    /// <summary>
    /// 生成 exe 的播放模式：优先加载 exe 内嵌的 x64 DLL；
    /// 旧格式没有内嵌 DLL 时，退回加载同目录的 ErrorReportMain.dll。
    /// </summary>
    internal static class PlayerRunner
    {
        private const string DllName = NativePopupLibrary.FileName;
        private static IntPtr _module;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int DllMissingErrorFn(
            [MarshalAs(UnmanagedType.LPWStr)] string errorProgram,
            [MarshalAs(UnmanagedType.LPWStr)] string missingDll);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int ExeErrorFn(
            [MarshalAs(UnmanagedType.LPWStr)] string errorProgram,
            [MarshalAs(UnmanagedType.LPWStr)] string errorName,
            [MarshalAs(UnmanagedType.LPWStr)] string errorCode,
            [MarshalAs(UnmanagedType.LPWStr)] string address);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int MemoryErrorFn(
            [MarshalAs(UnmanagedType.LPWStr)] string errorProgram,
            [MarshalAs(UnmanagedType.LPWStr)] string operate,
            [MarshalAs(UnmanagedType.LPWStr)] string address,
            [MarshalAs(UnmanagedType.LPWStr)] string cannotBe);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int CustomErrorFn(
            [MarshalAs(UnmanagedType.LPWStr)] string title,
            [MarshalAs(UnmanagedType.LPWStr)] string text,
            [MarshalAs(UnmanagedType.LPWStr)] string icon,
            [MarshalAs(UnmanagedType.LPWStr)] string buttons,
            int hideCloseButton);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int CustomErrorWithIconFn(
            [MarshalAs(UnmanagedType.LPWStr)] string title,
            [MarshalAs(UnmanagedType.LPWStr)] string text,
            [In] byte[] iconImage, uint iconSize,
            [MarshalAs(UnmanagedType.LPWStr)] string buttons, int hideCloseButton);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private delegate int CustomMessageBoxFn(
            [MarshalAs(UnmanagedType.LPWStr)] string title,
            [MarshalAs(UnmanagedType.LPWStr)] string text,
            [MarshalAs(UnmanagedType.LPWStr)] string icon,
            [MarshalAs(UnmanagedType.LPWStr)] string buttons);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procName);

        public static void Run(PlayerConfig config)
        {
            try
            {
                List<PopupDefinition> popups = config.Popups.Count > 0
                    ? config.Popups
                    : new List<PopupDefinition> { config };
                bool writeLog = !popups.Exists(popup => popup.Infinite);
                ValidatePopups(popups);

                EnsureModule(config);
                const string customIconExport = "CustomErrorWithIcon";
                if (popups.Exists(popup => popup.Function == ReportFunction.Custom && popup.CustomIcon is not null) &&
                    GetProcAddress(_module, customIconExport) == IntPtr.Zero)
                {
                    throw new InvalidOperationException(UiStrings.CustomPopupIconNeedsDll);
                }
                string? logPath = writeLog ? StartLog(config, popups.Count) : null;

                for (int popupIndex = 0; popupIndex < popups.Count; popupIndex++)
                {
                    PopupDefinition popup = popups[popupIndex];
                    byte[]? iconImage = popup.Function == ReportFunction.Custom && popup.CustomIcon is string icon
                        ? IconFile.Parse(icon).PopupFrame.Image : null;
                    string? error = PlayPopup(popup, popupIndex + 1, popups.Count, logPath,
                        () => iconImage is null ? Invoke(popup) : GetFunction<CustomErrorWithIconFn>(customIconExport)(
                            popup.Title, popup.Text, iconImage, (uint)iconImage.Length, popup.Buttons, popup.HideCloseButton));
                    if (error is not null)
                    {
                        MessageBox.Show(error, UiStrings.LauncherName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    UiStrings.PlaySequenceFailedPrefix + ex.Message,
                    UiStrings.LauncherName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string? PlayPopup(PopupDefinition popup, int popupIndex, int popupCount, string? logPath, Func<int> show)
        {
            int iteration = 0;
            while (popup.Infinite || iteration < popup.RepeatCount)
            {
                if (!popup.Infinite) iteration++;
                int result = -2;
                string? error = null;
                try
                {
                    result = show();
                    // CustomError returns zero for the first button and -1 when dismissed.
                    if (popup.Function == ReportFunction.Custom ? result < -1 : result <= 0)
                    {
                        error = UiStrings.NativePopupFailed(popupIndex, GetFunctionName(popup.Function), result);
                    }
                }
                catch (Exception ex)
                {
                    error = UiStrings.ShowPopupFailedPrefix + ex;
                }

                if (logPath is not null)
                {
                    AppendLogEntry(logPath, popup, popupIndex, popupCount, iteration, result, error);
                }
                if (error is not null) return error;
            }
            return null;
        }

        private static int Invoke(PopupDefinition popup)
        {
            return popup.Function switch
            {
                ReportFunction.DllMissing => GetFunction<DllMissingErrorFn>("DllMissingError")(
                    popup.ErrorProgram, popup.MissingDll),
                ReportFunction.ExeError => GetFunction<ExeErrorFn>("ExeError")(
                    popup.ErrorProgram, popup.ErrorName, popup.ErrorCode, popup.Address),
                ReportFunction.MemoryError => GetFunction<MemoryErrorFn>("MemoryError")(
                    popup.ErrorProgram, popup.Operate, popup.MemoryAddress, popup.CannotBe),
                ReportFunction.Custom => GetFunction<CustomErrorFn>("CustomError")(
                    popup.Title, popup.Text, popup.Icon, popup.Buttons, popup.HideCloseButton),
                ReportFunction.CustomMessageBox => GetFunction<CustomMessageBoxFn>("CustomMessageBox")(
                    popup.Title, popup.Text, popup.Icon, popup.Buttons),
                _ => -2,
            };
        }

        private static void ValidatePopups(IReadOnlyList<PopupDefinition> popups)
        {
            if (popups.Count == 0)
            {
                throw new InvalidOperationException(UiStrings.EmptyPopupSequence);
            }

            for (int i = 0; i < popups.Count; i++)
            {
                PopupDefinition popup = popups[i];
                if (!popup.Infinite && popup.RepeatCount < 1)
                {
                    throw new InvalidOperationException(UiStrings.PositiveRepeatCountRequired);
                }
                if (popup.Infinite && i != popups.Count - 1)
                {
                    throw new InvalidOperationException(
                        UiStrings.InfinitePopupOrderError);
                }
            }
        }

        private static string StartLog(PlayerConfig config, int popupCount)
        {
            string logFolder = config.UseRuntimeFolder ? AppContext.BaseDirectory : config.LogFolder;
            if (string.IsNullOrWhiteSpace(logFolder))
            {
                throw new InvalidOperationException(UiStrings.EmptyLogFolder);
            }

            Directory.CreateDirectory(logFolder);
            DateTime timestamp = DateTime.Now;
            using FileStream file = CreateLogFile(logFolder, timestamp, out string logPath);
            using var writer = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            writer.WriteLine($"Local Time: {timestamp:yyyy-MM-dd HH:mm:ss}");
            writer.WriteLine($"Popup Count: {popupCount}");
            return logPath;
        }

        private static void EnsureModule(PlayerConfig config)
        {
            if (_module != IntPtr.Zero)
            {
                return;
            }

            string? path = null;
            if (config.EmbeddedDll is { Length: > 0 })
            {
                path = ExtractEmbeddedDll(config.EmbeddedDll);
            }
            else
            {
                string localPath = Path.Combine(AppContext.BaseDirectory, DllName);
                if (File.Exists(localPath))
                {
                    path = localPath;
                }
            }

            _module = path is null ? LoadLibraryW(DllName) : LoadLibraryW(path);
            if (_module == IntPtr.Zero)
            {
                int code = Marshal.GetLastWin32Error();
                string detail = path is null ? string.Empty : "：" + path;
                throw new Win32Exception(
                    code,
                    UiStrings.LoadLibraryFailedPrefix + DllName + detail);
            }
        }

        private static string ExtractEmbeddedDll(byte[] bytes)
        {
            string hash;
            using (SHA256 sha256 = SHA256.Create())
            {
                hash = ToHex(sha256.ComputeHash(bytes));
            }

            string cacheRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(cacheRoot))
            {
                cacheRoot = Path.GetTempPath();
            }

            string cacheDirectory = Path.Combine(cacheRoot, "ErrorReportMain", "Native");
            Directory.CreateDirectory(cacheDirectory);

            string dllPath = Path.Combine(cacheDirectory, "ErrorReportMain-" + hash + ".dll");
            if (!File.Exists(dllPath) || new FileInfo(dllPath).Length != bytes.Length)
            {
                string tempPath = dllPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(tempPath, bytes);
                try
                {
                    File.Move(tempPath, dllPath);
                }
                catch (IOException)
                {
                    if (!File.Exists(dllPath))
                    {
                        throw;
                    }

                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }

            return dllPath;
        }

        private static T GetFunction<T>(string name) where T : Delegate
        {
            IntPtr address = GetProcAddress(_module, name);
            if (address == IntPtr.Zero)
            {
                throw new EntryPointNotFoundException(UiStrings.MissingDllExportPrefix + name);
            }
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes)
            {
                builder.Append(value.ToString("x2"));
            }
            return builder.ToString();
        }

        private static FileStream CreateLogFile(string folder, DateTime timestamp, out string path)
        {
            string name = $"ErrorReport-{timestamp:yyyyMMdd-HHmmss}";
            for (int index = 0; ; index++)
            {
                string suffix = index == 0 ? string.Empty : $"-{index}";
                path = Path.Combine(folder, name + suffix + ".log");
                try
                {
                    return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                }
                catch (IOException error) when ((error.HResult & 0xffff) is 80 or 183)
                {
                    // Another playback instance already reserved this name.
                }
            }
        }

        private static void AppendLogEntry(
            string path,
            PopupDefinition popup,
            int popupIndex,
            int popupCount,
            int iteration,
            int result,
            string? error)
        {
            var builder = new StringBuilder();
            builder.AppendLine();
            builder.AppendLine($"--- Popup {popupIndex}/{popupCount} ---");
            builder.AppendLine($"Function: {GetFunctionName(popup.Function)}");

            switch (popup.Function)
            {
                case ReportFunction.DllMissing:
                    builder.AppendLine($"ErrorProgram: {popup.ErrorProgram}");
                    builder.AppendLine($"MissingDll: {popup.MissingDll}");
                    break;
                case ReportFunction.ExeError:
                    builder.AppendLine($"ErrorProgram: {popup.ErrorProgram}");
                    builder.AppendLine($"ErrorName: {popup.ErrorName}");
                    builder.AppendLine($"ErrorCode: {popup.ErrorCode}");
                    builder.AppendLine($"Address: {popup.Address}");
                    break;
                case ReportFunction.MemoryError:
                    builder.AppendLine($"ErrorProgram: {popup.ErrorProgram}");
                    builder.AppendLine($"Operate: {popup.Operate}");
                    builder.AppendLine($"Address: {popup.MemoryAddress}");
                    builder.AppendLine($"CannotBe: {popup.CannotBe}");
                    break;
                case ReportFunction.Custom:
                    builder.AppendLine($"Title: {popup.Title}");
                    builder.AppendLine($"Text: {popup.Text}");
                    builder.AppendLine($"Icon: {(popup.CustomIcon is null ? popup.Icon : "custom")}");
                    builder.AppendLine($"Buttons: {popup.Buttons}");
                    builder.AppendLine($"HideCloseButton: {popup.HideCloseButton}");
                    break;
                case ReportFunction.CustomMessageBox:
                    builder.AppendLine($"Title: {popup.Title}");
                    builder.AppendLine($"Text: {popup.Text}");
                    builder.AppendLine($"Icon: {popup.Icon}");
                    builder.AppendLine($"Buttons: {popup.Buttons}");
                    break;
            }

            builder.AppendLine($"Repeat: {iteration}/{popup.RepeatCount}");
            builder.AppendLine(error is null ? $"User Choice: {result}" : $"Error: {error}");

            File.AppendAllText(path, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static string GetFunctionName(ReportFunction function)
        {
            return function switch
            {
                ReportFunction.DllMissing => "DllMissingError",
                ReportFunction.ExeError => "ExeError",
                ReportFunction.MemoryError => "MemoryError",
                ReportFunction.Custom => "CustomError",
                ReportFunction.CustomMessageBox => "CustomMessageBox",
                _ => function.ToString(),
            };
        }
    }
}
