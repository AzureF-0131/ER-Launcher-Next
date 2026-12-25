using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace ErrorReportLauncher
{
    internal enum DiagnosticSeverity { Error, Warning, Note }

    internal sealed class CompilerDiagnostic
    {
        private const string SeverityPattern = @"(?<severity>fatal error|error|warning|note):\s*(?<message>.+)";
        private static readonly Regex SourceMessage = new Regex(
            @"^(?<file>.+?):(?<line>[0-9]+)(?::(?<column>[0-9]+))?:\s*" + SeverityPattern + "$", RegexOptions.IgnoreCase);
        private static readonly Regex ToolMessage = new Regex(@"^(?:(?<file>.+?):\s+)?" + SeverityPattern + "$", RegexOptions.IgnoreCase);
        private static readonly Regex LinkerMessage = new Regex(
            @"(?:^|[/\\])(?:[\w.-]+-)?ld(?:\.exe)?:.*?\b(?<message>undefined reference to .+|multiple definition of .+|cannot find .+|file format not recognized.*)$",
            RegexOptions.IgnoreCase);
        private static readonly Regex SourceExcerpt = new Regex(@"^\s*(?:[0-9]+\s*)?\|");

        private CompilerDiagnostic(DiagnosticSeverity severity, string message, string file = "", int? line = null, int? column = null)
        {
            Severity = severity;
            Message = message;
            File = file;
            Line = line;
            Column = column;
        }

        public DiagnosticSeverity Severity { get; }
        public string Message { get; }
        public string File { get; }
        public int? Line { get; }
        public int? Column { get; }
        public string Excerpt { get; private set; } = string.Empty;
        public string FileName => File.Substring(Math.Max(File.LastIndexOf('/'), File.LastIndexOf('\\')) + 1);

        public string Location
        {
            get
            {
                string location = FileName;
                if (Line is int line)
                {
                    location += ":" + line.ToString(CultureInfo.InvariantCulture);
                    if (Column is int column)
                    {
                        location += ":" + column.ToString(CultureInfo.InvariantCulture);
                    }
                }
                return location;
            }
        }

        public int? GetFlowLine(string directory)
        {
            string file = File.Replace('\\', '/');
            string builtFlow = Path.Combine(directory, CppFlowProject.FlowFile).Replace('\\', '/');
            if (string.Equals(file, CppFlowProject.FlowFile, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(file, "./" + CppFlowProject.FlowFile, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(file, builtFlow, StringComparison.OrdinalIgnoreCase))
            {
                return Line;
            }
            return null;
        }

        public static IReadOnlyList<CompilerDiagnostic> Parse(string output)
        {
            var diagnostics = new List<CompilerDiagnostic>();
            CompilerDiagnostic? previous = null;
            bool hasLinkerError = false;
            using var lines = new StringReader(output);
            while (lines.ReadLine() is string line)
            {
                string text = line.Trim();
                Match source = SourceMessage.Match(text);
                Match tool = source.Success ? source : ToolMessage.Match(text);
                if (tool.Success)
                {
                    var groups = tool.Groups;
                    if (hasLinkerError && groups["file"].Value.EndsWith("collect2.exe", StringComparison.OrdinalIgnoreCase) &&
                        groups["message"].Value.StartsWith("ld returned ", StringComparison.OrdinalIgnoreCase))
                    {
                        previous = null;
                        continue;
                    }
                    DiagnosticSeverity severity = groups["severity"].Value.ToLowerInvariant() switch
                    {
                        "warning" => DiagnosticSeverity.Warning,
                        "note" => DiagnosticSeverity.Note,
                        _ => DiagnosticSeverity.Error,
                    };
                    previous = new CompilerDiagnostic(severity, groups["message"].Value, groups["file"].Value,
                        ParsePosition(groups["line"].Value), ParsePosition(groups["column"].Value));
                    diagnostics.Add(previous);
                }
                else if (previous is not null && SourceExcerpt.IsMatch(line))
                {
                    previous.Excerpt += line + Environment.NewLine;
                }
                else
                {
                    Match link = LinkerMessage.Match(text);
                    if (link.Success)
                    {
                        previous = new CompilerDiagnostic(DiagnosticSeverity.Error, link.Groups["message"].Value, UiStrings.LinkerStage);
                        diagnostics.Add(previous);
                        hasLinkerError = true;
                    }
                }
            }
            return diagnostics;
        }

        private static int? ParsePosition(string text) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0 ? number : null;
    }
}
