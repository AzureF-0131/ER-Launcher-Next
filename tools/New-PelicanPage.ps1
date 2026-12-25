param(
    [Parameter(Mandatory = $true)]
    [string]$HtmlPath,
    [Parameter(Mandatory = $true)]
    [ValidateCount(5, 5)]
    [ValidatePattern('^[a-zA-Z]+$')]
    [string[]]$Actions,
    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

# Repack the About puzzle using five language-independent control names.
# Keep the input page and the chosen sequence outside the repository.
$ErrorActionPreference = 'Stop'
$html = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $HtmlPath).Path)
$salt = [byte[]]::new(16)
$random = [Security.Cryptography.RandomNumberGenerator]::Create()
try { $random.GetBytes($salt) } finally { $random.Dispose() }

$keys = [Security.Cryptography.Rfc2898DeriveBytes]::new(
    ($Actions -join "`n"), $salt, 25000, [Security.Cryptography.HashAlgorithmName]::SHA256)
$aes = [Security.Cryptography.Aes]::Create()
try {
    $aes.Mode = [Security.Cryptography.CipherMode]::CBC
    $aes.Padding = [Security.Cryptography.PaddingMode]::PKCS7
    $aes.Key = $keys.GetBytes(32)
    $aes.GenerateIV()
    $encryptor = $aes.CreateEncryptor()
    try { $cipher = $encryptor.TransformFinalBlock($html, 0, $html.Length) }
    finally { $encryptor.Dispose() }
    [byte[]]$body = $salt + $aes.IV + $cipher
    $mac = [Security.Cryptography.HMACSHA256]::new($keys.GetBytes(32))
    try { [byte[]]$bundle = $body + $mac.ComputeHash($body) }
    finally { $mac.Dispose() }
    [IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath), $bundle)
} finally {
    $aes.Dispose()
    $keys.Dispose()
}
