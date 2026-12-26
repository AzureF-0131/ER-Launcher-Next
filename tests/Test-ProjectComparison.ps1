param([Parameter(Mandatory = $true)] [string]$LauncherPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$context = [Windows.Forms.WindowsFormsSynchronizationContext]::new()
[Threading.SynchronizationContext]::SetSynchronizationContext($context)
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$project = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
$cpp = $assembly.GetType('ErrorReportLauncher.CppFlowProject', $true)
$popup = $assembly.GetType('ErrorReportLauncher.PopupDefinition', $true)
$snapshot = $assembly.GetType('ErrorReportLauncher.ComparisonInput', $true)
$delta = $assembly.GetType('ErrorReportLauncher.ProjectComparison', $true)
$tools = $assembly.GetType('ErrorReportLauncher.ProjectComparisonPage', $true)
$language = $assembly.GetType('ErrorReportLauncher.UiLanguage').GetField('_useChinese',[Reflection.BindingFlags]'Static,NonPublic')
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$token = [Threading.CancellationToken]::None
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $parent ('erm-project-files-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($scratch)

function Assert-Rejected([scriptblock]$Operation) {
    try { $null = & $Operation } catch {
        $cause = $_.Exception.GetBaseException()
        if ($cause -is [IO.IOException] -or $cause -is [IO.InvalidDataException] -or $cause -is [OperationCanceledException]) { return }
        throw
    }
    throw "Operation unexpectedly succeeded: $Operation"
}

function Get-PageField([string]$Field) {
    ,$tools.GetField($Field,$private).GetValue($page)
}

function Get-PageBounds($control) {
    $page.RectangleToClient($control.RectangleToScreen($control.ClientRectangle))
}

function Assert-ComparisonView([bool]$HasChanges) {
    $page.PerformLayout()
    if ($empty.Visible -eq $HasChanges -or $grid.Visible -ne $HasChanges -or $preview.Visible -ne $HasChanges) {
        throw "Wrong empty state, grid or preview visibility for $($grid.RowCount) changes."
    }
    if ($HasChanges) {
        $list = Get-PageBounds $grid
        $detail = Get-PageBounds $preview
        if ($list.Height -le $grid.ColumnHeadersHeight -or $detail.Height -le 0 -or
            $list.IntersectsWith($detail) -or !$page.ClientRectangle.Contains($list) -or !$page.ClientRectangle.Contains($detail)) {
            throw "Clipped or overlapping differences and preview: $list, $detail."
        }
    }
}

function Wait-ForCompletion {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ((Get-PageField '_running') -and $watch.ElapsedMilliseconds -lt 5000) {
        [Windows.Forms.Application]::DoEvents()
        [Threading.SynchronizationContext]::SetSynchronizationContext($context)
        Start-Sleep -Milliseconds 5
    }
    if (Get-PageField '_running') { throw "Comparison page still busy." }
}

try {
    $language.SetValue($null,$false)
    $icon = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath "$PSScriptRoot\..\Assets\Launcher.ico").Path))
    $first = [Activator]::CreateInstance($project)
    $first.Mode = 'CppFlow'
    $first.FlowCode = 'void RunFlow() { show("one"); }'
    $first.ExecutableIcon = $icon
    $a = [Activator]::CreateInstance($popup)
    $a.Function = 'Custom'
    $a.Title = 'First'
    $a.Buttons = 'OK'
    $a.CallName = 'one'
    $a.CustomIcon = $icon
    $b = $a.Clone()
    $b.Title = 'Second'
    $b.CallName = 'two'
    $popup.GetProperty('CustomIcon').SetValue($b,$null)
    $first.Popups.Add($a)
    $first.Popups.Add($b)
    $package = Join-Path $scratch 'source'
    $cpp::WritePackage($package,$first.Popups,$first.FlowCode,$null)
    $first.PackagePath = $package
    $source = $first.SaveNewFolder((Join-Path $scratch 'Original.ermproj'))
    $other = [Activator]::CreateInstance($project)
    $other.Mode = 'CppFlow'
    $other.FlowCode = 'void RunFlow() { show("two"); }'
    $other.Popups.Add($b.Clone())
    $changed = $a.Clone()
    $changed.Title = 'revised|title <sample>'
    $popup.GetProperty('CustomIcon').SetValue($changed,$null)
    $other.Popups.Add($changed)
    $second = $other.SaveNewFolder((Join-Path $scratch 'Revised.ermproj'))
    [IO.File]::WriteAllText((Join-Path $first.PackagePath 'extra.txt'),'unrelated')
    [IO.File]::WriteAllText((Join-Path (Split-Path $source) 'ignored.log'),'unrelated')
    $from = $snapshot::Read($source,$token)
    $to = $snapshot::Read($second,$token)
    $diff = [Activator]::CreateInstance($delta,@($from,$to,$true,$token))
    $notes = $diff.Report()
    if (!$diff.ByName -or !$notes.Contains('Position') -or !$notes.Contains('revised\|title &lt;sample&gt;') -or
        !$notes.Contains('flow.cpp') -or $notes.Contains($icon.Substring(0,100)) -or !$notes.Contains('Original icon')) {
        throw 'Unexpected report or icon content in output.'
    }
    $byIndex = [Activator]::CreateInstance($delta,@($from,$to,$false,$token))
    if ($byIndex.ByName -or $byIndex.Report().Contains('Position')) { throw 'Unexpected reorder when comparing by position.' }
    if ([Activator]::CreateInstance($delta,@($from,$from,$true,$token)).Rows.Count) { throw 'Identical project showed changes.' }
    if ($from.SourceHashes.Count -lt 10 -or !$from.SourceHashes.ContainsKey('PopupFlow.h') -or
        ($from.SourceHashes.Keys -match 'extra.txt|ignored.log')) { throw 'Unexpected project contents.' }
    $canceled = [Threading.CancellationToken]::new($true)
    Assert-Rejected { $snapshot::Read($source,$canceled) }
    Assert-Rejected { $snapshot::Read($first.FlowSourcePath,$token) }
    $reportPath = Join-Path $scratch 'report.md'
    Assert-Rejected { $diff.WriteReport($reportPath,$canceled) }
    $diff.WriteReport($reportPath,$token)
    Assert-Rejected { $byIndex.WriteReport($reportPath,$token) }
    Assert-Rejected { $diff.WriteReport($first.FlowSourcePath,$token) }
    if ([IO.File]::ReadAllText($reportPath) -cne $notes) { throw 'Exported report changed.' }

    function Drop-Projects($control,[string[]]$paths) {
        $data = [Windows.Forms.DataObject]::new()
        $data.SetData([Windows.Forms.DataFormats]::FileDrop,$false,$paths)
        $eventArgs = [Windows.Forms.DragEventArgs]::new($data,0,0,0,'Copy','None')
        $null = $control.GetType().GetMethod('OnDragEnter',$private).Invoke($control,@($eventArgs))
        if ($eventArgs.Effect -ne 'Copy') { throw 'Project drop rejected.' }
        $null = $control.GetType().GetMethod('OnDragDrop',$private).Invoke($control,@($eventArgs))
    }

    foreach ($locale in $true,$false) {
        $language.SetValue($null,$locale)
        $page = [Activator]::CreateInstance($tools,@($source))
        $font = [Drawing.Font]::new('Microsoft YaHei UI',9)
        try {
            $page.Font = $font
            $page.Size = [Drawing.Size]::new(800,460)
            $page.CreateControl()
            $grid = Get-PageField '_grid'
            $fields = Get-PageField '_projectFields'
            $compare = Get-PageField '_compare'
            $export = Get-PageField '_export'
            $names = Get-PageField '_names'
            $empty = $page.Controls.Find('comparisonEmpty',$true)[0]
            $preview = $page.Controls.Find('comparisonPreview',$true)[0]
            $footer = $tools.BaseType.GetProperty('Footer',$private).GetValue($page)
            if (!$footer.Contains($export) -or !$footer.Contains((Get-PageField '_status')) -or
                !$footer.Contains((Get-PageField '_cancel'))) { throw 'Incomplete comparison footer.' }
            if ($fields[0].Text -ne $source -or $compare.Enabled -or $export.Enabled -or $grid.RowCount -or
                !$names.Checked -or !$fields[0].ReadOnly -or !$fields[1].ReadOnly) { throw 'Unexpected initial state.' }
            Assert-ComparisonView $false
            Drop-Projects $page @($second)
            if ($fields[1].Text -ne $second -or !$compare.Enabled) { throw 'Right hand file not accepted.' }
            Assert-ComparisonView $false
            $left = Get-PageBounds $fields[0]
            $right = Get-PageBounds $fields[1]
            if ($left.Right -gt $right.Left -or $left.Top -ge $right.Bottom -or $right.Top -ge $left.Bottom) {
                throw "Project fields should be side by side: $left, $right."
            }
            foreach ($field in $fields) {
                $bounds = Get-PageBounds $field
                for ($parentControl = $field.Parent; $parentControl -ne $page; $parentControl = $parentControl.Parent) {
                    if (!(Get-PageBounds $parentControl).Contains($bounds)) { throw "Clipped project path: $bounds." }
                }
            }
            $compare.PerformClick()
            Wait-ForCompletion
            if ($grid.RowCount -ne $diff.Rows.Count -or !$export.Enabled) { throw (Get-PageField '_status').Text }
            Assert-ComparisonView $true
            $side = Get-PageField '_left'
            $image = $side.GetType().GetField('_icon',$private).GetValue($side)
            $text = $side.GetType().GetField('_text',$private).GetValue($side)
            foreach ($row in $grid.Rows) {
                $grid.CurrentCell = $row.Cells[0]
                if ($row.Cells[2].Value.Contains($icon.Substring(0,100))) { throw 'Image data in visible row.' }
                $change = $grid.Selected[4]
                if ($change.BeforeIcon) {
                    if (!$image.Visible -or !$image.Image -or $text.Visible) { throw 'Missing icon preview.' }
                } elseif (!$text.Visible -or $image.Visible -or $image.Image -or $text.Text -cne $change.Before) {
                    throw 'Text preview does not match the selected change.'
                }
            }
            $page.Size = [Drawing.Size]::new(1080,620)
            Assert-ComparisonView $true
            $canvas = [Drawing.Bitmap]::new($page.Width,$page.Height)
            try { $page.DrawToBitmap($canvas,$page.ClientRectangle) }
            finally { $canvas.Dispose() }
            $names.Checked = $false
            if ($grid.RowCount -or $export.Enabled) { throw 'Stale results after changing pairing.' }
            Assert-ComparisonView $false
            $compare.PerformClick()
            Wait-ForCompletion
            if ($grid.RowCount -ne $byIndex.Rows.Count) { throw 'Pairing did not change.' }
            Assert-ComparisonView $true
            Drop-Projects $page @($second,$source)
            if ($fields[0].Text -ne $second -or $fields[1].Text -ne $source -or $export.Enabled) {
                throw 'Dropping a pair did not clear previous results.'
            }
            Assert-ComparisonView $false
            Drop-Projects $fields[0] @($source)
            $compare.PerformClick()
            Wait-ForCompletion
            if ($grid.RowCount -or !$export.Enabled) { throw 'Identical projects should have no differences.' }
            Assert-ComparisonView $false
        } finally { $page.Dispose(); $font.Dispose() }
    }
    $language.SetValue($null,$false)
    if ([IO.File]::ReadAllText($first.FlowSourcePath) -cne $first.FlowCode) { throw 'Source modified by comparison.' }

    [IO.File]::WriteAllText([IO.Path]::ChangeExtension($source,'.ermgraph'),'{}')
    [IO.File]::WriteAllText([IO.Path]::ChangeExtension($source,'.ermquiz'),'{}')
    [IO.File]::WriteAllText((Join-Path (Split-Path $source) 'Other.ermquiz'),'unrelated')
    $designs = $snapshot::Read($source,$token)
    $designChanges = [Activator]::CreateInstance($delta,@($from,$designs,$true,$token))
    if ($designChanges.Rows.Count -ne 2 -or !$designChanges.Report().Contains('.ermquiz') -or
        !$designChanges.Report().Contains('.ermgraph')) { throw 'Design discovery failed.' }
    [IO.File]::AppendAllText([IO.Path]::ChangeExtension($source,'.ermgraph'),'changed')
    $revised = $snapshot::Read($source,$token)
    $designChanges = [Activator]::CreateInstance($delta,@($designs,$revised,$true,$token))
    if ($designChanges.Rows.Count -ne 1 -or !$designChanges.Report().Contains('Original.ermgraph (changed)')) { throw 'Design change missed.' }

    $before = $snapshot::Read($second,$token)
    $before.Project.FlowCode = "one`ntwo`nthree"
    $to.Project.FlowCode = "one`nadded`ntwo`nthree"
    $insert = [Activator]::CreateInstance($delta,@($before,$to,$true,$token))
    if ($insert.Rows.Count -ne 1 -or $insert.Rows[0].After -cne 'added') { throw 'Inserted line misaligned.' }
    $before.Project.FlowCode = 'a' * 270000
    $to.Project.FlowCode = 'b' * 270000
    $large = [Activator]::CreateInstance($delta,@($before,$to,$true,$token))
    if ($large.Rows.Count -ne 1 -or !$large.Report().Contains('Large file changed')) { throw 'Large change undetected.' }
    $before.Project.Popups[0].CallName = $before.Project.Popups[1].CallName
    if ([Activator]::CreateInstance($delta,@($before,$to,$true,$token)).ByName) { throw 'Duplicate names should match by index.' }
    $embedded = $cpp::ReadPackage($first.PackagePath)
    $embedded.Add('PopupFlow.h',[Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path (Split-Path $source) 'PopupFlow.h'))))
    foreach ($version in 1,2) {
        $legacy = Join-Path $scratch "legacy$version.ermproj"
        $data = @{Version=$version; CppFlowSelected=$true; Mode=2; Popups=@(); LogFolder=''; UseRuntimeFolder=$true;
            FlowCode='void RunFlow(){}';FlowPackage=$embedded;FlowSourcePath='C:\Archive\untouched.cpp'} | ConvertTo-Json -Depth 4
        [IO.File]::WriteAllText($legacy,$data)
        [IO.File]::WriteAllText([IO.Path]::ChangeExtension($legacy,'.ermquiz'),'unrelated')
        $old = $snapshot::Read($legacy,$token)
        if ($old.DesignHashes.Count -ne 0 -or $old.Project.FlowCode -cne 'void RunFlow(){}') { throw 'Legacy project handling failed.' }
        $mixed = [Activator]::CreateInstance($delta,@($from,$old,$true,$token))
        if ($mixed.Report().Contains('Source package')) { throw 'Equivalent legacy source packages differed.' }
    }
    $sequence = [Activator]::CreateInstance($project)
    $sequence.Mode = 'Sequential'
    $sequence.Popups.Add($b.Clone())
    $seqFile = $sequence.SaveNewFolder((Join-Path $scratch 'Sequence.ermproj'))
    [IO.File]::WriteAllText([IO.Path]::ChangeExtension($seqFile,'.ermgraph'),'{}')
    $saved = $snapshot::Read($seqFile,$token)
    if ($saved.DesignHashes.Count) { throw 'A sequential project included an unrelated design.' }
    $sequence.UseRuntimeFolder = $true
    $sequence.Popups[0].Infinite = $true
    $sequence.Popups[0].RepeatCount = 3
    $next = $snapshot::Read($sequence.SaveNewFolder((Join-Path $scratch 'Updated.ermproj')),$token)
    $changes = [Activator]::CreateInstance($delta,@($saved,$next,$true,$token))
    if ($changes.Rows.Count -ne 3 -or !$changes.Report().Contains('Infinite loop')) { throw 'Sequence settings missed.' }
} finally {
    $resolved = [IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($resolved) -eq $parent.TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -like 'erm-project-files-*') {
        [IO.Directory]::Delete($resolved,$true)
    }
}
Write-Output 'Project comparison passed. Checked settings, source, icons, design files, matching, drag and drop, and bilingual layout.'
