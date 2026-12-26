param([Parameter(Mandatory=$true)][string]$LauncherPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$main = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$project = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
$cpp = $assembly.GetType('ErrorReportLauncher.CppFlowProject', $true)
$callback = [Action[object,string,object]] { param($project, $path, $draft) }
$root = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$dir = Join-Path $root ('erm-flow-sync-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($dir)
$form = [Activator]::CreateInstance($main, $private, $null, @($callback), $null)
function Get-Field($target, $name) {
    ,$target.GetType().GetField($name, $private).GetValue($target)
}
function Wait-Sync([scriptblock]$condition, [string]$failure) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $condition) { return }
        Start-Sleep -Milliseconds 15
    } while ($watch.ElapsedMilliseconds -lt 3500)
    throw $failure
}
try {
    $path = $main.GetMethod('CreateCppProject', $private).Invoke($form, @([IO.Path]::Combine($dir,'Moon.ermproj')))
    $file = [IO.Path]::Combine($dir,'Moon','flow.cpp')
    $flow = Get-Field $form '_flowPage'
    $editor = Get-Field $flow '_template'
    $null = $editor.Handle
    $check = $flow.GetType().GetMethod('CheckProjectSource', $private)
    $flush = $flow.GetType().GetMethod('FlushProjectSource', $private)
    $save = $main.GetMethod('SaveProject', $private)
    if ((Get-Field $flow '_source').Text -ne $file -or !(Test-Path (Join-Path $dir 'Moon\PopupFlow.h')) -or
        $cpp::ReadCode($file) -cne $editor.Text -or !$editor.Text.Contains('show("popup1")')) {
        throw 'Fresh project did not bind its own complete template and header.'
    }
    if ($assembly.GetType('ErrorReportLauncher.LongSourcePage') -or $flow.GetType().GetMethod('SelectSource',$private) -or
        $flow.GetType().GetMethod('RefreshSource',$private)) { throw 'Old source actions still present.' }

    $first = "void RunFlow() {`n    show(`"popup1`");`n}"
    $editor.Text = $first
    Wait-Sync { $cpp::ReadCode($file) -ceq $first } 'Typing did not persist automatically.'
    if (Get-Field $form '_projectChanged') { throw 'Source-only synchronization left the project dirty.' }
    $editor.Select(0,0)
    $editor.SelectedText = '// start' + "`n"
    $null = $check.Invoke($flow,$null)
    $editor.Undo()
    if (!$flush.Invoke($flow,$null) -or $cpp::ReadCode($file) -cne $first) { throw 'Sync broke editor undo.' }

    $large = ("// example`n" * 600) + $first
    $next = Join-Path $dir 'replacement.tmp'
    [IO.File]::WriteAllText($next,$large)
    [IO.File]::Replace($next,$file,(Join-Path $dir 'old.txt'))
    Wait-Sync { $editor.ReadOnly -and $editor.TextLength -eq 4000 } 'External replacement not detected.'
    if ((Get-Field $flow '_draft') -cne $large -or !$save.Invoke($form,@($false)) -or
        $project::Load($path).FlowCode -cne $large) { throw 'Saving truncated long code.' }

    foreach ($encoding in @([Text.UTF8Encoding]::new($false),[Text.UTF8Encoding]::new($true),
        [Text.Encoding]::Unicode,[Text.Encoding]::BigEndianUnicode)) {
        $external = "// " + $encoding.WebName + " " + [char]0x4e2d + "`r`nvoid RunFlow() {}"
        [IO.File]::WriteAllText($file,$external,$encoding)
        $null = $check.Invoke($flow,$null)
        if ($editor.ReadOnly -or $editor.Text -cne $external.Replace("`r`n","`n")) { throw 'External edit lost.' }
        $editor.Text += ' // edit'
        $null = $check.Invoke($flow,$null)
        $expected = $encoding.GetPreamble() + $encoding.GetBytes($external + ' // edit')
        if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($file)) -cne [Convert]::ToBase64String($expected)) {
            throw 'Encoding, BOM or CRLF changed.'
        }
    }

    $editor.Text = 'local work'
    [IO.File]::WriteAllText($file,'other work')
    $null = $check.Invoke($flow,$null)
    if (!(Get-Field $flow '_sourceIssue') -or $editor.Text -cne 'local work' -or
        [IO.File]::ReadAllText($file) -cne 'other work') { throw 'Concurrent edits were overwritten.' }
    $copy = [Activator]::CreateInstance($project)
    $copy.Mode = 'CppFlow'
    $flow.CaptureProject($copy,$true)
    if ($copy.FlowCode -cne 'local work') { throw 'Save As lost the local copy during a conflict.' }
    [IO.File]::WriteAllText($file,'local work')
    $null = $check.Invoke($flow,$null)
    if (Get-Field $flow '_sourceIssue') { throw 'Identical changes remained in conflict.' }

    [IO.File]::Delete($file)
    $null = $check.Invoke($flow,$null)
    if ([IO.File]::Exists($file) -or !(Get-Field $flow '_sourceIssue')) { throw 'Missing source silently re-created.' }
    [IO.File]::WriteAllBytes($file,[byte[]]@(0xfe,0xaa))
    $null = $check.Invoke($flow,$null)
    if ($editor.Text -cne 'local work' -or !(Get-Field $flow '_sourceIssue')) { throw 'Invalid source replaced the editor.' }
    [IO.File]::WriteAllText($file,$first)
    $null = $check.Invoke($flow,$null)
    $lock = [IO.File]::Open($file,'Open','ReadWrite','None')
    try {
        $editor.Text = '// queued'
        $null = $check.Invoke($flow,$null)
        if (!(Get-Field $flow '_sourceIssue')) { throw 'Locked source did not pause sync.' }
    } finally { $lock.Dispose() }
    Wait-Sync { $cpp::ReadCode($file) -ceq '// queued' } 'Failed to retry after file was unlocked.'

    $null = $flow.GetType().GetMethod('ClearCode',$private).Invoke($flow,$null)
    $null = $check.Invoke($flow,$null)
    if ($cpp::ReadCode($file) -cne '') { throw 'Clear failed to update flow.cpp.' }
    $null = $flow.GetType().GetMethod('RestoreTemplate',$private).Invoke($flow,$null)
    $null = $check.Invoke($flow,$null)
    $template = $cpp::ReadCode($file)
    if (!$template.Contains('show("popup1")')) { throw 'Restoring the template failed.' }

    $other = $project::Load($path)
    $other.FlowCode = Get-Field $flow '_otherLanguageTemplate'
    $newPath = $other.SaveNewFolder((Join-Path $dir 'Other.ermproj'))
    $main.GetMethod('LoadProject',$private).Invoke($form,@($other,$newPath))
    $flow.RefreshPopups(0)
    $null = $check.Invoke($flow,$null)
    if ($other.FlowCode -cne $cpp::ReadCode($other.FlowSourcePath)) { throw 'Opening changed the template language.' }
    $editor.Text = '// other project'
    $null = $check.Invoke($flow,$null)
    if ($cpp::ReadCode($file) -cne $template -or $cpp::ReadCode($other.FlowSourcePath) -cne $editor.Text) {
        throw 'Project switch wrote to the wrong file.'
    }
} finally {
    $form.Dispose()
    $resolved = [IO.Path]::GetFullPath($dir)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $root.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -like 'erm-flow-sync-*') { [IO.Directory]::Delete($resolved,$true) }
}
Write-Output 'Project flow sync, conflict protection, editor undo, long files, encodings and project isolation passed.'
