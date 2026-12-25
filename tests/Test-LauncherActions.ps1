param([Parameter(Mandatory = $true)] [string]$LauncherPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$main = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$mode = $assembly.GetType('ErrorReportLauncher.ProjectMode', $true)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$create = $main.GetConstructors($private)[0]
$openWindow = [Action[object,string,object]] { param($project, $path, $draft) }

function Get-Field($target, $name) {
    ,$target.GetType().GetField($name, $private).GetValue($target)
}

function Assert-Actions($window, [string]$expected) {
    $session = $main.GetProperty('Gestures', $private).GetValue($window)
    $actual = (Get-Field $session '_actions').ToArray() -join ','
    if ($actual -cne $expected) { throw "Expected [$expected], got [$actual]" }
}

function Invoke-Click($control) {
    $control.GetType().GetMethod('OnClick', $private).Invoke($control, @([EventArgs]::Empty))
}

$first = $create.Invoke(@($openWindow))
$second = $create.Invoke(@($openWindow))
$editor = [Activator]::CreateInstance($assembly.GetType('ErrorReportLauncher.PopupEditorForm'), @($null, $false))
try {
    $editor.Owner = $first
    $editor.GetType().GetMethod('OnLoad', $private).Invoke($editor, @([EventArgs]::Empty))
    (Get-Field $editor '_functionCombo').SelectedIndex = 3
    [Windows.Forms.Application]::DoEvents()
    $choose = $main.GetMethod('ChooseProjectMode', $private)
    $choose.Invoke($first, @([Enum]::Parse($mode, 'Sequential')))
    $choose.Invoke($second, @([Enum]::Parse($mode, 'CppFlow')))
    $about = $main.GetMethod('CreateAboutDialog', $private).Invoke($first, @())
    $flow = Get-Field $second '_flowPage'
    (Get-Field $flow '_template').Text = '// text is not an action'
    (Get-Field $first '_logFolder').Text = 'test-folder'
    (Get-Field $editor '_customText').Text = 'test-message'
    (Get-Field $editor '_hideClose').Checked = $true
    Assert-Actions $first ''
    Assert-Actions $second ''

    $first.MainMenuStrip.Items[0].DropDownItems[0].PerformClick()
    Invoke-Click (Get-Field (Get-Field $first '_rows')[0] '_copyButton')
    $undo = [Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Z
    $handled = $main.GetMethod('ProcessCmdKey', $private).Invoke($first, @([Windows.Forms.Message]::new(), $undo))
    if (!$handled) { throw 'Undo shortcut not handled' }
    Invoke-Click (Get-Field $editor '_hideClose')
    Assert-Actions $first 'NewProject,CopyPopup,UndoList,ToggleClose'
    Assert-Actions $second ''

    $heading = $about.Controls.Find('heading', $true)[0]
    $up = [Windows.Forms.MouseEventArgs]::new('Left', 1, 1, 1, 0)
    [Windows.Forms.Control].GetMethod('OnMouseUp', $private).Invoke($heading, @($up))
    Assert-Actions $first 'NewProject,CopyPopup,UndoList,ToggleClose,heading'
    Invoke-Click (Get-Field $first '_useRuntimeFolder')
    Assert-Actions $first 'CopyPopup,UndoList,ToggleClose,heading,LogsInFolder'
    $second.MainMenuStrip.Items[0].DropDownItems[0].PerformClick()
    Assert-Actions $second 'NewProject'
} finally {
    if ($about) { $about.Dispose() }
    $editor.Dispose()
    $first.Dispose()
    $second.Dispose()
}
Write-Output 'Verified menu, button, shortcut, owned dialog, About, rolling sequence, text exclusion and project isolation.'
