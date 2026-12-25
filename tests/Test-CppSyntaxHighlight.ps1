param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$editor = [Activator]::CreateInstance($assembly.GetType('ErrorReportLauncher.CppCodeEditor', $true))

function Assert-Color([string]$Pattern, [Drawing.Color]$Expected, [int]$Count = 1) {
    $matchesInCode = [regex]::Matches($editor.Text, $Pattern)
    if ($matchesInCode.Count -ne $Count) {
        throw "Expected $Count matches for $Pattern, found $($matchesInCode.Count)."
    }
    foreach ($matchInCode in $matchesInCode) {
        $token = $matchInCode.Groups['token']
        if (-not $token.Success) { $token = $matchInCode }
        $editor.Select($token.Index, $token.Length)
        if ($editor.SelectionColor.ToArgb() -ne $Expected.ToArgb()) {
            throw "Unexpected color for '$($token.Value)' at character $($token.Index)."
        }
    }
}

try {
    $null = $editor.Handle
    $editor.ForeColor = [Drawing.Color]::Black
    $sample = @'
#include "PopupFlow.h"
#include <algorithm>
# include /* space */ <vector>
#if __has_include(<optional>)
#endif
struct T { int a, b; } a[3];
using Point = T;
void d();
void /* declaration */ d() {}
void RunFlow() {
    a[1] = {2, 3};
    std::sort();
    d();
    show("popup1");
    auto p = PopupResult{};
    if (p == YES and p != PopupButton::TryAgain) {}
    auto copy = d;
    auto values = std::vector<int>{};
    auto q = std::make_pair<std::vector<int>, float>(values, .25f);
    auto x = std::get<(1 > 0)>(q);
    auto n = 0x1.8p+2;
    auto bits = 0b1010'0011u;
    obj.run /* gap */ ();
    ptr->run();
    obj.field = 42;
    int count(3);
    std::string text("value");
    if (a < b > (x)) {}
    // d() and show() \
    std::sort();
    auto raw = R"tag(
        d(); show(); { YES }
    )tag";
    auto line = "first\
second d()";
    Point point{};
}
auto unfinished = R"tag(
    d(); show(); { YES }
'@
    $unicodeName = [string][char]0x51FD + [char]0x6570
    $sample = "void $unicodeName();" + [char]10 + $sample.Replace([string][char]13, '')
    $editor.Text = $sample
    $editor.Select(5, 2)
    $editor.HighlightSyntax()
    if ($editor.Text -cne $sample -or $editor.SelectionStart -ne 5 -or $editor.SelectionLength -ne 2) {
        throw 'Highlighting changed the code or active selection.'
    }

    if (-not [Windows.Forms.SystemInformation]::HighContrast) {
        $blue = [Drawing.Color]::FromArgb(0, 90, 178)
        $literal = [Drawing.Color]::FromArgb(145, 57, 32)
        $constant = [Drawing.Color]::FromArgb(112, 56, 151)
        $comment = [Drawing.Color]::FromArgb(55, 105, 78)
        $type = [Drawing.Color]::FromArgb(22, 105, 105)
        Assert-Color '(?m)^(?:void (?<token>d)\(\);|void /\* declaration \*/ (?<token>d)\(\) \{\}|    (?<token>d)\(\);)$' $blue 3
        Assert-Color '(?<token>RunFlow)\(\)' $blue
        Assert-Color '    (?<token>show)\("popup1"\);' $blue
        Assert-Color '(?m)^    std::(?<token>sort)\(\);(?=\n    d\(\);)' $blue
        Assert-Color ('(?<token>' + $unicodeName + ')\(\)') $blue
        Assert-Color '\b(?<token>get|make_pair)<' $blue 2
        Assert-Color '(?:obj\.|ptr->)(?<token>run)\b' $blue 2
        Assert-Color '\b(?<token>Point|T)\b' $type 4
        Assert-Color '(?<token>PopupResult|PopupButton)' $type 2
        Assert-Color '<algorithm>|<vector>|<optional>|"PopupFlow\.h"' $literal 4
        Assert-Color '\b(?<token>and) p !=' $blue
        Assert-Color '== (?<token>YES)|::(?<token>TryAgain)|0x1\.8p\+2|0b1010''0011u|\.25f' $constant 5
        Assert-Color 'auto copy = (?<token>d);|::(?<token>vector)<int>\{\}|obj\.(?<token>field)|(?<token>a) < b >' $editor.ForeColor 4
        Assert-Color '(?<token>count|text)\(' $editor.ForeColor 2
        Assert-Color '// d\(\) and show\(\) \\\n    std::sort\(\);' $comment
        Assert-Color '\)tag"|\{ YES \}' $literal 3
        Assert-Color '"first\\\nsecond d\(\)"' $literal
    }

    $editor.WordWrap = $false
    $editor.Text = @('English', ('x' + [char]0x4E2D + 'x'), [string][char]0x4E2D, 'English', '') -join [char]10
    $editor.ApplyParagraphStyle()
    $editor.Select($editor.TextLength, 0)
    $editor.SelectedText = @([string][char]0x6587, 'tail', '') -join [char]10
    $editor.HighlightSyntax()
    if ($editor.LineCount -ne 7) {
        throw 'Adding text with line breaks did not update the line count.'
    }
    for ($line = 1; $line -lt $editor.LineCount; $line++) {
        $previous = $editor.GetPositionFromCharIndex($editor.GetFirstCharIndexFromLine($line - 1)).Y
        $current = $editor.GetPositionFromCharIndex($editor.GetFirstCharIndexFromLine($line)).Y
        if ($current - $previous -ne $editor.LineHeight) {
            throw "Mixed-language line $line has inconsistent spacing."
        }
    }

    $editor.Text = 'void d() {}'
    $editor.ApplyParagraphStyle()
    $editor.ClearUndo()
    $editor.Select($editor.TextLength, 0)
    $editor.SelectedText = [string][char]10 + 'd();'
    $editor.HighlightSyntax()
    $editor.Undo()
    if ($editor.Text -cne 'void d() {}') {
        throw 'Highlighting broke text undo.'
    }
    Write-Output 'C++ editor highlighting, mixed-language spacing, selection and undo checks passed.'
} finally {
    $editor.Dispose()
}
