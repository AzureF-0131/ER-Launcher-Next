param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$language = $assembly.GetType('ErrorReportLauncher.UiLanguage', $true)
$strings = $assembly.GetType('ErrorReportLauncher.UiStrings', $true)
$project = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
$preference = $assembly.GetType('ErrorReportLauncher.LanguagePreference', $true)
$mainForm = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$projectMode = $assembly.GetType('ErrorReportLauncher.ProjectMode', $true)
$popupType = $assembly.GetType('ErrorReportLauncher.PopupDefinition', $true)
$editorType = $assembly.GetType('ErrorReportLauncher.PopupEditorForm', $true)
$functionType = $assembly.GetType('ErrorReportLauncher.ReportFunction', $true)
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,NonPublic'
$openAnother = [Action[object,string,object]] { param($project, $path, $draft) }

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Get-Field($Target, [string]$Name) {
    ,$Target.GetType().GetField($Name, $instance).GetValue($Target)
}

$product = 'ER Launcher Next'
$repository = 'https://github.com/AzureF-0131/ER-Launcher-Next'
$versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($assembly.Location)
Assert ($versionInfo.ProductName -ceq $product) 'Incorrect Windows product name.'
Assert ($versionInfo.FileDescription -ceq $product) 'Incorrect Windows file description.'

$usesChinese = $language.GetMethod('UsesChinese', $static)
$system = [Enum]::Parse($preference, 'System')
foreach ($locale in @('zh-CN', 'zh-SG', 'zh-Hans', 'zh-TW', 'zh-HK', 'zh-Hant', 'ja-JP', 'en-US', 'fr-FR')) {
    $culture = [Globalization.CultureInfo]::GetCultureInfo($locale)
    $expected = $locale -in @('zh-CN', 'zh-SG', 'zh-Hans')
    Assert ($usesChinese.Invoke($null, [object[]]@($system, $culture)) -eq $expected) "Incorrect default for $locale."
}
$chinese = [Enum]::Parse($preference, 'SimplifiedChinese')
$english = [Enum]::Parse($preference, 'English')
Assert ($usesChinese.Invoke($null, [object[]]@($chinese, [Globalization.CultureInfo]::GetCultureInfo('en-US')))) 'Chinese override failed.'
Assert (-not $usesChinese.Invoke($null, [object[]]@($english, [Globalization.CultureInfo]::GetCultureInfo('zh-CN')))) 'English override failed.'

foreach ($useChinese in @($true, $false)) {
    $language.GetField('_useChinese', $static).SetValue($null, $useChinese)
    $form = $mainForm.GetConstructors($instance)[0].Invoke([object[]]@($openAnother))
    $editor = $null
    $customEditor = $null
    $about = $null
    try {
        Assert ($form.Text.EndsWith($product)) 'New project window has the wrong product name.'
        Assert ($strings::OpenProjectTitle.Contains($product)) 'Open project dialog has the wrong product name.'
        Assert ($strings::ProjectFileTypeName.Contains($product)) 'Incorrect Windows project file type.'
        Assert ($project::Filter.Contains($product) -and $project::Filter.Contains('*.ermproj')) 'Incorrect project file filter.'
        $menu = $form.MainMenuStrip.Items
        Assert ($menu.Count -eq 6 -and $menu[4].DropDownItems.Count -eq 3) 'Language menu is incomplete.'
        Assert ($menu[5].DropDownItems[0].Text.Contains($product)) 'About menu has the wrong product name.'
        Assert ($menu[5].DropDownItems[1].ToolTipText -ceq $repository) 'Incorrect Help menu repository.'
        Assert (($menu[4].Text -match '\p{IsCJKUnifiedIdeographs}') -eq $useChinese) 'Language menu is in the wrong language.'
        Assert ($menu[3].Name -eq 'tools' -and $menu[3].DropDownItems.Count -eq 7) 'Tools menu is incomplete.'
        foreach ($item in $menu[3].DropDownItems) {
            if ($item -is [Windows.Forms.ToolStripMenuItem]) {
                Assert (($item.Text -match '\p{IsCJKUnifiedIdeographs}') -eq $useChinese) 'Wrong tool language.'
            }
        }
        $mode = [Enum]::Parse($projectMode, 'CppFlow')
        $null = $mainForm.GetMethod('ChooseProjectMode', $instance).Invoke($form, [object[]]@($mode))
        Assert ($form.Text.EndsWith($product)) 'Project editor has the wrong product name.'
        $flow = Get-Field $form '_flowPage'
        $template = Get-Field $flow '_template'
        Assert (($template.Text -match '\p{IsCJKUnifiedIdeographs}') -eq $useChinese) 'Default C++ template is in the wrong language.'
        Assert ($template.Text.Contains('show("popup1");')) 'Template lost its popup call.'
        $names = [string[]]@('popup1')
        $generateTemplate = $assembly.GetType('ErrorReportLauncher.CppFlowProject', $true).GetMethod('GenerateTemplate')
        $template.Text = $generateTemplate.Invoke($null, [object[]]@($names, (-not $useChinese)))
        $copy = [Activator]::CreateInstance($popupType)
        $copy.CallName = 'popup2'
        (Get-Field $form '_popups').Add($copy)
        $flow.RefreshPopups($null)
        Assert ($template.Text.Contains('show("popup2");')) 'An unedited template in the other language stopped following the popup list.'
        $about = $mainForm.GetMethod('CreateAboutDialog', $instance).Invoke($form, @())
        Assert (($about.Text -match '\p{IsCJKUnifiedIdeographs}') -eq $useChinese) 'About dialog is in the wrong language.'
        Assert ($about.Text.Contains($product)) 'About dialog has the wrong title.'
        Assert ($about.Controls.Find('heading', $true)[0].Text -ceq $product) 'Incorrect About heading.'
        Assert ($about.Controls.Find('maintainers', $true)[0].Text -ceq 'AzureF-0131') 'Incorrect About maintainer.'
        Assert ($about.Controls.Find('repository', $true)[0].Text -ceq $repository) 'Incorrect About repository link.'

        $popup = [Activator]::CreateInstance($popupType)
        $popup.Function = [Enum]::Parse($functionType, 'CustomMessageBox')
        $popup.Title = 'Project title'
        $popup.Text = [string][char]0x4E2D + [char]0x6587
        $popup.Buttons = 'yesnocancel|help'
        $editor = [Activator]::CreateInstance($editorType, [object[]]@($popup, $true))
        $combo = Get-Field $editor '_messageBoxButtonsCombo'
        $result = $editorType.GetMethod('BuildDefinition', $instance).Invoke($editor, @())
        Assert (($combo.Text -match '\p{IsCJKUnifiedIdeographs}') -eq $useChinese) 'Button-set labels are in the wrong language.'
        Assert ($result.Buttons -ceq $popup.Buttons) 'Switching languages changed the standard button IDs.'
        Assert ($result.Title -ceq $popup.Title -and $result.Text -ceq $popup.Text) 'Localization changed project text.'

        $popup.Function = [Enum]::Parse($functionType, 'Custom')
        $popup.Buttons = [string][char]0x786E + [char]0x5B9A + '|Continue manually'
        $customEditor = [Activator]::CreateInstance($editorType, [object[]]@($popup, $true))
        $result = $editorType.GetMethod('BuildDefinition', $instance).Invoke($customEditor, @())
        Assert ($result.Buttons -ceq $popup.Buttons) 'Localization changed persisted custom button labels.'
    } finally {
        if ($about) { $about.Dispose() }
        if ($customEditor) { $customEditor.Dispose() }
        if ($editor) { $editor.Dispose() }
        $form.Dispose()
    }
}

Write-Output 'System language rules, branding, menu labels, C++ template and popup settings passed in both languages.'
