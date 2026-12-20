param([Parameter(Mandatory = $true)][string]$LauncherPath)
# This suite never starts a player or changes any device or mixer setting.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$private = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,NonPublic'
$pcm = $asm.GetType('ErrorReportLauncher.PcmWave', $true)
$sequence = $asm.GetType('ErrorReportLauncher.Chime', $true)
$note = $asm.GetType('ErrorReportLauncher.ChimeNote', $true)
$player = $asm.GetType('ErrorReportLauncher.AudioToolPage', $true).GetField('_player', $private)
$factory = $asm.GetType('ErrorReportLauncher.AudioTools', $true).GetMethod('Create')
$language = $asm.GetType('ErrorReportLauncher.UiLanguage', $true).GetField('_useChinese', $static)
$root = [IO.Path]::GetTempPath()
$temp = Join-Path $root ('erm-audio-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($temp)

function Check-Audio([bool]$Success, [string]$Message) {
    if (!$Success) { throw $Message }
}
function Require-Rejection([scriptblock]$Code, [string]$Label) {
    $rejected = $false
    try { $null = & $Code } catch { $rejected = $true }
    if (!$rejected) { throw "Unexpectedly accepted $Label" }
}
function Field($Target, [string]$Name) {
    ,$Target.GetType().GetField($Name, $private).GetValue($Target)
}
function Move-Pointer($Plot, [string]$Method, [string]$Button, [int]$X) {
    $ev = [Windows.Forms.MouseEventArgs]::new($Button, 1, $X, ($Plot.Height / 2), 0)
    $null = $Plot.GetType().GetMethod($Method, $private).Invoke($Plot, @($ev))
}
function New-Fixture([int]$Bits, [int]$Channels=1, [int]$Rate=8000, [int]$Codec=1) {
    $mem = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($mem, [Text.Encoding]::ASCII, $true)
    try {
        $stride = [int]($Bits / 8)
        $align = $Channels * $stride
        $length = 3 * $align
        $padded = $length + ($length % 2)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write([int](46 + $padded))
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEJUNK'))
        $writer.Write([int]1)
        $writer.Write([byte[]]@(7, 0))
        $writer.Write([Text.Encoding]::ASCII.GetBytes('fmt '))
        $writer.Write([int]16)
        $writer.Write([int16]$Codec)
        $writer.Write([int16]$Channels)
        $writer.Write([int]$Rate)
        $writer.Write([int]($Rate * $align))
        $writer.Write([int16]$align)
        $writer.Write([int16]$Bits)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write([int]$length)
        foreach ($sample in @(-32768, 0, 32767)) {
            for ($channel = 0; $channel -lt $Channels; $channel++) {
                if ($Bits -eq 8) {
                    $writer.Write([byte](128 + ($sample -shr 8)))
                } else {
                    for ($n = 2; $n -lt $stride; $n++) { $writer.Write([byte]255) }
                    $writer.Write([int16]$sample)
                }
            }
        }
        if ($length % 2) { $writer.Write([byte]0) }
        $writer.Flush()
        ,$mem
    } finally { $writer.Dispose() }
}
function Check-Layout($Page) {
    $Page.CreateControl()
    $Page.PerformLayout()
    $plot = Field $Page 'Plot'
    Check-Audio ($plot.Height -gt 120 -and $plot.Width -gt 300) 'Unusable waveform view'
    $view = [Drawing.Bitmap]::new($Page.Width, $Page.Height)
    try { $Page.DrawToBitmap($view, $Page.ClientRectangle) } finally { $view.Dispose() }
    Check-Audio (!$player.GetValue($Page) -and !(Field $Page 'Stop').Enabled) 'Unexpected audio initialization'
}

try {
    foreach ($bits in 8,16,24,32) {
        $src = New-Fixture $bits
        try { $wave = $pcm::Read($src) } finally { $src.Dispose() }
        $last = if ($bits -eq 8) { 32512 } else { 32767 }
        Check-Audio ($wave.SourceBits -eq $bits -and ($wave.Samples -join ',') -eq "-32768,0,$last") "Bad PCM $bits"
    }
    foreach ($bad in (New-Fixture 16 3), (New-Fixture 16 1 7999), (New-Fixture 16 2 96001), (New-Fixture 32 2 44100 3)) {
        try { Require-Rejection { $pcm::Read($bad) } 'unsupported WAV format' } finally { $bad.Dispose() }
    }
    $src = New-Fixture 16 2
    try {
        $src.SetLength($src.Length - 1)
        Require-Rejection { $pcm::Read($src) } 'truncated data'
    } finally { $src.Dispose() }
    $src = New-Fixture 16 2
    try {
        $src.Position = 42
        $src.WriteByte(8)
        Require-Rejection { $pcm::Read($src) } 'invalid block alignment'
    } finally { $src.Dispose() }
    $stereo = [Activator]::CreateInstance($pcm, @(8000, 2, [int16[]]@(100, 200, 18000, 24000, -21000, -9000, -600, 100), 16))
    $edited = $stereo.Edit(1, 4, 1, 0, 0, $true, $true)
    Check-Audio (($edited.Samples -join ',') -eq '-250,-15000,21000' -and $edited.Channels -eq 1) 'Mono reverse/trim failed'
    $buffer = [IO.MemoryStream]::new()
    try {
        $edited.WritePreview($buffer)
        $quiet = $pcm::Read($buffer)
        Check-Audio (($quiet.Samples -join ',') -eq '-50,-3000,4200') 'Wrong preview attenuation'
        Check-Audio (($edited.Samples -join ',') -eq '-250,-15000,21000') 'Preview modified export data'
    } finally { $buffer.Dispose() }
    $loud = $stereo.Edit(0, 4, 2, 0, 0, $false, $false)
    Check-Audio ($loud.Clipped -eq 3 -and $loud.Samples[2] -eq 32767 -and $loud.Samples[4] -eq -32768) 'Gain/clipping failed'
    $fade = [Activator]::CreateInstance($pcm, @(8000, 1, [int16[]](@(700) * 16), 16)).Edit(0, 16, 1, 1, 1, $false, $false)
    Check-Audio (($fade.Samples -join ',') -eq '0,100,200,300,400,500,600,700,700,600,500,400,300,200,100,0') 'Fade envelope failed'
    Require-Rejection { $stereo.Edit(3, 3, 1, 0, 0, $false, $false) } 'empty selection'
    Require-Rejection { $stereo.Edit(0, 5, 1, 0, 0, $false, $false) } 'out of bounds'
    Require-Rejection { $stereo.Edit(0, 2, [double]::NaN, 0, 0, $false, $false) } 'NaN gain'
    Require-Rejection { [Activator]::CreateInstance($pcm, @(8000, 1, [int16[]]::new(960001), 16)) } 'duration over 120 s'
    $wav = Join-Path $temp 'trim.wav'
    $save = [Action[IO.Stream]]{ param($stream) $edited.Write($stream) }
    $pcm::SaveNew($wav, $save)
    Require-Rejection { $pcm::SaveNew($wav, $save) } 'overwriting a WAV'
    $copy = $pcm::Load($wav)
    Check-Audio ($copy.Frames -eq 3 -and $copy.SourceBits -eq 16 -and $copy.Rate -eq 8000 -and
        ($copy.Samples -join ',') -ceq ($edited.Samples -join ',')) 'WAV file round trip failed'

    Check-Audio ($note::Frequency(69) -eq 440 -and $note::Name(60) -eq 'C4') 'Incorrect note convention'
    foreach ($id in 0..3) {
        $song = $sequence::Preset($id)
        $sound = $song.Render()
        $peak = ($sound.Samples | Measure-Object -Maximum).Maximum
        Check-Audio ($peak -gt 600 -and $peak -lt 6500 -and $sound.Channels -eq 1 -and
            $sound.Rate -eq 44100 -and $sound.Samples[0] -eq 0 -and $sound.Samples[-1] -eq 0) 'Invalid preset output'
    }
    $song = $sequence::Preset(1)
    $song.Bpm = 120
    $song.Gate = 50
    $sound = $song.Render()
    Check-Audio ($sound.Frames -eq 55125) 'Timing error'
    $gap = $sound.Samples[5513..16536] | Where-Object { $_ -ne 0 } | Select-Object -First 1
    Check-Audio ($null -eq $gap) 'Gate or rest contains sound'
    $path = Join-Path $temp 'music.ermchime'
    [IO.File]::WriteAllBytes($path, $song.Encode())
    $again = $sequence::Load($path)
    [IO.File]::WriteAllText($path, [IO.File]::ReadAllText($path), [Text.UTF8Encoding]::new($true))
    Check-Audio ([Convert]::ToBase64String($sequence::Load($path).Encode()) -ceq [Convert]::ToBase64String($song.Encode())) 'BOM sequence lost notes'
    $drop = $asm.GetType('ErrorReportLauncher.ToolDrop', $true)
    $guard = $asm.GetType('ErrorReportLauncher.IToolCloseGuard', $true)
    $wrongType = Join-Path $temp 'wrong.txt'
    [IO.File]::Copy($path, $wrongType)
    Require-Rejection { $sequence::Load($wrongType) } 'sequence with unrelated extension'
    [IO.File]::Copy($wav, $wrongType, $true)
    Require-Rejection { $pcm::Load($wrongType) } 'WAV with unrelated extension'
    foreach ($source in $path,$wav) {
        $target = if ($source -eq $path) { 'chime' } else { 'wave' }
        $page = $factory.Invoke($null, @($target))
        try {
            Check-Audio ($drop::Accepts($page) -and $drop::TryOpen($page, [string[]]@($source))) 'File drop route missing'
            Check-Audio ((Field $page 'Plot').Wave.Frames -gt 0 -and !$player.GetValue($page)) 'Drop failed or started playing'
            Check-Audio ($guard.IsInstanceOfType($page) -and $page.ConfirmClose($page)) 'Unmodified document is not clean'
            [IO.File]::Open($source, 'Open', 'ReadWrite', 'None').Dispose()
            # Exercise the hide path with only the preview buffer and timer, never a player.
            $page.CreateControl()
            $audioBase = $asm.GetType('ErrorReportLauncher.AudioToolPage', $true)
            $timer = $audioBase.GetField('_timer', $private).GetValue($page)
            $preview = [IO.MemoryStream]::new()
            $audioBase.GetField('_preview', $private).SetValue($page, $preview)
            $timer.Start()
            $page.Hide()
            Check-Audio (!$timer.Enabled -and !$preview.CanRead -and !$player.GetValue($page)) 'Hidden page kept its audio preview'
        } finally { $page.Dispose() }
    }
    Check-Audio ([Convert]::ToBase64String($again.Encode()) -ceq [Convert]::ToBase64String($song.Encode())) 'Sequence round trip failed'
    $again.Notes[0].Pitch = 97
    Require-Rejection { $again.Render() } 'bad pitch'
    [IO.File]::WriteAllText($path, '{"Version":1,"Volume":50,"Bpm":90,"Gate":80,"Notes":[null]}')
    Require-Rejection { $sequence::Load($path) } 'null note'
    $long = $song.Copy()
    $long.Bpm = 40
    foreach ($item in $long.Notes) { $item.Ticks = 16 }
    Check-Audio ($long.Render().Seconds -eq 24) '24 s boundary'
    $long.Notes.Add($long.Notes[0].Copy())
    Require-Rejection { $long.Render() } 'too long'
    while ($long.Notes.Count -lt 65) { $long.Notes.Add($long.Notes[0].Copy()) }
    Require-Rejection { $long.Encode() } 'too many notes'

    $font = [Drawing.Font]::new('Microsoft YaHei UI', 9)
    try {
        foreach ($chinese in $false, $true) {
            $language.SetValue($null, $chinese)
            foreach ($id in 'wave', 'chime') {
                $page = $factory.Invoke($null, @($id))
                try {
                    $page.Font = $font
                    $page.Size = [Drawing.Size]::new(760, 430)
                    Check-Layout $page
                    $plot = Field $page 'Plot'
                    if ($id -eq 'wave') {
                        Check-Audio (!(Field $page 'Export').Enabled) 'Empty wave export enabled'
                        $page.SetWave($sound, 'sample')
                        $changed = $page.GetType().GetProperty('Changed', $private)
                        Check-Audio (!$changed.GetValue($page)) 'Unmodified clip is dirty'
                        (Field $page '_gain').Value = 75
                        Check-Audio ($changed.GetValue($page)) 'Effect change not registered'
                        (Field $page '_gain').Value = 100
                        Check-Audio (!$changed.GetValue($page)) 'Original settings not recognized'
                        Move-Pointer $plot 'OnMouseDown' 'Left' 120
                        Move-Pointer $plot 'OnMouseMove' 'Left' 290
                        Move-Pointer $plot 'OnMouseUp' 'Left' 380
                        Check-Audio ($plot.Start -gt 0 -and $plot.End -lt $sound.Frames) 'Drag selection failed'
                        $plot.ZoomToSelection()
                        Check-Audio ($plot.First -eq $plot.Start -and $plot.Window -eq ($plot.End - $plot.Start)) 'Zoom to selection'
                        Move-Pointer $plot 'OnMouseDown' 'Right' 400
                        Move-Pointer $plot 'OnMouseUp' 'Right' 250
                        Check-Audio ($plot.First -gt $plot.Start) 'Right drag panning'
                        $plot.Zoom(2, 0.5)
                        $plot.Fit()
                        Check-Audio ($plot.First -eq 0 -and $plot.Window -eq $sound.Frames) 'Zoom reset'
                        (Field $page '_in').Value = 0.10
                        (Field $page '_out').Value = 0.20
                        $sample = $page.GetType().GetMethod('Prepare', $private).Invoke($page, @())
                        Check-Audio ($sample.Frames -eq 4410) 'Numeric selection or export preparation'
                        Check-Audio ($changed.GetValue($page)) 'Selection change not registered'
                        $page.GetType().GetMethod('OnExported', $private).Invoke($page, @())
                        Check-Audio (!$changed.GetValue($page) -and $page.ConfirmClose($page)) 'Clip stays dirty after export'
                    } else {
                        $notes = Field $page '_notes'
                        $notes.SelectedIndex = 1
                        Check-Audio ($plot.Start -gt 0 -and $plot.End -lt $plot.Wave.Frames) 'Note highlight'
                        (Field $page '_copy').PerformClick()
                        Check-Audio ($notes.Items.Count -eq 4 -and $notes.SelectedIndex -eq 2) 'Duplicate failed'
                        (Field $page '_pitch').SelectedIndex = 0
                        Check-Audio ($notes.Items[2].Pitch -eq -1 -and !(Field $page '_level').Enabled) 'Rest controls'
                        (Field $page '_undoButton').PerformClick()
                        Check-Audio ($notes.Items[2].Pitch -eq 74) 'Undo failed'
                        (Field $page '_redoButton').PerformClick()
                        (Field $page '_raise').PerformClick()
                        Check-Audio ($notes.Items[1].Pitch -eq 75 -and $notes.Items[2].Pitch -eq -1) 'Transpose changed rest'
                    }
                    Check-Layout $page
                } finally { $page.Dispose() }
            }
        }
    } finally { $font.Dispose() }
    'PASS: PCM 8/16/24/32, WAV round trip, effects, chime synthesis, file limits, waveform interaction, Chinese/English layouts, no playback.'
} finally {
    foreach ($name in 'trim.wav','music.ermchime','wrong.txt') { [IO.File]::Delete((Join-Path $temp $name)) }
    [IO.Directory]::Delete($temp)
}
