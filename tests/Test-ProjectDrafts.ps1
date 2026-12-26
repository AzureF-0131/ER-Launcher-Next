param(
    [Parameter(Mandatory = $true)] [string]$LauncherPath,
    [Parameter(Mandatory = $true)] [string]$IconPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$modeType = $assembly.GetType('ErrorReportLauncher.ProjectMode', $true)
$storeType = $assembly.GetType('ErrorReportLauncher.ProjectDraftStore', $true)
$projectType = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
$functionType = $assembly.GetType('ErrorReportLauncher.ReportFunction', $true)
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,NonPublic'
$callback = [Action[object,string,object]] { param($project, $path, $draft) }
$icon = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $IconPath).Path))
$mode = [Enum]::Parse($modeType, 'CppFlow')
$template = "#include <numeric>`nvoid RunFlow() { int x = std::lcm(2, 3); }"
$root = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $root ('erm-drafts-test-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($scratch)
$store = [Activator]::CreateInstance($storeType, @((Join-Path $scratch 'drafts').PSObject.BaseObject))
$leaseField = $formType.GetField('_draftLease', $instance)
$changed = $formType.GetField('_projectChanged', $instance)
$recover = $formType.GetMethod('RestoreDraftCore', $instance)
$form = $null
$restored = $null
$lease = $null

function New-LauncherForm {
    ,([Activator]::CreateInstance($formType, $instance, $null, @($callback), $null))
}

function Get-Field($Target, [string]$Name) {
    ,($Target.GetType().GetField($Name, $instance).GetValue($Target))
}

function Wait-ForAutosave([Windows.Forms.Timer]$Timer) {
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($Timer.Enabled -and $wait.ElapsedMilliseconds -lt 3000) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    if ($Timer.Enabled) { throw 'The autosave timer did not finish.' }
}

try {
    $form = New-LauncherForm
    $create = $formType.GetMethod('CreateCppProject', $instance)
    $collision = (Join-Path $scratch 'Existing.ermproj').PSObject.BaseObject
    $null = [IO.Directory]::CreateDirectory((Join-Path $scratch 'Existing'))
    try {
        $null = $create.Invoke($form, @($collision))
        throw 'The project creator accepted an existing directory.'
    } catch {
        if ($_.Exception.GetBaseException() -isnot [IO.IOException]) { throw }
    }
    if ($null -ne (Get-Field $form '_projectMode') -or $null -ne (Get-Field $form '_projectPath')) {
        throw 'An unsuccessful create left the mode picker.'
    }
    $newFile = (Join-Path $scratch 'Initial.ermproj').PSObject.BaseObject
    $initial = $create.Invoke($form, @($newFile))
    if ((Get-Field $form '_projectMode') -ne $mode -or (Get-Field $form '_projectPath') -ne $initial -or
        ![IO.File]::Exists((Join-Path $scratch 'Initial\flow.cpp')) -or
        ![IO.File]::Exists((Join-Path $scratch 'Initial\PopupFlow.h'))) {
        throw 'Creating a C++ project did not bind a complete project folder.'
    }
    $flow = Get-Field $form '_flowPage'
    $editor = Get-Field $flow '_template'
    $null = $editor.Handle
    $timer = Get-Field $form '_draftTimer'
    $timer.Interval = 20
    $lease = $store.Create()
    $leaseField.SetValue($form, $lease)
    $popups = Get-Field $form '_popups'
    $popups[0].Function = [Enum]::Parse($functionType, 'Custom')
    $popups[0].Title = 'Autosaved popup'
    $popups[0].CustomIcon = $icon
    $formType.GetField('_executableIcon', $instance).SetValue($form, $icon)
    $editor.Text = $template
    if (!$changed.GetValue($form) -or !$timer.Enabled) { throw 'Changing a project did not arm autosave.' }
    Wait-ForAutosave $timer
    if ($store.ListAvailable().Count -ne 0) { throw 'A live draft is visible from another project window.' }
    if ($lease.Read().FlowCode -cne $template) { throw 'The timer snapshot lost the edited code.' }
    $editor.Text += "`n// Later edit"
    Wait-ForAutosave $timer
    $form.Dispose()
    $form = $null
    $items = $store.ListAvailable()
    if ($items.Count -ne 1 -or $items[0].ProjectPath -ne $initial) { throw 'A project draft could not be discovered after closing the window.' }
    $lease = $store.TryOpen($items[0].Id)
    if ($null -eq $lease) { throw 'Could not claim the closed window draft.' }
    $snapshot = $lease.Read()
    if (!$snapshot.FlowCode.EndsWith('// Later edit') -or $snapshot.Settings.ExecutableIcon -cne $icon -or
        $snapshot.Settings.Popups[0].CustomIcon -cne $icon -or $snapshot.Settings.Popups[0].Title -cne 'Autosaved popup') {
        throw 'The latest draft lost code, popup changes or an icon.'
    }

    $restored = New-LauncherForm
    $unexpectedPicker = [Func[string,string]] { param($oldPath) throw 'A saved project unexpectedly asked for a new folder.' }
    $result = $recover.Invoke($restored, @($lease, $unexpectedPicker))
    $restoredEditor = Get-Field (Get-Field $restored '_flowPage') '_template'
    if ($result -ne $initial -or $restoredEditor.Text -cne $snapshot.FlowCode -or
        $projectType::Load($initial).FlowCode -cne $snapshot.FlowCode -or
        (Get-Field $restored '_projectMode') -ne $mode -or !$changed.GetValue($restored)) {
        throw 'The recovered window did not restore the project, mode and unsaved code.'
    }
    $null = $formType.GetMethod('ClearDraft', $instance).Invoke($restored, $null)
    if ($store.ListAvailable().Count -ne 0) { throw 'Discarding the owned draft left a recovery entry.' }
    $restored.Dispose()

    # Simulate a draft saved before C++ projects required their own folder.
    $snapshot.ProjectPath = $null
    $snapshot.SettingsFingerprint = $null
    $lease = $store.Create()
    try { $lease.Save($snapshot) } finally { $lease.Dispose() }
    $restored = New-LauncherForm
    $cancel = [Func[string,string]] { param($oldPath) return $null }
    $lease = $store.TryOpen($store.ListAvailable()[0].Id)
    $result = $recover.Invoke($restored, @($lease, $cancel))
    if ($null -ne $result -or $null -ne (Get-Field $restored '_projectMode') -or $store.ListAvailable().Count -ne 1) {
        throw 'Cancelling recovery must leave the mode picker and original draft intact.'
    }
    $select = [Func[string,string]] { param($oldPath) Join-Path $scratch 'Recovered.ermproj' }
    $lease = $store.TryOpen($store.ListAvailable()[0].Id)
    $result = $recover.Invoke($restored, @($lease, $select))
    $recovered = $projectType::Load($result)
    if ($result -ne (Join-Path $scratch 'Recovered\Recovered.ermproj') -or $recovered.FlowCode -cne $snapshot.FlowCode -or
        $recovered.Popups[0].CustomIcon -cne $icon -or (Get-Field $restored '_projectPath') -ne $result -or
        $changed.GetValue($restored) -or $store.ListAvailable().Count -ne 0) {
        throw 'Detached recovery must persist the full C++ project before consuming its draft.'
    }

    $legacyFile = Join-Path $scratch 'Legacy.ermproj'
    $legacySettings = '{"Version":2,"Mode":2,"LogFolder":"","UseRuntimeFolder":true,"Popups":[],"FlowCode":"// embedded","FlowSourcePath":"external.cpp"}'
    [IO.File]::WriteAllText($legacyFile, $legacySettings)
    $legacy = $projectType::Load($legacyFile)
    $destination = (Join-Path $scratch 'Migrated.ermproj').PSObject.BaseObject
    $converted = $formType.GetMethod('SaveCppFolder', $static).Invoke($null, @($legacy, $destination))
    $migrated = $projectType::Load($converted)
    if ($migrated.FlowCode -cne '// embedded' -or $migrated.FlowSourcePath -ne (Join-Path $scratch 'Migrated\flow.cpp') -or
        [IO.File]::ReadAllText($legacyFile) -cne $legacySettings) {
        throw 'Converting a legacy project must use its embedded code and leave the original project untouched.'
    }

    $project = $snapshot.Settings
    $project.FlowCode = 'void RunFlow() {}'
    $path = $project.SaveNewFolder((Join-Path $scratch 'Saved.ermproj'))
    $flowPath = Join-Path (Split-Path -Parent $path) 'flow.cpp'
    $savedSettings = [IO.File]::ReadAllText($path)
    $snapshot.ProjectPath = $path
    $snapshot.SettingsFingerprint = $projectType.GetProperty('SettingsFingerprint', $instance).GetValue($project)
    $namedLease = $store.Create()
    try { $namedLease.Save($snapshot) } finally { $namedLease.Dispose() }
    if ([IO.File]::ReadAllText($path) -cne $savedSettings -or [IO.File]::ReadAllText($flowPath) -cne $project.FlowCode) {
        throw 'Writing the draft modified the formal project files.'
    }
    $findOriginal = $formType.GetMethod('FindDraftOriginal', $static)
    if ($null -eq $findOriginal.Invoke($null, @($snapshot))) { throw 'The unchanged original project did not match its draft.' }
    [IO.File]::AppendAllText($path, [Environment]::NewLine)
    if ($null -ne $findOriginal.Invoke($null, @($snapshot))) { throw 'The draft would replace settings changed on disk.' }

    $form = New-LauncherForm
    $sequential = [Enum]::Parse($modeType, 'Sequential')
    $null = $formType.GetMethod('ChooseProjectMode', $instance).Invoke($form, @($sequential))
    $timer = Get-Field $form '_draftTimer'
    $timer.Interval = 20
    $sequentialLease = $store.Create()
    $leaseField.SetValue($form, $sequentialLease)
    $logFolder = Get-Field $form '_logFolder'
    $logFolder.Text = 'C:\Logs\Draft'
    $runtimeFolder = Get-Field $form '_useRuntimeFolder'
    $runtimeFolder.Checked = $false
    Wait-ForAutosave $timer
    $sequence = $sequentialLease.Read()
    if ($sequence.Settings.Mode -ne $sequential -or $sequence.Settings.LogFolder -cne $logFolder.Text -or
        $sequence.Settings.UseRuntimeFolder -or $sequence.FlowCode -ne $null) {
        throw 'The sequential draft did not preserve its log settings and mode.'
    }
} finally {
    if ($restored) { $restored.Dispose() }
    if ($form) { $form.Dispose() }
    if ($lease) { $lease.Dispose() }
    $resolved = [IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $root.TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -like 'erm-drafts-test-*') {
        [IO.Directory]::Delete($resolved, $true)
    }
}

Write-Output 'Autosave preserves current code, popups and icons, isolates live drafts, restores saved projects and migrates detached C++ drafts.'
