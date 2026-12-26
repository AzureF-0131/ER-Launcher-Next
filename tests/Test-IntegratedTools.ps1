param([Parameter(Mandatory = $true)] [string]$LauncherPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,Public,NonPublic'
function LauncherType([string]$name) { $assembly.GetType("ErrorReportLauncher.$name", $true) }
function ReadField($target, $name) { ,$target.GetType().GetField($name, $private).GetValue($target) }
function Assert($ok, $message) { if (-not $ok) { throw $message } }

$main = LauncherType 'MainForm'
$create = $main.GetConstructors($private)[0]
$openWindow = [Action[object,string,object]] { param($project, $path, $draft) }
$prepare = $main.GetMethod('PreparePopupReplacement', $private)
$apply = $main.GetMethod('ApplyPopupReplacement', $private)
$restore = $main.GetMethod('RestorePopupList', $private)
$popup = LauncherType 'PopupDefinition'
$events = LauncherType 'PlaybackEvent'
$windowType = LauncherType 'ToolWindow'
$drop = LauncherType 'ToolDrop'
$codes = LauncherType 'WindowsCodes'
$units = LauncherType 'Measurements'
Assert ($codes::Explain('5', $false).Contains('0x80070005')) 'Win32 conversion'
Assert ($codes::Explain('-2147024891', $true).Contains('0x80070005')) 'Signed HRESULT conversion'
Assert ($codes::Explain('0X80070005', $true).Contains('(WIN32)')) 'HRESULT facility'
$rejected = $false
try { $null = $codes::Explain('0x100000000', $true) } catch { $rejected = $true }
Assert $rejected 'A value beyond 32 bits was accepted'
Assert ($units::Units().Length -eq 11) 'Unit categories'

$log = [IO.Path]::GetTempFileName()
try {
    $entry = [Activator]::CreateInstance($popup)
    $entry.Function = 'Custom'
    $entry.Title = 'Example'
    $entry.Text = "multiline" + [Environment]::NewLine + "Repeat: 7/7" + [Environment]::NewLine + "Error: in body"
    $entry.RepeatCount = 2
    $append = (LauncherType 'PlayerRunner').GetMethod('AppendLogEntry', $static)
    $append.Invoke($null,@($log, $entry, 1, 1, 1, -1, $null))
    $append.Invoke($null,@($log, $entry, 1, 1, 2, 0, '=Test, "failure"'))
    $parsed = $events.GetMethod('Parse', $static).Invoke($null,@([IO.File]::ReadAllText($log)))
    Assert ($parsed.Count -eq 2 -and !$parsed[0].Failed -and $parsed[1].Failed) 'Log failed to parse actual player output'
    Assert ($parsed[0].Outcome -eq '-1' -and $parsed[1].Repeat -eq '2/2') 'Wrong log details'
    $csv = $events.GetMethod('Csv',$static).Invoke($null, [object[]](,$parsed))
    Assert ($csv.Contains("'=Test") -and $csv.Contains('""failure""') -and $csv.Contains('"-1"')) 'CSV escaping'

    foreach ($mode in 'Sequential','CppFlow') {
        $zh = $mode -eq 'Sequential'
        (LauncherType 'UiLanguage').GetField('_useChinese',$static).SetValue($null,$zh)
        $form = $create.Invoke(@($openWindow))
        $projectPath = $null
        try {
            $menu = $form.MainMenuStrip.Items
            Assert ($menu[0].DropDownItems['compareProjects'].Enabled -and !$menu[1].Enabled) 'Start menu'
            foreach ($name in 'playbackLog','wave','chime','errorLookup','measurements') {
                Assert ($menu['tools'].DropDownItems[$name].Enabled) "Unavailable before opening a project: $name"
            }
            if ($mode -eq 'CppFlow') {
                $path = Join-Path ([IO.Path]::GetTempPath()) ('erm-tools-' + [Guid]::NewGuid().ToString('N') + '.ermproj')
                $projectPath = $main.GetMethod('CreateCppProject',$private).Invoke($form,@($path.PSObject.BaseObject))
            } else {
                $main.GetMethod('ChooseProjectMode',$private).Invoke($form,@([Enum]::Parse((LauncherType 'ProjectMode'),$mode)))
            }
            $edit = $menu[1].DropDownItems
            Assert ($edit['replacePopups'].Enabled -and $edit['replacePopups'].ShortcutKeys -eq 'Control,H') 'Replace menu'
            $open = $edit['openInEditor']
            Assert (($null -ne $open) -eq ($mode -eq 'CppFlow')) 'Wrong external editor menu availability'
            if ($mode -eq 'CppFlow') {
                $shortcut = [Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::Alt -bor [Windows.Forms.Keys]::E
                Assert ($open.Enabled -and $open.ShortcutKeys -eq $shortcut) 'Missing external editor shortcut'
            }
            $rows = ReadField $form '_popups'
            $rows[0].ErrorProgram = 'Example.exe'
            $custom = $entry.Clone()
            $custom.Text = 'Example example.'
            $custom.CallName = 'Example'
            $custom.Buttons = 'Example'
            $rows.Add($custom)
            $path = $entry.Clone()
            $path.Text = 'C:\Example\file'
            $path.Title = ''
            $path.CallName = 'Other'
            $rows.Add($path)
            $plan = $prepare.Invoke($form,@('Example','Next',$false,31))
            Assert ($plan.Count -eq 2 -and $plan.Occurrences -eq 4 -and $plan.SkippedPaths -eq 1) 'Replacement scope'
            $custom.Text = 'Newer text'
            Assert (!$apply.Invoke($form,@($plan))) 'Stale preview accepted'
            $custom.Text = 'Example example.'
            Assert ($apply.Invoke($form,@($plan))) 'Replacement failed'
            Assert ($rows[0].ErrorProgram -eq 'Next.exe' -and $rows[1].Text -ceq 'Next Next.') 'Replacement result'
            Assert ($rows[1].CallName -ceq 'Example' -and $rows[1].Buttons -ceq 'Example' -and $rows[2].Text -ceq 'C:\Example\file') 'Protected field changed'
            Assert ($restore.Invoke($form,@($false)) -and $rows[0].ErrorProgram -eq 'Example.exe' -and $rows[1].Text -ceq 'Example example.') 'Bulk undo'
            Assert ($restore.Invoke($form,@($true)) -and $rows[1].Title -eq 'Next') 'Bulk redo'
            Assert ($restore.Invoke($form,@($false))) 'Undo before preview'
            Assert ($prepare.Invoke($form,@('Example','',$true,2)).Occurrences -eq 1) 'Case sensitive removal'
            $names = @('replacePopups','compareProjects','playbackLog','wave','chime','errorLookup','measurements')
            foreach ($name in $names) {
                $body = switch ($name) {
                    'replacePopups' { [Activator]::CreateInstance((LauncherType 'ReplacementPage'),@($form)) }
                    'compareProjects' { [Activator]::CreateInstance((LauncherType 'ProjectComparisonPage'),[object[]](,$null)) }
                    'playbackLog' { (LauncherType 'PlaybackLog')::Create($null) }
                    'errorLookup' { (LauncherType 'ErrorLookup')::Create() }
                    'measurements' { $units::Create() }
                    default { (LauncherType 'AudioTools')::Create($name) }
                }
                $window = [Activator]::CreateInstance($windowType,@($form,$name,$body))
                $hostPanel = [Windows.Forms.Panel]::new()
                try {
                    $window.TopLevel = $false
                    $window.FormBorderStyle = 'None'
                    $hostPanel.Size = $window.Size
                    $hostPanel.Controls.Add($window)
                    $hostPanel.CreateControl()
                    $window.Visible = $true
                    $window.PerformLayout()
                    Assert ($body.Width -ge 760 -and $body.Height -ge 430 -and $body.Visible) "Hidden tool: $name"
                    if ($name -eq 'errorLookup') {
                        $code = $body.Controls.Find('errorCode',$true)[0]
                        $format = $body.Controls.Find('format',$true)[0]
                        $history = $body.Controls.Find('history',$true)[0]
                        $lookup = $body.Controls.Find('lookupCode',$true)[0]
                        $copy = $body.Controls.Find('copyResult',$true)[0]
                        $clear = $body.Controls.Find('clearHistory',$true)[0]
                        Assert ($history.RowCount -eq 1 -and $copy.Enabled) 'Missing default HRESULT'
                        $format.SelectedIndex = 1
                        $code.Text = '5'
                        Assert (!$copy.Enabled -and $code.Text -eq '5') 'Stale lookup after editing'
                        $lookup.PerformClick()
                        Assert ($history.RowCount -eq 2 -and $copy.Enabled -and $history.Selected[0] -eq 'Win32') 'Win32 lookup'
                        $history.CurrentCell = $history[0,1]
                        Assert ($format.SelectedIndex -eq 0 -and $code.Text -eq '0x80070005') 'Revisit HRESULT'
                        $lookup.PerformClick()
                        Assert ($history.RowCount -eq 2) 'Duplicate history row'
                        $code.Text = '0xZ'
                        $lookup.PerformClick()
                        Assert ($history.RowCount -eq 2 -and $body.Controls.Find('description',$true)[0].Text.Length -gt 0) 'Invalid lookup'
                        $clear.PerformClick()
                        Assert (!$clear.Enabled -and $history.RowCount -eq 0) 'History not cleared'
                    }
                    if ($name -eq 'measurements') {
                        $table = $body.Controls.Find('conversions',$true)[0]
                        Assert ($table.Selected[0] -eq 'GB') 'Selected unit lost when loading'
                        $doubleClick = $table.GetType().GetMethod('OnCellDoubleClick',$private)
                        $doubleClick.Invoke($table,@([Windows.Forms.DataGridViewCellEventArgs]::new(0,7)))
                        Assert ($body.Controls.Find('to',$true)[0].SelectedItem.Symbol -eq 'MiB') 'Unit table double-click'
                        foreach ($case in @(@(7,8,1,1,'1073741824'),@(4,1,2,32,'273.15'),@(8,2,6,8,'1'),@(4,0,1,-274,''))) {
                            $body.Controls.Find('family',$true)[0].SelectedIndex = $case[0]
                            $body.Controls.Find('from',$true)[0].SelectedIndex = $case[1]
                            $body.Controls.Find('to',$true)[0].SelectedIndex = $case[2]
                            $body.Controls.Find('input',$true)[0].Text = [string]$case[3]
                            $result = $body.Controls.Find('result',$true)[0].Text
                            if ($case[4]) { Assert ($result.Split(' ')[0] -eq $case[4]) "Unexpected conversion: $result" }
                            else { Assert ($result -notmatch '[0-9]') 'Allowed temperature below absolute zero' }
                        }
                    }
                    if ($name -eq 'playbackLog') {
                        Assert ($drop::TryOpen($body,[string[]]@($log))) 'Log drop'
                        $grid = $body.Controls.Find('entries',$true)[0]
                        Assert ($grid.RowCount -eq 2) 'Missing rows'
                        $body.Controls.Find('errors',$true)[0].Checked = $true
                        Assert ($grid.RowCount -eq 1 -and $grid.Selected[5].Failed) 'Errors filter'
                        $detail = $body.Controls.Find('logDetail',$true)[0]
                        Assert ($detail.Visible -and $detail.Text.Contains('failure')) 'Selection did not update log detail'
                        $body.Controls.Find('filter',$true)[0].Text = 'unmatched'
                        $body.Controls.Find('errors',$true)[0].Checked = $false
                        Assert ($grid.RowCount -eq 0) 'Text filter'
                        Assert (!$detail.Visible -and $detail.TextLength -eq 0) 'Stale log detail'
                        $body.Controls.Find('filter',$true)[0].Text = ''
                        $body.Controls.Find('errors',$true)[0].Checked = $true
                    }
                    if ($name -eq 'replacePopups') {
                        $body.Controls.Find('find',$true)[0].Text = 'Example'
                        $body.Controls.Find('replace',$true)[0].Text = 'Next'
                        $body.Controls.Find('preview',$true)[0].PerformClick()
                        Assert ($body.Controls.Find('apply',$true)[0].Enabled) 'Cannot apply preview'
                        $body.Controls.Find('replace',$true)[0].Text = 'Changed'
                        Assert (!$body.Controls.Find('apply',$true)[0].Enabled) 'Stale apply button'
                        $body.Controls.Find('preview',$true)[0].PerformClick()
                    }
                    $window.Size = $window.MinimumSize
                    $window.PerformLayout()
                    Assert ($body.Width -ge 760 -and $body.Height -ge 430) "Small window: $name"
                } finally {
                    $hostPanel.Dispose()
                    $window.Dispose()
                }
            }
        } finally {
            $form.Dispose()
            if ($projectPath) {
                $folder = [IO.Path]::GetDirectoryName($projectPath)
                [IO.File]::Delete($projectPath)
                [IO.File]::Delete((Join-Path $folder 'flow.cpp'))
                [IO.File]::Delete((Join-Path $folder 'PopupFlow.h'))
                [IO.Directory]::Delete($folder)
            }
        }
    }
} finally { [IO.File]::Delete($log) }
Write-Output 'Integrated tools passed.'
