using System;
using System.IO;

namespace ErrorReportLauncher
{
    /// <summary>
    /// 生成单文件播放器：复制启动器 exe，把 x64 DLL 和配置一起追加到末尾。
    /// 生成后的 exe 可以单独移动，不再依赖旁边的 ErrorReportMain.dll。
    /// </summary>
    public static class Generator
    {
        public static void Generate(
            string launcherPath,
            string dllPath,
            string outputPath,
            PlayerConfig config) => Generate(launcherPath, dllPath, outputPath, config, null);

        internal static void Generate(string launcherPath, string dllPath, string outputPath, PlayerConfig config, string? executableIcon)
        {
            if (string.IsNullOrWhiteSpace(launcherPath) || !File.Exists(launcherPath))
            {
                throw new FileNotFoundException(UiStrings.LauncherNotFound, launcherPath);
            }
            if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            {
                throw new FileNotFoundException(UiStrings.DllNotFound, dllPath);
            }
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new ArgumentException(UiStrings.TheOutputPathIsEmpty, nameof(outputPath));
            }
            if (config is null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            string fullLauncher = Path.GetFullPath(launcherPath);
            string fullOutput = Path.GetFullPath(outputPath);
            if (string.Equals(fullLauncher, fullOutput, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(UiStrings.CannotOverwriteLauncher);
            }

            string? outputDirectory = Path.GetDirectoryName(fullOutput);
            if (string.IsNullOrEmpty(outputDirectory))
            {
                throw new InvalidOperationException(UiStrings.OutputFolderUnavailable);
            }
            Directory.CreateDirectory(outputDirectory);

            bool replaceExisting = File.Exists(fullOutput);
            config.EmbeddedDll = File.ReadAllBytes(dllPath);
            string staging = Path.Combine(outputDirectory, "ErrorReport-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(fullLauncher, staging);
                if (executableIcon is not null) ExecutableIcon.Replace(staging, executableIcon);
                PlayerConfig.AppendTo(staging, config);
                if (replaceExisting && File.Exists(fullOutput))
                {
                    File.Replace(staging, fullOutput, null);
                }
                else
                {
                    File.Move(staging, fullOutput);
                }
            }
            finally
            {
                File.Delete(staging);
            }
        }
    }
}
