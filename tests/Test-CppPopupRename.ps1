param(
    [Parameter(Mandatory = $true)] [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$renameType = $assembly.GetType('ErrorReportLauncher.CppPopupRename', $true)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$renameCall = $renameType.GetMethod('Create')
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$openWindow = [Action[object,string,object]] { param($project, $path, $draft) }

function Get-Field($Target, [string]$Name) {
    ,($Target.GetType().GetField($Name, $private).GetValue($Target))
}

function Assert-RenameSync([string]$Name, [string]$Code, [string]$Stage) {
    $null = $sync.Invoke($flow, $null)
    $preview = $Code.Substring(0, [Math]::Min(4000, $Code.Length))
    if ($popups[0].CallName -cne $Name -or $editor.Text -cne $preview -or
        $editor.ReadOnly -ne ($Code.Length -gt 4000) -or (Get-Field $flow '_draft') -cne $Code -or
        [IO.File]::ReadAllText($file).Replace("`r`n", "`n") -cne $Code) {
        throw "The popup name, preview, full code and project flow.cpp did not agree after $Stage."
    }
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
$destination = Join-Path ([IO.Path]::GetTempPath()) ('erm-rename-' + [Guid]::NewGuid().ToString('N') + '.ermproj')
$projectPath = $null
try {
    $projectPath = $formType.GetMethod('CreateCppProject', $private).Invoke($form, @($destination.PSObject.BaseObject))
    $folder = [IO.Path]::GetDirectoryName($projectPath)
    $file = Join-Path $folder 'flow.cpp'
    $flow = Get-Field $form '_flowPage'
    $sync = $flow.GetType().GetMethod('CheckProjectSource', $private)
    $editor = Get-Field $flow '_template'
    $null = $editor.Handle
    $popups = Get-Field $form '_popups'
    $apply = $formType.GetMethod('ApplyPopupEdit', $private)
    $restore = $formType.GetMethod('RestorePopupList', $private)
    $generated = $flow.PreparePopupRename('popup1', 'confirm')
    $edited = $popups[0].Clone()
    $edited.CallName = 'confirm'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $generated))
    Assert-RenameSync 'confirm' $generated.UpdatedCode 'template rename'
    if (!$restore.Invoke($form, @($false))) { throw 'Could not undo template rename.' }
    Assert-RenameSync 'popup1' $generated.OriginalCode 'template undo'
    $editor.Text = $fixture
    $plan = $flow.PreparePopupRename('popup1', 'confirm')
    $edited = $popups[0].Clone()
    $edited.CallName = 'confirm'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $plan))
    Assert-RenameSync 'confirm' $expected 'rename'
    if (!$restore.Invoke($form, @($false))) { throw 'Could not undo rename.' }
    Assert-RenameSync 'popup1' $fixture 'undo'
    if (!$restore.Invoke($form, @($true))) { throw 'Could not redo rename.' }
    Assert-RenameSync 'confirm' $expected 'redo'
    $editor.Text += "`n// Deliberate later edit"
    if ($flow.MatchesRenameSource($expected)) { throw 'Later code edits would be overwritten by a rename undo.' }

    Assert-RenameSync 'confirm' ($expected + "`n// Deliberate later edit") 'inline edit'
    $longCode = ('// padding' + "`n") * 400 + 'void RunFlow() { show("confirm"); }'
    $renamedCode = $longCode.Replace('show("confirm")', 'show("done")')
    [IO.File]::WriteAllText($file, $longCode)
    Assert-RenameSync 'confirm' $longCode 'external edit'
    $plan = $flow.PreparePopupRename('confirm', 'done')
    $edited = $popups[0].Clone()
    $edited.CallName = 'done'
    $null = $apply.Invoke($form, [object[]]@(0, $edited, $plan))
    Assert-RenameSync 'done' $renamedCode 'rename outside the preview'
    if (!$restore.Invoke($form, @($false))) { throw 'Could not undo long rename.' }
    Assert-RenameSync 'confirm' $longCode 'undo outside the preview'
    if (!$restore.Invoke($form, @($true))) { throw 'Could not redo long rename.' }
    Assert-RenameSync 'done' $renamedCode 'redo outside the preview'
} finally {
    $form.Dispose()
    if ($projectPath) {
        [IO.File]::Delete($projectPath)
        [IO.File]::Delete($file)
        [IO.File]::Delete((Join-Path $folder 'PopupFlow.h'))
        [IO.Directory]::Delete($folder)
    }
}

Write-Output 'C++ rename passed for direct calls, preview line numbers and synchronized undo/redo in short and long project files.'
