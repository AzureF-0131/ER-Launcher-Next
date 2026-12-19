param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$editorType = $assembly.GetType('ErrorReportLauncher.PopupEditorForm', $true)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$createControls = [Windows.Forms.Control].GetMethod('CreateControl', $private, $null, [type[]]@([bool]), $null)
$validate = [Func[string,string]] { param($name) return $null }

function Get-EditorField($Editor, [string]$Name) {
    ,($editorType.GetField($Name, $private).GetValue($Editor))
}

foreach ($cppMode in @($false, $true)) {
    $editor = if ($cppMode) {
        [Activator]::CreateInstance($editorType, $private, $null, [object[]]@($null, $false, $validate, 'demo'), $null)
    } else {
        [Activator]::CreateInstance($editorType, [object[]]@($null, $false))
    }
    try {
        $null = $createControls.Invoke($editor, @($true))
        $null = $editorType.GetMethod('OnLoad', $private).Invoke($editor, @([EventArgs]::Empty))
        $selector = Get-EditorField $editor '_functionCombo'
        $table = Get-EditorField $editor '_paramsTable'
        $caption = $table.GetControlFromPosition(0, 0)
        $callName = Get-EditorField $editor '_callName'
        $callNameField = $callName.Parent
        $content = Get-EditorField $editor '_content'
        $preview = Get-EditorField $editor '_preview'
        $viewport = Get-EditorField $editor '_viewport'
        $footer = Get-EditorField $editor '_footer'
        $expectedRows = @(3, 5, 5, 8, 6)
        $customTitle = Get-EditorField $editor '_customTitle'

        foreach ($index in @(3, 0, 4, 2, 1, 3, 0, 3)) {
            $selector.SelectedIndex = $index
            [Windows.Forms.Application]::DoEvents()
            if ($table.GetControlFromPosition(0, 0) -ne $caption -or $selector.Parent -ne $table) {
                throw 'Switching popup types rebuilt the selector row.'
            }
            if ($cppMode -and ($callName.Parent -ne $callNameField -or $callName.Text -cne 'demo')) {
                throw 'Switching popup types disturbed the call name field.'
            }
            $rows = $expectedRows[$index] + [int]$cppMode
            if ($table.RowCount -ne $rows -or $table.Controls.Count -ne 2 * $rows) {
                throw "Unexpected parameter rows for popup type $index."
            }
            if ($preview.Parent.Top -lt $content.GetControlFromPosition(0, 0).Bottom -or $viewport.Bottom -gt $footer.Top) {
                throw 'The settings, preview and footer overlap.'
            }
            if ($index -eq 3) { $customTitle.Text = 'Preview redraw test' }
        }

        $selector.SelectedIndex = 0
        $selector.SelectedIndex = 3
        [Windows.Forms.Application]::DoEvents()
        if ($customTitle.Text -cne 'Preview redraw test' -or $preview.Data.Title -cne $customTitle.Text) {
            throw 'The preview lost the custom title after switching types.'
        }
    } finally {
        $editor.Dispose()
    }
}

$popupType = $assembly.GetType('ErrorReportLauncher.PopupDefinition', $true)
$functionType = $assembly.GetType('ErrorReportLauncher.ReportFunction', $true)
$language = $assembly.GetType('ErrorReportLauncher.UiLanguage', $true)
$strings = $assembly.GetType('ErrorReportLauncher.UiStrings', $true)
$build = $editorType.GetMethod('BuildDefinition', $private)
foreach ($useChinese in @($true, $false)) {
    $language.GetField('_useChinese', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $useChinese)
    foreach ($spec in @('yesno', 'yesnocancel|help')) {
        $popup = [Activator]::CreateInstance($popupType)
        $popup.Function = [Enum]::Parse($functionType, 'CustomMessageBox')
        $popup.Buttons = $spec
        $editor = [Activator]::CreateInstance($editorType, [object[]]@($popup, $true))
        try {
            $null = $createControls.Invoke($editor, @($true))
            $null = $editorType.GetMethod('OnLoad', $private).Invoke($editor, @([EventArgs]::Empty))
            $selector = Get-EditorField $editor '_functionCombo'
            $selector.SelectedIndex = 3
            [Windows.Forms.Application]::DoEvents()
            $expected = if ($spec -eq 'yesno') {
                if (-not (Get-EditorField $editor '_buttonsPanel').Enabled) { throw 'Preset checkboxes disabled.' }
                $strings.GetProperty('YesNoButtons').GetValue($null)
            } else {
                $strings.GetProperty('YesNoCancelButtons').GetValue($null) + '|' + $strings.GetProperty('Help').GetValue($null)
            }
            if ($build.Invoke($editor, @()).Buttons -cne $expected) { throw "Custom labels lost for $spec." }
            (Get-EditorField $editor '_customButtonSpec').Text = 'yesno|Custom'
            $selector.SelectedIndex = 4
            [Windows.Forms.Application]::DoEvents()
            if ($build.Invoke($editor, @()).Buttons -cne $spec) { throw 'Standard button set changed.' }
            $selector.SelectedIndex = 3
            [Windows.Forms.Application]::DoEvents()
            $saved = $build.Invoke($editor, @())
            if ($saved.Buttons -cne 'yesno|Custom') { throw 'Custom edits lost after switching types.' }
        } finally {
            $editor.Dispose()
        }
        $reopened = [Activator]::CreateInstance($editorType, [object[]]@($saved, $true))
        try {
            if ($build.Invoke($reopened, @()).Buttons -cne $saved.Buttons) { throw 'Custom labels changed on reopen.' }
        } finally {
            $reopened.Dispose()
        }
    }
}

Write-Output 'Popup editor type changes preserve layout, call names and localized button settings.'
