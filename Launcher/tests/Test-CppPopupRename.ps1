param(
    [Parameter(Mandatory = $true)] [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$renameType = $assembly.GetType('ErrorReportLauncher.CppPopupRename', $true)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$modeType = $assembly.GetType('ErrorReportLauncher.ProjectMode', $true)
$projectType = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
$renameCall = $renameType.GetMethod('Create')
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$openWindow = [Action[object,string,object]] { param($project, $path, $draft) }

function Get-Field($Target, [string]$Name) {
    ,($Target.GetType().GetField($Name, $private).GetValue($Target))
}

$fixture = @'
#define BEFORE show("popup1")
#define CONTINUED \
    show("popup1")
#define COMMENT /* multi
    line */ show("popup1")
void RunFlow() {
    show("popup1"); ::show("popup1");
    if (true) ::show(/* here */
        "popup1"
    );
    // show("popup1");
    /* show("popup1"); */
    auto text = "show(\"popup1\")";
    auto raw = R"raw(show("popup1"))raw";
    other::show("popup1"); object.show("popup1"); pointer->show("popup1");
    decltype(object)::show("popup1");
    object. \
      show("popup1");
    show(name); show("pop" "up1"); show("popup11"); show("popup1", extra);
    auto helper = []() { return ::show("popup1"); };
}
'@
$fixture = $fixture.Replace("`r`n", "`n")
$expected = $fixture.Replace('    show("popup1"); ::show("popup1");', '    show("confirm"); ::show("confirm");').Replace(
    '        "popup1"', '        "confirm"').Replace('return ::show("popup1")', 'return ::show("confirm")')
$plan = $renameCall.Invoke($null, [object[]]@($fixture, 'popup1', 'confirm'))
if ($plan.UpdatedCode -cne $expected -or $plan.CallCount -ne 4 -or ($plan.Lines -join ',') -ne '7,9,20') {
    throw "Unexpected calls or line numbers in the rename plan: $($plan.Lines -join ',')."
}
$preview = $plan.PreviewLines()
if ($preview -notmatch '7 \| .*show\("confirm"\)' -or $preview -notmatch '9 \| +"confirm"') {
    throw 'The preview does not show the updated source lines.'
}

$cases = @'
void helper(Callback show);
void helper(Callback show) { show("popup1"); ::show(u8"replace"); }
void RunFlow() {
    show(u8"replace"); ::show(R"(replace)");
    show(/* same name */ u8R"tag(replace)tag");
    show(R"delim(
        show("popup1");
    )delim");
    show(u"popup1"); show(U"popup1"); show(L"popup1"); show(R"(popup11)");
    other::show(R"(popup1)"); object.show(u8"popup1"); show(u8"popup1"_custom);
    {
        show("replace");
        auto /* name */ show = [](const char*) {};
        show("popup1"); { show(u8"popup1"); ::show("replace"); }
        show(R"xx(popup1)xx");
    }
    auto f = [](auto&& show) { show("popup1"); return ::show("replace"); };
    auto g = [show = callback]() { show("popup1"); };
    { Callback show("popup1"); show("popup1"); }
    { void (*show)(const char*) = callback; show("popup1"); }
    if (flag && show("replace") == OK) show("replace"); else show("replace");
    { using other::show; show("popup1"); { using ::show; show("replace"); } show("popup1"); }
    return show("replace");
}
'@
$cases = $cases.Replace("`r`n", "`n")
$plan = $renameCall.Invoke($null, [object[]]@($cases.Replace('replace', 'popup1'), 'popup1', 'confirm'))
if ($plan.UpdatedCode -cne $cases.Replace('replace', 'confirm') -or $plan.CallCount -ne 12 -or
    ($plan.Lines -join ',') -ne '2,4,5,12,14,17,21,22,23') {
    throw "Incorrect literal or scope handling on lines $($plan.Lines -join ','):`n$($plan.UpdatedCode)"
}

$form = [Activator]::CreateInstance($formType, $private, $null, @($openWindow), $null)
$file = Join-Path ([IO.Path]::GetTempPath()) ('erm-rename-' + [Guid]::NewGuid().ToString('N') + '.cpp')
try {
    $mode = [Enum]::Parse($modeType, 'CppFlow')
    $null = $formType.GetMethod('ChooseProjectMode', $private).Invoke($form, @($mode))
    $flow = Get-Field $form '_flowPage'
    $editor = Get-Field $flow '_template'
    $null = $editor.Handle
    $popups = Get-Field $form '_popups'
    $apply = $formType.GetMethod('ApplyPopupEdit', $private)
    $restore = $formType.GetMethod('RestorePopupList', $private)
    $generated = $flow.PreparePopupRename('popup1', 'confirm')
    $edited = $popups[0].Clone()
    $edited.CallName = 'confirm'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $generated))
    if (!$editor.Text.Contains('show("confirm");') -or !$restore.Invoke($form, @($false)) -or $editor.Text -cne $generated.OriginalCode) {
        throw 'Template regeneration interfered with the rename or its undo.'
    }
    $editor.Text = $fixture
    $plan = $flow.PreparePopupRename('popup1', 'confirm')
    $edited = $popups[0].Clone()
    $edited.CallName = 'confirm'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $plan))
    if ($popups[0].CallName -cne 'confirm' -or $editor.Text -cne $expected) { throw 'The popup edit did not apply the rename.' }
    if (!$restore.Invoke($form, @($false)) -or $popups[0].CallName -cne 'popup1' -or $editor.Text -cne $fixture) {
        throw 'Undo did not restore the original name and code together.'
    }
    if (!$restore.Invoke($form, @($true)) -or $popups[0].CallName -cne 'confirm' -or $editor.Text -cne $expected) {
        throw 'Redo did not reapply the name and code together.'
    }
    $editor.Text += "`n// Deliberate later edit"
    if ($flow.MatchesRenameSource($expected)) { throw 'Later code edits would be overwritten by a rename undo.' }

    $imported = ('// padding' + "`n") * 400 + 'void RunFlow() { show("confirm"); }'
    [IO.File]::WriteAllText($file, $imported)
    $null = $flow.GetType().GetMethod('ReadSource', $private).Invoke($flow, @($file.PSObject.BaseObject, $false))
    if (!$editor.ReadOnly) { throw 'The large imported file did not use a truncated preview.' }
    $plan = $flow.PreparePopupRename('confirm', 'done')
    $edited = $popups[0].Clone()
    $edited.CallName = 'done'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $plan))
    $project = [Activator]::CreateInstance($projectType)
    $project.Mode = $mode
    $flow.CaptureProject($project, $false)
    if ($project.FlowCode -cne $imported.Replace('show("confirm")', 'show("done")') -or
        [IO.File]::ReadAllText($file) -cne $imported) {
        throw 'Renaming an imported file did not keep the full updated draft and the original file.'
    }
} finally {
    $form.Dispose()
    [IO.File]::Delete($file)
}

Write-Output 'C++ rename passed for direct calls, preview line numbers, list undo/redo and a large imported file.'
