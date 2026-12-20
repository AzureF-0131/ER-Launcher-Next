using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ErrorReportLauncher
{
    internal static class CppFlowProject
    {
        private const string ResourcePrefix = "CppFlow/";
        public const string FlowFile = "flow.cpp";
        private const string PopupsFile = "popups.cpp";
        private const string FlowHeader = "PopupFlow.h";
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        public static string NormalizeCode(string code) => code.Replace("\r\n", "\n").Replace('\r', '\n');

        public static string ResolveProjectCode(string draft, string? baseline, string? disk)
        {
            if (disk is null || disk == baseline || draft == disk)
            {
                return draft;
            }
            if (draft == baseline)
            {
                return disk;
            }
            throw new IOException(UiStrings.FlowSourceConflict);
        }

        public static string ReadCode(string path)
        {
            using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
            return NormalizeCode(reader.ReadToEnd());
        }

        public static void WriteReferenceHeader(string destination)
        {
            using Stream data = typeof(CppFlowProject).Assembly.GetManifestResourceStream(ResourcePrefix + FlowHeader)!;
            using var file = new FileStream(Path.Combine(destination, FlowHeader), FileMode.CreateNew);
            data.CopyTo(file);
        }

        public static void WritePackageSnapshot(string destination, IReadOnlyDictionary<string, string> package)
        {
            Directory.CreateDirectory(destination);
            foreach (string name in GetPackageFileNames().Where(package.ContainsKey))
            {
                string path = GetProjectPath(destination, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                WriteImportedFile(package, name, path);
            }
        }

        public static string Create(string parent, IReadOnlyList<PopupDefinition> popups, string code,
            IReadOnlyDictionary<string, string>? package)
        {
            string project = Path.Combine(parent, "ErrorReportFlow");
            for (int index = 2; Directory.Exists(project) || File.Exists(project); index++)
            {
                project = Path.Combine(parent, "ErrorReportFlow-" + index.ToString(CultureInfo.InvariantCulture));
            }

            WritePackage(project, popups, code, package);
            return Path.Combine(project, FlowFile);
        }

        public static string? FindPackage(string source)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(source))!;
            return File.Exists(Path.Combine(directory, PopupsFile)) && File.Exists(Path.Combine(directory, FlowHeader))
                ? directory : null;
        }

        public static Dictionary<string, string> ReadPackage(string directory)
        {
            var package = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in GetPackageFileNames())
            {
                string path = GetProjectPath(directory, name);
                if (File.Exists(path))
                {
                    package.Add(name, Convert.ToBase64String(File.ReadAllBytes(path)));
                }
            }
            return package;
        }

        public static void WritePackage(string destination, IReadOnlyList<PopupDefinition> popups, string code,
            IReadOnlyDictionary<string, string>? package)
        {
            if (package is null)
            {
                ValidateNames(popups);
            }

            Directory.CreateDirectory(destination);
            var assembly = typeof(CppFlowProject).Assembly;
            foreach (string resource in assembly.GetManifestResourceNames().Where(IsProjectResource))
            {
                string name = GetResourcePath(resource);
                string path = GetProjectPath(destination, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // The current API header also works with previously exported two-field PopupResult definitions.
                if (package is null || name == FlowHeader)
                {
                    using Stream data = assembly.GetManifestResourceStream(resource)!;
                    using var file = new FileStream(path, FileMode.CreateNew);
                    data.CopyTo(file);
                }
                else
                {
                    WriteImportedFile(package, name, path);
                }
            }

            string definitions = Path.Combine(destination, PopupsFile);
            if (package is null)
            {
                WriteNewFile(definitions, GeneratePopups(popups));
            }
            else
            {
                WriteImportedFile(package, PopupsFile, definitions);
            }
            WriteNewFile(Path.Combine(destination, FlowFile), code);
        }

        private static bool IsProjectResource(string name) => name.StartsWith(ResourcePrefix, StringComparison.Ordinal);

        internal static IEnumerable<string> GetPackageFileNames() => typeof(CppFlowProject).Assembly.GetManifestResourceNames()
            .Where(IsProjectResource).Select(GetResourcePath).Where(name => name != FlowHeader).Append(PopupsFile);

        private static string GetResourcePath(string resource) => resource.Substring(ResourcePrefix.Length);

        private static string GetProjectPath(string project, string name) =>
            Path.Combine(project, name.Replace('/', Path.DirectorySeparatorChar));

        private static void WriteImportedFile(IReadOnlyDictionary<string, string> package, string name, string destination)
        {
            if (!package.TryGetValue(name, out string data))
            {
                throw new FileNotFoundException(UiStrings.MissingPackageFilePrefix + name);
            }
            byte[] bytes = Convert.FromBase64String(data);
            using var file = new FileStream(destination, FileMode.CreateNew);
            file.Write(bytes, 0, bytes.Length);
        }

        private static void WriteNewFile(string path, string text)
        {
            using var file = new FileStream(path, FileMode.CreateNew);
            using var writer = new StreamWriter(file, Utf8);
            writer.Write(text);
        }

        private static void ValidateNames(IReadOnlyList<PopupDefinition> popups)
        {
            if (popups.Count == 0)
            {
                throw new InvalidOperationException(UiStrings.PopupRequired);
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (PopupDefinition popup in popups)
            {
                if (!IsValidCallName(popup.CallName))
                {
                    throw new InvalidOperationException(UiStrings.InvalidCallNameWithValue(popup.CallName));
                }
                if (!names.Add(popup.CallName))
                {
                    throw new InvalidOperationException(UiStrings.DuplicateCallName(popup.CallName));
                }
            }
        }

        public static bool IsValidCallName(string name) => Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z_0-9]*\z");

        public static string GenerateTemplate(IEnumerable<string> names, bool useChinese)
        {
            var code = new StringBuilder();
            code.AppendLine("#include \"PopupFlow.h\"");
            code.AppendLine();
            code.AppendLine("void RunFlow() {");
            foreach (string name in names)
            {
                if (IsValidCallName(name))
                {
                    code.AppendLine($"    show(\"{name}\");");
                }
            }
            code.AppendLine("}");
            code.AppendLine();
            code.AppendLine(UiStrings.TemplateResult(useChinese));
            code.AppendLine(UiStrings.TemplateCommonButtons(useChinese));
            code.AppendLine(UiStrings.TemplateOtherButtons(useChinese));
            code.AppendLine(UiStrings.TemplateHelpButtons(useChinese));
            code.AppendLine(UiStrings.TemplateClosed(useChinese));
            code.AppendLine(UiStrings.TemplateStandardHelp(useChinese));
            code.AppendLine(UiStrings.TemplateCustomButtons(useChinese));
            code.AppendLine(UiStrings.TemplateRawCode(useChinese));
            code.AppendLine(UiStrings.TemplateExample(useChinese));
            return code.ToString();
        }

        private static string GeneratePopups(IReadOnlyList<PopupDefinition> popups)
        {
            var code = new StringBuilder();
            code.AppendLine("#include \"PopupFlow.h\"");
            code.AppendLine("#include \"framework.h\"");
            code.AppendLine("#include \"ErrorReport.h\"");
            code.AppendLine("#include \"ErrorReport/Detail/MessageBoxError.h\"");
            code.AppendLine("#include <stdexcept>");
            code.AppendLine("#include <string>");
            code.AppendLine();
            code.AppendLine("std::wstring_view StandardButtonLabel(int result);");
            code.AppendLine();
            code.AppendLine("PopupResult show(std::string_view name) {");
            foreach (PopupDefinition popup in popups)
            {
                code.AppendLine($"    if (name == \"{popup.CallName}\") {{");
                if (popup.Function == ReportFunction.Custom && popup.CustomIcon is string icon)
                {
                    byte[] image = IconFile.Parse(icon).PopupFrame.Image;
                    code.AppendLine("        alignas(4) static const unsigned char icon[] = {");
                    for (int offset = 0; offset < image.Length; offset += 24)
                    {
                        int length = Math.Min(24, image.Length - offset);
                        code.AppendLine("            0x" + BitConverter.ToString(image, offset, length).Replace("-", ", 0x") + ",");
                    }
                    code.AppendLine("        };");
                    code.AppendLine($"        const int result = CustomErrorWithIcon({WideLiteral(popup.Title)}, {WideLiteral(popup.Text)}, " +
                        $"icon, sizeof(icon), {WideLiteral(popup.Buttons)}, {(popup.HideCloseButton != 0 ? 1 : 0)});");
                }
                else
                {
                    code.AppendLine($"        const int result = {MakeCall(popup)};");
                }
                string failure = popup.Function == ReportFunction.Custom ? "result == -2" : "result == -2 || result == 0";
                code.AppendLine($"        if ({failure}) {{");
                code.AppendLine("            throw std::runtime_error(errorreport::detail::LocalizedText(\"无法显示弹窗：\", \"Cannot show popup: \") + std::string(name));");
                code.AppendLine("        }");
                if (popup.Function == ReportFunction.Custom)
                {
                    string[] labels = PopupDefinition.ParseCustomButtons(popup.Buttons);
                    if (labels.Length == 0)
                    {
                        code.AppendLine("        return {result, result == 0 ? errorreport::detail::LocalizedText(L\"确定\", L\"OK\") : L\"\"};");
                    }
                    else
                    {
                        string values = string.Join(", ", labels.Select(WideLiteral));
                        code.AppendLine($"        static constexpr std::wstring_view buttons[] = {{ {values} }};");
                        code.AppendLine($"        return {{result, result >= 0 && result < {labels.Length} ? buttons[result] : L\"\"}};");
                    }
                }
                else
                {
                    code.AppendLine("        return {result, StandardButtonLabel(result)};");
                }
                code.AppendLine("    }");
            }
            code.AppendLine("    throw std::invalid_argument(errorreport::detail::LocalizedText(\"未知弹窗：\", \"Unknown popup: \") + std::string(name));");
            code.AppendLine("}");
            return code.ToString();
        }

        private static string MakeCall(PopupDefinition popup)
        {
            switch (popup.Function)
            {
                case ReportFunction.DllMissing:
                    return $"DllMissingError({WideLiteral(popup.ErrorProgram)}, {WideLiteral(popup.MissingDll)})";
                case ReportFunction.ExeError:
                    return $"ExeError({WideLiteral(popup.ErrorProgram)}, {WideLiteral(popup.ErrorName)}, {WideLiteral(popup.ErrorCode)}, {WideLiteral(popup.Address)})";
                case ReportFunction.MemoryError:
                    return $"MemoryError({WideLiteral(popup.ErrorProgram)}, {WideLiteral(popup.Operate)}, {WideLiteral(popup.MemoryAddress)}, {WideLiteral(popup.CannotBe)})";
                case ReportFunction.Custom:
                case ReportFunction.CustomMessageBox:
                    string arguments = string.Join(", ", new[] { popup.Title, popup.Text, popup.Icon, popup.Buttons }.Select(WideLiteral));
                    return popup.Function == ReportFunction.Custom
                        ? $"CustomError({arguments}, {(popup.HideCloseButton != 0 ? 1 : 0)})"
                        : $"CustomMessageBox({arguments})";
                default:
                    throw new InvalidOperationException(UiStrings.UnknownPopupType);
            }
        }

        private static string WideLiteral(string value)
        {
            var literal = new StringBuilder("L\"");
            foreach (char character in value)
            {
                // Escape each UTF-16 code unit so a following hex digit cannot extend an escape.
                literal.Append("\\x").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
            }
            return literal.Append('"').ToString();
        }
    }
}
