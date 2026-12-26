param(
    [Parameter(Mandatory = $true)] [string]$LauncherPath,
    [switch]$Published
)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $LauncherPath).Path
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$library = $assembly.GetType('ErrorReportLauncher.NativePopupLibrary', $true)
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$resources = $assembly.GetManifestResourceNames() | ForEach-Object { $_.Replace('\','/') }
$expected = @('CppFlow/LICENSE', 'CppFlow/pch.h', 'CppFlow/framework.h')
$expected += Get-ChildItem -LiteralPath "$root\Templates\CppFlow" -File | ForEach-Object { "CppFlow/$($_.Name)" }
$expected += Get-ChildItem -LiteralPath "$root\native\src" -File -Recurse -Filter '*.cpp' |
    Where-Object { $_.Name -ne 'dllmain.cpp' } | ForEach-Object { "CppFlow/native/$($_.Name)" }
$expected += Get-ChildItem -LiteralPath "$root\native\include" -File -Recurse -Filter '*.h' |
    ForEach-Object { "CppFlow/" + $_.FullName.Substring("$root\native\".Length).Replace('\','/') }
$actual = @($resources | Where-Object { $_.StartsWith('CppFlow/') })
$diff = Compare-Object -ReferenceObject $expected -DifferenceObject $actual -CaseSensitive
if ($diff) { throw "Incorrect C++ package paths: $($diff.InputObject -join ', ')" }

foreach ($icon in 'Launcher.ico', 'Project.ico') {
    $stream = $assembly.GetManifestResourceStream("ErrorReportLauncher.Assets.$icon")
    if ($null -eq $stream) { throw "Missing embedded $icon" }
    try {
        if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath "$root\Assets\$icon").Hash) {
            throw "Embedded $icon differs from Assets\$icon"
        }
    } finally {
        $stream.Dispose()
    }
}

if ($Published) {
    $folder = Split-Path -LiteralPath $exe
    foreach ($file in 'LICENSE', 'README.txt', 'docs\guide.md', 'docs\audio.md', 'examples\ThreeVotes\PopupFlow.h') {
        if (-not (Test-Path -LiteralPath "$folder\$file" -PathType Leaf)) { throw "Missing $file" }
    }
    if (-not $library::IsX64("$folder\ErrorReportMain.dll")) { throw 'Missing or invalid x64 playback DLL.' }
    $project = $assembly.GetType('ErrorReportLauncher.LauncherProject', $true)
    $sequential = $project::Load("$folder\examples\Sequential\Sequential.ermproj")
    $cpp = $project::Load("$folder\examples\ThreeVotes\ThreeVotes.ermproj")
    if ($sequential.Mode -ne 'Sequential' -or $sequential.Popups.Count -eq 0) { throw 'Invalid sequential example.' }
    if ($cpp.Mode -ne 'CppFlow' -or -not $cpp.FlowCode) { throw 'Invalid C++ example.' }
    Write-Output 'Portable package contents and both example projects passed.'
}

# Exercise the installed and local developer layouts without loading any DLLs.
$fixture = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$base = Join-Path $fixture 'bin\Release\net48'
$name = 'ErrorReportMain.dll'
$local = Join-Path $base $name
$release = Join-Path $fixture "native\bin\x64\Release\$name"
$debug = Join-Path $fixture "native\bin\x64\Debug\$name"
$marker = Join-Path $fixture 'ERLauncherNext.csproj'
$null = New-Item -Path $fixture -ItemType Directory
try {
    $null = [IO.Directory]::CreateDirectory($base)
    foreach ($candidate in $debug, $release) {
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($candidate))
        [IO.File]::WriteAllText($candidate, '')
    }
    if ($null -ne $library::Find($base)) { throw 'Unrelated ancestor was treated as a checkout.' }
    [IO.File]::WriteAllText($marker, '')
    if ($library::Find($base) -ne $release) { throw 'Missing native Release fallback.' }
    [IO.File]::Delete($release)
    if ($library::Find($base) -ne $debug) { throw 'Missing native Debug fallback.' }
    [IO.File]::WriteAllText($local, '')
    if ($library::Find($base) -ne $local) { throw 'The DLL beside the launcher must win.' }
    if ($library::IsX64($local)) { throw 'An empty DLL must be rejected.' }
} finally {
    if ((Resolve-Path -LiteralPath $fixture).Path -eq $fixture -and
        (Split-Path -Leaf $fixture) -match '^[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
Write-Output 'Embedded icons, C++ paths and native library discovery passed.'
