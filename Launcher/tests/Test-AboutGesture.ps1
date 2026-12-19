param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath,
    [Parameter(Mandatory = $true)]
    [ValidateCount(5, 5)]
    [string[]]$Actions,
    [Parameter(Mandatory = $true)]
    [string]$HtmlPath
)

# The expected gesture and original page are supplied locally, never stored as test fixtures.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$egg = $assembly.GetType('ErrorReportLauncher.PelicanEasterEgg', $true)
$mainForm = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$language = $assembly.GetType('ErrorReportLauncher.UiLanguage', $true)
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,NonPublic'
$expected = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $HtmlPath).Path))
$opened = [Collections.Generic.List[string]]::new()
$receive = [Action[byte[]]] { param($page) $opened.Add([Convert]::ToBase64String($page)) }
$mouseUp = [Windows.Forms.Control].GetMethod('OnMouseUp', $instance)
$left = [Windows.Forms.MouseEventArgs]::new('Left', 1, 1, 1, 0)

function Send-Clicks([string[]]$Names) {
    foreach ($name in $Names) {
        $target = $panel.Controls[$name]
        $mouseUp.Invoke($target, @( $left ))
    }
}

function Wait-ForClicks([int]$Count) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    # DoEvents outside Application.Run uninstalls the WinForms context on .NET Framework.
    $context = [Threading.SynchronizationContext]::Current
    do {
        [Windows.Forms.Application]::DoEvents()
        [Threading.SynchronizationContext]::SetSynchronizationContext($context)
        Start-Sleep -Milliseconds 10
    } while ($egg.GetField('_checking', $instance).GetValue($session) -and $timer.ElapsedMilliseconds -lt 10000)
    if ($egg.GetField('_checking', $instance).GetValue($session)) { throw 'The gesture worker did not finish.' }
    if ($opened.Count -ne $Count) { throw "Expected $Count pages, received $($opened.Count)." }
}

$payload = $egg.GetMethod('ReadResource', $static).Invoke($null, @())
$payload[-1] = $payload[-1] -bxor 1
if ($null -ne $egg.GetMethod('TryDecrypt', $static).Invoke($null, @($payload, ($Actions -join "`n")))) {
    throw 'A page with a modified authentication tag was accepted.'
}

foreach ($chinese in @($true, $false)) {
    $language.GetField('_useChinese', $static).SetValue($null, $chinese)
    $main = $mainForm.GetConstructors($instance)[0].Invoke(@([Action[object,string,object]] {}))
    $about = $mainForm.GetMethod('CreateAboutDialog', $instance).Invoke($main, @())
    try {
        foreach ($name in $Actions) {
            if ($about.Controls.Find($name, $true).Count -ne 1) { throw "Missing or ambiguous About control: $name" }
        }
    } finally {
        $about.Dispose()
        $main.Dispose()
    }
}

# Exercise the real MouseUp handlers without launching the browser.
$form = [Windows.Forms.Form]::new()
try {
    $panel = [Windows.Forms.Panel]::new()
    $form.Controls.Add($panel)
    foreach ($name in ($Actions + 'other' | Select-Object -Unique)) {
        $label = [Windows.Forms.Label]::new()
        $label.Name = $name
        $panel.Controls.Add($label)
    }
    $session = [Activator]::CreateInstance($egg)
    $egg.GetMethod('Attach').Invoke($session, @($form, $receive))
    Send-Clicks $Actions[0..3]
    Start-Sleep -Milliseconds 1600
    Send-Clicks $Actions[4]
    Send-Clicks 'other'
    Send-Clicks $Actions[0..3]
    Wait-ForClicks 0
    Send-Clicks $Actions[4]
    Wait-ForClicks 1
    Send-Clicks $Actions[0..3]
    Wait-ForClicks 1
    Send-Clicks $Actions[4]
    Wait-ForClicks 2
    # Queue a correct window between two unrelated clicks without pumping the UI thread.
    Send-Clicks (@('other') + $Actions + @('other'))
    Wait-ForClicks 3
    # Overlapping matches should not open multiple pages for one burst.
    Send-Clicks ($Actions + $Actions)
    Wait-ForClicks 4
    # Closing or deactivating invalidates both in-flight and queued checks.
    Send-Clicks (@('other') + $Actions)
    [Windows.Forms.Form].GetMethod('OnDeactivate', $instance).Invoke($form, @([EventArgs]::Empty))
    Wait-ForClicks 4
    foreach ($page in $opened) {
        if ($page -cne $expected) { throw 'Unexpected HTML content.' }
    }
} finally { $form.Dispose() }
Write-Output 'Verified localized targets, timeout, rapid gestures, reset, deactivation, page integrity and HTML bytes.'
