using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static ErrorReportLauncher.UiLanguage;

namespace ErrorReportLauncher
{
    public sealed partial class MainForm
    {
        internal bool CanReplacePopupText => _projectMode.HasValue && _popups.Count > 0 &&
            (_projectMode != ProjectMode.CppFlow || !_flowPage.UsesImportedPopupDefinitions) &&
            !_flowPage.IsCompiling && !_restoringProject && !Disposing && !IsDisposed;

        internal PopupReplacePlan.Field ReplaceableFields =>
            _popups.Aggregate((PopupReplacePlan.Field)0, (fields, popup) => fields | PopupReplacePlan.FieldsFor(popup.Function));

        internal PopupReplacePlan? PreparePopupReplacement(string find, string replace, bool caseSensitive, int fields) =>
            CanReplacePopupText ? new PopupReplacePlan(_openedProject, _popups, find, replace, caseSensitive, fields) : null;

        internal bool ApplyPopupReplacement(PopupReplacePlan plan)
        {
            if (!CanReplacePopupText || !plan.Matches(_openedProject, _popups) || plan.Changes.Count == 0) return false;
            RecordPopupChange();
            foreach (var edit in plan.Changes) edit.Apply(_popups[edit.Index]);
            RefreshList(plan.Changes[0].Index);
            MarkProjectChanged();
            return true;
        }
    }

    internal sealed class PopupReplacePlan
    {
        // Whitelist editable display text. Never enumerate model properties dynamically.
        [Flags]
        internal enum Field { Title = 1, Text = 2, Program = 4, Module = 8, Exception = 16 }
        public static Field FieldsFor(ReportFunction function) => function switch
        {
            ReportFunction.Custom or ReportFunction.CustomMessageBox => Field.Title | Field.Text,
            ReportFunction.DllMissing => Field.Program | Field.Module,
            ReportFunction.ExeError => Field.Program | Field.Exception,
            ReportFunction.MemoryError => Field.Program,
            _ => 0
        };
        public static string LabelFor(Field field) => field switch
        {
            Field.Title => UiStrings.Title,
            Field.Text => UiStrings.Message,
            Field.Program => UiStrings.Program,
            Field.Module => UiStrings.MissingModule,
            Field.Exception => UiStrings.ExceptionName,
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };

        internal sealed class Change
        {
            public int Index { get; }
            public Field Target { get; }
            public string Before { get; }
            public string After { get; }
            public int Occurrences { get; }

            public Change(int index, Field target, string before, string after, int count) =>
                (Index, Target, Before, After, Occurrences) = (index, target, before, after, count);

            public void Apply(PopupDefinition p)
            {
                switch (Target)
                {
                    case Field.Title: p.Title = After; break;
                    case Field.Text: p.Text = After; break;
                    case Field.Program: p.ErrorProgram = After; break;
                    case Field.Module: p.MissingDll = After; break;
                    case Field.Exception: p.ErrorName = After; break;
                }
            }
        }

        private readonly LauncherProject? _project;
        private readonly PopupDefinition[] _original;
        private readonly PopupDefinition[] _snapshot;
        private static readonly char[] Separators = { '/', '\\' };
        public IReadOnlyList<Change> Changes { get; }
        public int Occurrences { get; }
        public int Count { get; }
        public int SkippedPaths { get; }

        public PopupReplacePlan(LauncherProject? project, List<PopupDefinition> rows, string find, string replace,
            bool caseSensitive, int fields)
        {
            if (string.IsNullOrEmpty(find) || find.Length > 2048 || replace.Length > 2048 ||
                find.Contains('\0') || replace.Contains('\0') || (fields & 31) == 0)
                throw new InvalidDataException(Choose("请输入查找内容并至少选择一类字段。", "Enter search text and choose at least one field."));
            var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            _project = project;
            _original = rows.ToArray();
            _snapshot = rows.Select(p => p.Clone()).ToArray();
            var edits = new List<Change>();
            int length = 0, skipped = 0;
            var badSize = Choose("替换结果过长，每个字段最多 32,767 字符，全部改动最多 200 万字符。",
                "Limit results to 32,767 characters per field and 2 million characters in total.");
            for (int i = 0; i < rows.Count; ++i)
            {
                var p = rows[i];
                var selected = FieldsFor(p.Function) & (Field)fields;
                TryField(Field.Title, p.Title);
                TryField(Field.Text, p.Text);
                TryField(Field.Program, p.ErrorProgram);
                TryField(Field.Module, p.MissingDll);
                TryField(Field.Exception, p.ErrorName);

                void TryField(Field target, string before)
                {
                    if ((selected & target) == 0) return;
                    int match = before.IndexOf(find, comparison);
                    if (match < 0) return;
                    // Suppress the whole field, including prose containing a possible path.
                    if (before.IndexOfAny(Separators) >= 0) { skipped++; return; }
                    if (before.Length > 32767) throw new InvalidDataException(badSize);
                    var result = new StringBuilder();
                    int pos = 0, count = 0;
                    do
                    {
                        result.Append(before, pos, match - pos);
                        if (replace.Length != find.Length || string.CompareOrdinal(before, match, replace, 0, find.Length) != 0) count++;
                        result.Append(replace);
                        if (result.Length > 32767) throw new InvalidDataException(badSize);
                        pos = match + find.Length;
                        match = before.IndexOf(find, pos, comparison);
                    }
                    while (match >= 0);
                    result.Append(before, pos, before.Length - pos);
                    if (count == 0) return;
                    length += result.Length;
                    if (result.Length > 32767 || length > 2000000) throw new InvalidDataException(badSize);
                    if ((target == Field.Program || target == Field.Module) && replace.IndexOfAny(Separators) >= 0)
                        throw new InvalidDataException(Choose("程序名和模块名中不能插入路径。", "Do not insert paths into program or module names."));
                    edits.Add(new Change(i, target, before, result.ToString(), count));
                }
            }
            SkippedPaths = skipped;
            Changes = edits.AsReadOnly();
            Count = edits.Select(e => e.Index).Distinct().Count();
            Occurrences = edits.Sum(e => e.Occurrences);
        }

        public bool Matches(LauncherProject? project, List<PopupDefinition> rows)
        {
            if (!ReferenceEquals(project, _project) || rows.Count != _original.Length) return false;
            for (int i = 0; i < rows.Count; i++)
            {
                var a = rows[i];
                var b = _snapshot[i];
                if (!ReferenceEquals(a, _original[i]) || a.Title != b.Title || a.Text != b.Text ||
                    a.Function != b.Function || a.Icon != b.Icon || a.CustomIcon != b.CustomIcon ||
                    a.Buttons != b.Buttons || a.HideCloseButton != b.HideCloseButton ||
                    a.ErrorProgram != b.ErrorProgram || a.MissingDll != b.MissingDll ||
                    a.ErrorName != b.ErrorName || a.ErrorCode != b.ErrorCode || a.Address != b.Address ||
                    a.Operate != b.Operate || a.MemoryAddress != b.MemoryAddress || a.CannotBe != b.CannotBe ||
                    a.CallName != b.CallName || a.RepeatCount != b.RepeatCount || a.Infinite != b.Infinite) return false;
            }
            return true;
        }
    }
}
