param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$modeType = $assembly.GetType('ErrorReportLauncher.ProjectMode', $true)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$openWindow = [Action[object,string,object]] { param($project, $path, $draft) }
$restore = $formType.GetMethod('RestorePopupList', $private)

foreach ($mode in @('Sequential', 'CppFlow')) {
    $form = [Activator]::CreateInstance($formType, $private, $null, @($openWindow), $null)
    try {
        $null = $formType.GetMethod('ChooseProjectMode', $private).Invoke($form, @([Enum]::Parse($modeType, $mode)))
        $popups = $formType.GetField('_popups', $private).GetValue($form)
        $copy = $formType.GetMethod('CopyPopup', $private)
        $firstName = $popups[0].CallName
        $null = $copy.Invoke($form, @(0))
        $copyName = $popups[1].CallName
        if ($popups.Count -ne 2 -or $copyName -ceq $firstName) { throw "$mode did not copy the popup." }
        if (!$restore.Invoke($form, @($false)) -or $popups.Count -ne 1 -or $popups[0].CallName -cne $firstName) {
            throw "$mode did not undo the copy."
        }
        if (!$restore.Invoke($form, @($true)) -or $popups.Count -ne 2 -or $popups[1].CallName -cne $copyName) {
            throw "$mode did not redo the copy."
        }
        $null = $restore.Invoke($form, @($false))
        $null = $copy.Invoke($form, @(0))
        if ($restore.Invoke($form, @($true))) { throw "$mode kept redo after a new change." }

        if ($mode -eq 'Sequential') {
            $rows = $formType.GetField('_rows', $private)
            $row = $rows.GetValue($form)[0]
            $count = $row.GetType().GetField('_countBox', $private)
            $count.GetValue($row).Text = '2'
            $count.GetValue($row).Text = '25'
            if (!$restore.Invoke($form, @($false)) -or $popups[0].RepeatCount -ne 1) {
                throw 'Undo did not restore the original popup count after a text edit.'
            }
            if (!$restore.Invoke($form, @($true)) -or $popups[0].RepeatCount -ne 25) {
                throw 'Redo did not restore the edited popup count.'
            }
            $row = $rows.GetValue($form)[0]
            $row.GetType().GetField('_infiniteCheck', $private).GetValue($row).Checked = $true
            if (!$restore.Invoke($form, @($false)) -or $popups[0].Infinite -or $popups[0].RepeatCount -ne 25) {
                throw 'Undo did not restore the loop state and previous popup count.'
            }
        }
    } finally {
        $form.Dispose()
    }
}

Write-Output 'Popup list undo and redo passed in both modes, including sequential count and loop changes.'
