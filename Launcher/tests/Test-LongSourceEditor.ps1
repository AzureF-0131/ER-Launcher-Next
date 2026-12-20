param([Parameter(Mandatory=$true)][string]$LauncherPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$static = [Reflection.BindingFlags]'Static,NonPublic'
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$language = $assembly.GetType('ErrorReportLauncher.UiLanguage').GetField('_useChinese', $static)
$document = $assembly.GetType('ErrorReportLauncher.SourceDocument', $true)
$search = $assembly.GetType('ErrorReportLauncher.SourceSearch', $true)
$formType = $assembly.GetType('ErrorReportLauncher.MainForm', $true)
$pageType = $assembly.GetType('ErrorReportLauncher.LongSourcePage', $true)
$drop = $assembly.GetType('ErrorReportLauncher.ToolDrop', $true)
$projectType = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)

function Assert-SourceCase([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}
function Get-SourceControl($Parent, [string]$Name) {
    $controls = $Parent.Controls.Find($Name, $true)
    if ($controls.Length -ne 1) { throw "Missing or duplicate control $Name" }
    return ,$controls[0]
}
function Assert-SourceRejected([scriptblock]$Operation) {
    try { $null = & $Operation }
    catch {
        $cause = $_.Exception.GetBaseException()
        if ($cause -is [FormatException] -or $cause -is [IO.IOException] -or
            $cause -is [Text.DecoderFallbackException]) { return }
        throw
    }
    throw "Expected failure in $Operation"
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('LongSource-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($root)
$path = Join-Path $root 'source.cpp'
$copy = Join-Path $root 'copy.cpp'
$utf8 = [Text.UTF8Encoding]::new($false,$true)
$mixed = "// " + [char]0x4e2d + "`r`nint a;`nint b;`rreturn;"
try {
    foreach ($encoding in @($utf8,[Text.UTF8Encoding]::new($true,$true),[Text.Encoding]::Unicode,
        [Text.Encoding]::BigEndianUnicode,[Text.Encoding]::GetEncoding(54936))) {
        [IO.File]::WriteAllText($path,$mixed,$encoding)
        $loaded = $document::Load($path,($encoding.CodePage -eq 54936))
        Assert-SourceCase ($loaded.Content -ceq $mixed.Replace("`r`n","`n").Replace("`r","`n")) 'LF normalization'
        $null = $loaded.SaveAs($copy,$loaded.Content)
        Assert-SourceCase ([Convert]::ToBase64String([IO.File]::ReadAllBytes($copy)) -ceq
            [Convert]::ToBase64String([IO.File]::ReadAllBytes($path))) 'Byte-exact copy with original encoding'
        Assert-SourceRejected { $loaded.SaveAs($copy,'collision') }
        [IO.File]::Delete($copy)
        $updated = $loaded.Save($loaded.Content.Replace('int a;','short a;'))
        $expected = $mixed.Replace('int a;','short a;')
        Assert-SourceCase ([IO.File]::ReadAllText($path,$encoding) -ceq $expected) 'Mixed endings preserved after edit'
        $null = $updated.Save("// start`n" + $updated.Content)
        Assert-SourceCase ([IO.File]::ReadAllText($path,$encoding) -ceq ("// start`r`n" + $expected)) 'Inserted line keeps suffix endings'
        Assert-SourceRejected { $updated.Save('stale') }
        Assert-SourceCase ([IO.File]::ReadAllText($path,$encoding) -ceq ("// start`r`n" + $expected)) 'External changes survive'
    }
    [IO.File]::WriteAllBytes($path,[byte[]]@(0xfe,0x23,0x61))
    Assert-SourceRejected { $document::Load($path,$false) }
    [IO.File]::WriteAllBytes($path,[byte[]]@(0xff,0xfe,0,0,65,0,0,0))
    Assert-SourceRejected { $document::Load($path,$false) }
    Assert-SourceRejected { $document::Validate('x' * 524289) }
    Assert-SourceRejected { $document::Validate("a`0b") }
    Assert-SourceRejected { $document::Validate([string][char]0xd800) }
    Assert-SourceRejected { $document::Empty().SaveAs((Join-Path $root 'other.exe'),'no') }
    [IO.File]::WriteAllText($path,"before`rA`nend",$utf8)
    $loaded = $document::Load($path,$false)
    $updated = $loaded.Save("before`n`nend")
    Assert-SourceCase ($updated.Content -ceq "before`n`nend") 'Adjacent mixed terminators keep blank line'
    [IO.File]::Delete($path)
    Assert-SourceRejected { $updated.Save('missing') }
    Assert-SourceCase ([IO.Directory]::GetFiles($root).Length -eq 0) 'Missing file not re-created and no temporary files'
} finally {
    [IO.File]::Delete($path)
    [IO.File]::Delete($copy)
    [IO.Directory]::Delete($root)
}

$finder = [Activator]::CreateInstance($search,[object[]]@('a',$false,$true))
$text = "a aa A a_ bA a"
Assert-SourceCase ($finder.Find($text,0,1,$false) -eq 5) 'Whole word and case'
Assert-SourceCase ($finder.Find($text,0,1,$true) -eq 13) 'Wrap backwards'
Assert-SourceCase ($finder.Find($text,13,1,$false) -eq 0) 'Wrap forwards'
$counter = 0
Assert-SourceCase ($finder.ReplaceAll($text,'$1',[ref]$counter) -ceq '$1 aa $1 a_ bA $1' -and $counter -eq 3) 'Literal replacement'
$exact = [Activator]::CreateInstance($search,[object[]]@('A',$true,$false))
Assert-SourceCase ($exact.Find($text,0,0,$false) -eq 5) 'Case-sensitive search'
Assert-SourceRejected { $exact.ReplaceAll(('A' * 1000),('b' * 1024),[ref]$counter) }

$callback = [Action[object,string,object]]{param($project,$path,$draft)}
foreach ($zh in $true,$false) {
    $language.SetValue($null,$zh)
    $owner = [Activator]::CreateInstance($formType,$instance,$null,@($callback),$null)
    try {
        $mode = if ($zh) { 'CppFlow' } else { 'Sequential' }
        $null = $formType.GetMethod('ChooseProjectMode',$instance).Invoke($owner,
            @([Enum]::Parse($assembly.GetType('ErrorReportLauncher.ProjectMode'),$mode)))
        $flow = $formType.GetField('_flowPage',$instance).GetValue($owner)
        $code = "// title`n" + ("show(`"popup1`");`n" * 700)
        if ($zh) { $null = $flow.GetType().GetMethod('DisplayCode',$instance).Invoke($flow,@($code)) }
        $page = [Activator]::CreateInstance($pageType,[object[]]@($owner))
        try {
            $page.Size = [Drawing.Size]::new(760,430)
            $page.CreateControl()
            $page.PerformLayout()
            $project = Get-SourceControl $page 'project'
            $editor = Get-SourceControl $page 'source'
            $sample = Get-SourceControl $page 'sample'
            Assert-SourceCase ($page.ConfirmClose($page)) 'Initial editor is clean'
            Assert-SourceCase ($project.Enabled -eq $zh) 'Require C++ project to take a copy'
            Assert-SourceCase (($sample.Text -match '\p{IsCJKUnifiedIdeographs}') -eq $zh) 'Bilingual labels'
            if ($zh) {
                Assert-SourceCase ($editor.Text -ceq $code) 'Full project copy is opened automatically'
                Assert-SourceCase (!(Get-SourceControl $page 'apply').Enabled) 'Unchanged code cannot be applied'
                $project.PerformClick()
                Assert-SourceCase ($editor.Text -ceq $code) 'Full flow code without 4000 character preview limit'
            } else { $sample.PerformClick() }
            $before = $editor.Text
            Assert-SourceCase ($editor.TextLength -gt 4000 -and $editor.Height -gt 100 -and $editor.Width -gt 400) 'Narrow layout and large document'
            Assert-SourceCase ($pageType.GetField('_dirty',$instance).GetValue($page) -ne $zh) 'Only sample starts dirty'
            $gutter=Get-SourceControl $page 'lines'
            foreach ($factor in 1.25,1.50) {
                $gutter.Scale([Drawing.SizeF]::new([single]$factor,[single]$factor))
                $required=[Windows.Forms.TextRenderer]::MeasureText('000000 ',$gutter.Font).Width
                Assert-SourceCase ($gutter.Width -eq $required -and $required -gt 20) 'Line gutter scaled twice'
            }
            (Get-SourceControl $page 'line').Text = '201'
            (Get-SourceControl $page 'go').PerformClick()
            Assert-SourceCase ($editor.SelectionStart -eq $editor.GetFirstCharIndexFromLine(200)) 'Jump to line'
            (Get-SourceControl $page 'query').Text = 'show'
            (Get-SourceControl $page 'previous').PerformClick()
            Assert-SourceCase ($editor.SelectedText -ceq 'show') 'Previous occurrence'
            (Get-SourceControl $page 'replacement').Text = 'display'
            (Get-SourceControl $page 'replace').PerformClick()
            Assert-SourceCase ($editor.Text.Contains('display')) 'Replace one'
            (Get-SourceControl $page 'replaceAll').PerformClick()
            Assert-SourceCase ($editor.Text -ceq $before.Replace('show','display')) 'Replace all'
            (Get-SourceControl $page 'undo').PerformClick()
            Assert-SourceCase ($editor.Text.Contains('show') -and $editor.Text.Contains('display')) 'Undo grouped replacement'
            (Get-SourceControl $page 'undo').PerformClick()
            Assert-SourceCase ($editor.Text -ceq $before) 'Undo single replacement'
            (Get-SourceControl $page 'redo').PerformClick()
            Assert-SourceCase ($editor.Text.Contains('display')) 'Redo replacement'
            if ($zh) {
                Assert-SourceCase ($flow.GetType().GetField('_draft',$instance).GetValue($flow) -ceq $code) 'Never edit project in place'
            }
            $editor.Text = ('x' * 50000) + "`nz`n"
            (Get-SourceControl $page 'line').Text = '2'
            (Get-SourceControl $page 'go').PerformClick()
            Assert-SourceCase ($editor.LineCount -eq 3 -and $editor.SelectionStart -eq 50001) 'Logical lines survive RichEdit soft wraps'
            $large = ("hello!`n" * 65536)
            $editor.Text = $large
            Assert-SourceCase ($editor.Text -ceq $large) 'Large file'
            $editor.Select($large.Length,0)
            Assert-SourceRejected { $editor.ReplaceSelection('z' * 90000) }
            Assert-SourceCase ($editor.Text -ceq $large) 'Reject oversized insert without truncation'
            $bitmap = [Drawing.Bitmap]::new($page.Width,$page.Height)
            try { $page.DrawToBitmap($bitmap,$page.ClientRectangle) } finally { $bitmap.Dispose() }
            if ($zh) {
                $apply = $pageType.GetMethod('ApplyToProject',$instance)
                $draft = $flow.GetType().GetField('_draft',$instance)
                $template = $flow.GetType().GetField('_template',$instance).GetValue($flow)
                $linked = $flow.GetType().GetField('_externalSourcePath',$instance)
                $package = $flow.GetType().GetField('_savedPackage',$instance)
                $files = [Collections.Generic.Dictionary[string,string]]::new()
                $files.Add('test.h','// package')
                $null = [IO.Directory]::CreateDirectory($root)
                try {
                    [IO.File]::WriteAllText($path,$code,$utf8)
                    $linked.SetValue($flow,$path)
                    $package.SetValue($flow,$files)
                    $formType.GetField('_projectChanged',$instance).SetValue($owner,$false)
                    Assert-SourceCase (Get-SourceControl $page 'apply').Enabled 'Edits enable apply'
                    $null = $apply.Invoke($page,$null)
                    Assert-SourceCase ($draft.GetValue($flow) -ceq $large) 'Apply uses complete source'
                    Assert-SourceCase ($template.ReadOnly -and $template.Text.Length -eq 4000) 'Keep inline preview limit'
                    Assert-SourceCase ($formType.GetField('_projectChanged',$instance).GetValue($owner)) 'Project marked dirty'
                    Assert-SourceCase ($page.ConfirmClose($page)) 'Applied copy is clean'
                    Assert-SourceCase ($linked.GetValue($flow) -ceq $path -and [IO.File]::ReadAllText($path) -ceq $code) 'Imported source preserved'

                    $settings = [Activator]::CreateInstance($projectType)
                    $settings.Mode = 'CppFlow'
                    $flow.CaptureProject($settings,$true)
                    Assert-SourceCase ($settings.FlowPackage['test.h'] -ceq '// package') 'Package survives apply'
                    $settings.FlowPackage = $null
                    $saved = $settings.SaveNewFolder((Join-Path $root 'project.ermproj'))
                    $reloaded = $projectType::Load($saved)
                    Assert-SourceCase ($reloaded.FlowCode -ceq $large) 'Full source survives Save As and reopen'
                    $flow.UseSavedProject($reloaded)
                    $editor.Text = 'void RunFlow() {}'
                    [IO.File]::WriteAllText($reloaded.FlowSourcePath,'// edited externally',$utf8)
                    Assert-SourceRejected { $apply.Invoke($page,$null) }
                    Assert-SourceCase ($draft.GetValue($flow) -ceq $large) 'Conflicting changes leave draft intact'
                    Assert-SourceCase ([IO.File]::ReadAllText($reloaded.FlowSourcePath) -ceq '// edited externally') 'Disk changes survive'
                    [IO.File]::WriteAllText($reloaded.FlowSourcePath,$large,$utf8)
                    $null = $apply.Invoke($page,$null)
                    Assert-SourceCase (!$template.ReadOnly -and $template.Text -ceq $editor.Text) 'Short code restores inline editing'
                    Assert-SourceCase ($drop::TryOpen($page,[string[]]@($path))) 'Drop single file'
                    Assert-SourceCase ($editor.Text -ceq $code) 'Dropped file replaces the clean copy'
                    Assert-SourceCase (!$drop::TryOpen($page,[string[]]@($path,$path))) 'Reject multiple files'
                    Assert-SourceCase ($drop::TryOpen($page,[string[]]@($reloaded.FlowSourcePath))) 'Drop project source'
                    $editor.Text = '// uncommitted edits'
                    Assert-SourceCase (!(Get-SourceControl $page 'save').Visible) 'No direct write on linked source'
                    $null = $apply.Invoke($page,$null)
                    Assert-SourceCase ([IO.File]::ReadAllText($reloaded.FlowSourcePath) -ceq $large) 'Linked source untouched'
                    $huge = 'x' * 524289
                    $null = $flow.GetType().GetMethod('DisplayCode',$instance).Invoke($flow,@($huge))
                    $limited = [Activator]::CreateInstance($pageType,[object[]]@($owner))
                    try {
                        Assert-SourceCase (!(Get-SourceControl $limited 'apply').Enabled) 'Oversized project cannot be replaced with a preview'
                        Assert-SourceRejected { $apply.Invoke($limited,$null) }
                        Assert-SourceCase ($draft.GetValue($flow) -ceq $huge) 'Oversized project retained intact'
                    } finally { $limited.Dispose() }
                } finally {
                    [IO.File]::Delete($path)
                    $folder = Join-Path $root 'project'
                    if ([IO.Directory]::Exists($folder)) {
                        foreach ($name in 'flow.cpp','PopupFlow.h','project.ermproj') {
                            [IO.File]::Delete((Join-Path $folder $name))
                        }
                        [IO.Directory]::Delete($folder)
                    }
                    [IO.Directory]::Delete($root)
                }
            }
        } finally { $page.Dispose() }
    } finally { $owner.Dispose() }
}
Write-Output 'Long source editor, encodings, conflicts, search, undo, drag and drop, project apply and Save As passed.'
