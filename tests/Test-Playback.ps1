param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$private = [Reflection.BindingFlags]'Static,NonPublic'
$readIcon = $assembly.GetType('ErrorReportLauncher.IconFile', $true).GetMethod('TryReadIcon', $private)
$play = $assembly.GetType('ErrorReportLauncher.PlayerRunner', $true).GetMethod('PlayPopup', $private)
$popupType = $assembly.GetType('ErrorReportLauncher.PopupDefinition', $true)
$functionType = $assembly.GetType('ErrorReportLauncher.ReportFunction', $true)

function Test-PopupResult([string]$Kind, [int]$Result, [bool]$Fails, [bool]$Infinite = $false) {
    $popup = [Activator]::CreateInstance($popupType)
    $popup.Function = [Enum]::Parse($functionType, $Kind)
    $popup.RepeatCount = 2
    $popup.Infinite = $Infinite
    $calls = [System.Collections.Generic.List[int]]::new()
    $show = [Func[int]] {
        $calls.Add($Result)
        if ($calls.Count -gt 2) { throw 'Playback did not stop.' }
        return $Result
    }
    $log = $null
    if (-not $Infinite) { $log = $temp }
    [IO.File]::WriteAllText($temp, '')
    $failure = $play.Invoke($null, [object[]]@($popup, 1, 1, $log, $show))
    $text = [IO.File]::ReadAllText($temp)
    if ($Fails) {
        if (-not $failure -or $calls.Count -ne 1) { throw "$Kind continued after failure $Result." }
        if (-not $Infinite -and (-not $text.Contains("Error: $failure") -or $text.Contains('User Choice:'))) {
            throw "$Kind incorrectly logged failure $Result."
        }
    } elseif ($failure -or $calls.Count -ne 2 -or -not $text.Contains("User Choice: $Result") -or $text.Contains('Error:')) {
        throw "$Kind incorrectly handled valid result $Result."
    }
}

$temp = [IO.Path]::GetTempFileName()
try {
    foreach ($size in @(0, 32, (2MB + 1))) {
        [IO.File]::WriteAllBytes($temp, [byte[]]::new($size))
        if ($null -ne $readIcon.Invoke($null, @($temp))) { throw "Invalid icon accepted ($size bytes)." }
    }
    $icon = (Resolve-Path -LiteralPath "$PSScriptRoot\..\Assets\Launcher.ico").Path
    if ($readIcon.Invoke($null, @($icon)) -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($icon))) {
        throw 'A valid icon did not load intact.'
    }

    Test-PopupResult Custom 0 $false
    Test-PopupResult Custom -1 $false
    Test-PopupResult Custom -2 $true
    Test-PopupResult Custom -2 $true $true
    Test-PopupResult CustomMessageBox -2 $true
    foreach ($kind in @('DllMissing', 'ExeError', 'MemoryError', 'CustomMessageBox')) {
        Test-PopupResult $kind 0 $true
        Test-PopupResult $kind 0 $true $true
        Test-PopupResult $kind 1 $false
    }
} finally {
    [IO.File]::Delete($temp)
}

Write-Output 'Icon validation and popup success, dismissal, failure, logging and infinite playback checks passed.'
