param(
    [Parameter(Mandatory = $true)]
    [string]$LauncherPath
)

$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $LauncherPath).Path)
$pageType = $assembly.GetType('ErrorReportLauncher.OneTimeBrowserPage', $true)

function Get-PageResponse([Uri]$Address, [string]$Method = 'GET') {
    $request = [Net.HttpWebRequest][Net.WebRequest]::Create($Address)
    $request.Method = $Method
    $request.Proxy = $null
    $request.KeepAlive = $false
    $request.Timeout = 2000
    try {
        $response = $request.GetResponse()
    } catch [Net.WebException] {
        $response = $_.Exception.Response
        if ($null -eq $response) {
            return @{ Status = 0 }
        }
    }
    try {
        $reader = [IO.StreamReader]::new($response.GetResponseStream(), [Text.Encoding]::UTF8)
        try {
            @{
                Status = [int]$response.StatusCode
                CacheControl = $response.Headers['Cache-Control']
                Body = $reader.ReadToEnd()
            }
        } finally { $reader.Dispose() }
    } finally { $response.Dispose() }
}

$html = '<!doctype html><title>One-time page</title>'
$bytes = [Text.Encoding]::UTF8.GetBytes($html)
$page = [Activator]::CreateInstance($pageType, [object[]]@($bytes, [TimeSpan]::FromSeconds(10)))
try {
    $address = $page.Address
    if (-not $address.IsLoopback) { throw 'The page is exposed beyond the local computer.' }
    $wrong = [Uri]::new($address, '/wrong-path')
    if ((Get-PageResponse $wrong).Status -ne 404 -or (Get-PageResponse $address 'HEAD').Status -ne 404) {
        throw 'An unexpected request was accepted.'
    }
    $first = Get-PageResponse $address
    if ($first.Status -ne 200 -or $first.Body -cne $html -or $first.CacheControl -ne 'no-store') {
        throw 'The first page load failed or was cacheable.'
    }
    if ((Get-PageResponse $address).Status -ne 0) {
        throw 'The same address remained reachable after serving the page.'
    }
} finally { $page.Dispose() }

$expired = [Activator]::CreateInstance($pageType, [object[]]@(
    [Text.Encoding]::UTF8.GetBytes($html), [TimeSpan]::FromMilliseconds(350)))
try {
    Start-Sleep -Milliseconds 900
    if ((Get-PageResponse $expired.Address).Status -ne 0) {
        throw 'The unused page stayed reachable after expiring.'
    }
} finally { $expired.Dispose() }

Write-Output 'Verified loopback-only loading, no browser caching, single use, and expiration.'
