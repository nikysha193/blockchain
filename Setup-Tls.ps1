param([switch]$Rotate)
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:LOCALAPPDATA 'SecureDocuments'
$path = Join-Path $folder 'tls.sha256'
if ((Test-Path -LiteralPath $path) -and !$Rotate) { throw 'Pin already exists. Use -Rotate with both processes stopped.' }
[IO.Directory]::CreateDirectory($folder) | Out-Null
$cert = New-SelfSignedCertificate -Type SSLServerAuthentication -DnsName localhost -FriendlyName 'Secure Documents TCP' -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(1)
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $pin = [BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-', '')
    [IO.File]::WriteAllText($path, $pin)
} finally { $sha.Dispose() }
Write-Output 'Local TCP certificate and SHA-256 pin installed. Restart Server and ClientCSharp.'
