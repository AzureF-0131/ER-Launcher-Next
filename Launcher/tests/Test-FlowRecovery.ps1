param([Parameter(Mandatory = $true)] [string]$LauncherPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$storeType = $assembly.GetType('ErrorReportLauncher.ProjectDraftStore', $true)
$draftType = $assembly.GetType('ErrorReportLauncher.ProjectDraft', $true)
$cppType = $assembly.GetType('ErrorReportLauncher.CppFlowProject', $true)
$mode = [Enum]::Parse($assembly.GetType('ErrorReportLauncher.ProjectMode', $true), 'CppFlow')
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$callback = [Action[object,string,object]] { param($project, $path, $draft) }
$root = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $root ('erm-flow-recovery-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($scratch)
$store = [Activator]::CreateInstance($storeType, @($scratch.PSObject.BaseObject))
$leaseField = $formType.GetField('_draftLease', $private)
$form = $null

function Get-Field($Target, [string]$Name) {
    ,($Target.GetType().GetField($Name, $private).GetValue($Target))
}

try {
    $badPath = Join-Path $scratch ([Guid]::NewGuid().ToString('N') + '.json')
    [IO.File]::WriteAllText($badPath, '{"Settings":null,"SavedAtUtc":"\/Date(0)\/"}')
    if ($store.ListAvailable().Count -ne 0) { throw 'A corrupt draft was listed.' }

    $form = [Activator]::CreateInstance($formType, $private, $null, @($callback), $null)
    $null = $formType.GetMethod('ChooseProjectMode', $private).Invoke($form, @($mode))
    $flow = Get-Field $form '_flowPage'
    $editor = Get-Field $flow '_template'
    $null = $editor.Handle
    $needsConfirmation = $flow.GetType().GetProperty('NeedsImportConfirmation', $private)
    if ($needsConfirmation.GetValue($flow)) { throw 'The initial template should not require confirmation.' }
    $editor.SelectAll()
    $editor.SelectedText = 'work in progress'
    $editor.Undo()
    if (!$editor.CanRedo -or !$needsConfirmation.GetValue($flow)) { throw 'Import would silently clear redo history.' }
    $editor.Text = 'x' * 3999
    if (!$needsConfirmation.GetValue($flow)) { throw 'Import would silently replace edited code.' }
    $editor.Select(3999, 0)
    $editor.SelectedText = 'zz'
    $event = [Windows.Forms.KeyPressEventArgs]::new([char]'(')
    $null = $editor.GetType().GetMethod('OnKeyPress', $private).Invoke($editor, @($event))
    if (!$event.Handled -or $editor.TextLength -ne 3999 -or $editor.SelectionStart -ne 3999) {
        throw 'Overflow left a partial replacement or moved the cursor.'
    }
    $signature = [type[]]@([IntPtr], [int], [IntPtr], [IntPtr])
    $sendMessage = $editor.GetType().GetMethod('SendMessage', [Reflection.BindingFlags]'Static,NonPublic', $null, $signature, $null)
    foreach ($letter in @('z', 'q')) {
        $null = $sendMessage.Invoke($null, @($editor.Handle, 0x0102, [IntPtr][int][char]$letter, [IntPtr]::Zero))
    }
    if (!$editor.CanUndo -or $editor.TextLength -ne 4000 -or !$editor.Text.EndsWith('z')) {
        throw 'A rejected real keystroke cleared undo history or changed the code.'
    }
    $editor.Undo()
    if ($editor.TextLength -ne 3999 -or !$editor.CanRedo) { throw 'Undo failed after overflow.' }
    $editor.Redo()
    $event = [Windows.Forms.KeyPressEventArgs]::new([char]'q')
    $null = $editor.GetType().GetMethod('OnKeyPress', $private).Invoke($editor, @($event))
    if (!$event.Handled -or $editor.ReadOnly -or $editor.TextLength -ne 4000) { throw 'Editor limit handling failed.' }
    $editor.Select(3998, 2)
    $beforePaste = $editor.Text
    $editor.SelectedText = "a`r`nb"
    if ($editor.Text -cne $beforePaste -or $editor.SelectionLength -ne 2) {
        throw 'Oversized paste partially replaced the selected range.'
    }
    $editor.SelectedText = 'ok'
    if (!$editor.Text.EndsWith('ok') -or (Get-Field $flow '_draft') -cne $editor.Text) { throw 'Replacement at the limit failed.' }
    $editor.Undo()
    if ($editor.Text -cne $beforePaste) { throw 'Undo after an accepted replacement failed.' }

    $large = ('a' * 3999) + [char]::ConvertFromUtf32(0x1F600) + 'tail'
    $source = Join-Path $scratch 'large.cpp'
    [IO.File]::WriteAllText($source, $large)
    $null = $flow.GetType().GetMethod('ReadSource', $private).Invoke($flow, @($source.PSObject.BaseObject, $false))
    if (!$editor.ReadOnly -or $editor.TextLength -ne 3999 -or (Get-Field $flow '_draft') -cne $large) {
        throw 'Import did not preserve the complete source alongside a safe read-only preview.'
    }

    $capture = $formType.GetMethod('CaptureProject', $private)
    $project = $capture.Invoke($form, @($mode))
    $project.FlowCode = 'void RunFlow() {}'
    $package = Join-Path $scratch 'package'
    $cppType::WritePackage($package, $project.Popups, $project.FlowCode, $null)
    $project.PackagePath = $package
    $path = $project.SaveNewFolder((Join-Path $scratch 'Saved.ermproj'))
    $flow.RestoreProject($project)
    $null = $formType.GetMethod('SetProjectLocation', $private).Invoke($form, @($project, $path))
    $reload = $flow.GetType().GetMethod('ReadProjectSource', $private)
    $saveDraft = $formType.GetMethod('SaveDraft', $private)
    $editor.Text = 'discard me'
    $leaseField.SetValue($form, $store.Create())
    $null = $saveDraft.Invoke($form, $null)
    $null = $reload.Invoke($flow, @($project.FlowSourcePath))
    if ((Get-Field $form '_projectChanged') -or $leaseField.GetValue($form) -or $store.ListAvailable().Count) {
        throw 'A source-only refresh left discarded code in a recovery draft.'
    }
    $editor.Text = 'discard this too'
    (Get-Field $form '_popups')[0].Title = 'keep me'
    $leaseField.SetValue($form, $store.Create())
    $null = $saveDraft.Invoke($form, $null)
    [IO.File]::WriteAllText($project.FlowSourcePath, 'void RunFlow() { return; }')
    $null = $reload.Invoke($flow, @($project.FlowSourcePath))
    $draft = $leaseField.GetValue($form).Read()
    if ($draft.FlowCode -cne $editor.Text -or $draft.FlowBaseline -cne $editor.Text -or
        $draft.Settings.Popups[0].Title -cne 'keep me' -or !(Get-Field $form '_projectChanged')) {
        throw 'Reload failed to synchronize a draft with pending popup edits.'
    }

    $flow.RestoreDraft($draft, $project)
    if ((Get-Field $flow '_importedPackageDirectory') -cne $project.PackagePath) { throw 'Unchanged package detached.' }
    $definitions = Join-Path $project.PackagePath 'popups.cpp'
    $before = [IO.File]::ReadAllText($definitions)
    [IO.File]::Delete($definitions)
    $next = [Activator]::CreateInstance($draftType)
    $flow.CaptureDraft($next)
    if ($next.FlowPackage['popups.cpp'] -cne $draft.FlowPackage['popups.cpp']) {
        throw 'An autosave replaced a complete package with a partial copy.'
    }
    [IO.File]::WriteAllText($definitions, 'external changes')
    $flow.RestoreDraft($draft, $project)
    $saved = $capture.Invoke($form, @($mode))
    $flow.CaptureProject($saved, $false)
    $saved.SaveInFolder($path, $project, $flow.ProjectFlowBaseline)
    if ($saved.PackagePath -eq $project.PackagePath -or [IO.File]::ReadAllText($definitions) -cne 'external changes' -or
        [IO.File]::ReadAllText((Join-Path $saved.PackagePath 'popups.cpp')) -cne $before) {
        throw 'Saving the recovered package lost draft content or overwrote external changes.'
    }
    [IO.File]::Delete($definitions)
    $flow.RestoreDraft($draft, $project)
    $recovered = [Activator]::CreateInstance($draftType)
    $flow.CaptureDraft($recovered)
    if ($recovered.FlowPackage['popups.cpp'] -cne $draft.FlowPackage['popups.cpp']) { throw 'Missing package file lost on restore.' }
} finally {
    if ($form) { $form.Dispose() }
    $resolved = [IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $root.TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -like 'erm-flow-recovery-*') {
        [IO.Directory]::Delete($resolved, $true)
    }
}

Write-Output 'Flow import, editing limits, refresh, package recovery and corrupt draft handling passed.'
