param(
    [string]$Bin = 'C:\Program Files\PostgreSQL\17\bin',
    [switch]$WithOllama,
    [string]$Backup,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug'
)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("sd-test-" + [guid]::NewGuid().ToString('N'))
$started = $false
$oldOllama = $env:SD_TEST_OLLAMA
if ($WithOllama) { $env:SD_TEST_OLLAMA = '1' }
$pw = [IO.Path]::GetTempFileName()
$oldPassword = $env:SD_TEST_PASSWORD
$oldBin = $env:SD_TEST_PG_BIN
$oldBackup = $env:SD_TEST_ARCHIVE
try {
    $env:SD_TEST_PG_BIN = (Resolve-Path -LiteralPath $Bin).Path
    $env:SD_TEST_ARCHIVE = if ($Backup) { (Resolve-Path -LiteralPath $Backup).Path } else { $null }
    $env:SD_TEST_PASSWORD = [guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText($pw, $env:SD_TEST_PASSWORD)
    & "$Bin\initdb.exe" -D $root -U sdtest -A scram-sha-256 --pwfile=$pw --locale=C -E UTF8 | Out-Null
    if ($LASTEXITCODE) { throw 'initdb failed' }
    $port = Get-Random -Minimum 20000 -Maximum 49000
    & "$Bin\pg_ctl.exe" -D $root -l "$root\test.log" -o "-h 127.0.0.1 -p $port" -w start
    if ($LASTEXITCODE) { throw 'PostgreSQL startup failed' }
    $started = $true
    dotnet run --project $PSScriptRoot --configuration $Configuration --no-restore -- $port
    if ($LASTEXITCODE) { throw 'Integration tests failed' }
}
finally {
    $env:SD_TEST_PG_BIN = $oldBin
    $env:SD_TEST_ARCHIVE = $oldBackup
    $env:SD_TEST_OLLAMA = $oldOllama
    Remove-Item -LiteralPath $pw -Force
    $env:SD_TEST_PASSWORD = $oldPassword
    if ($started) {
        & "$Bin\pg_ctl.exe" -D $root -m fast -w stop
        if ($LASTEXITCODE) { throw 'Test cluster did not stop' }
    }
    if ((Test-Path -LiteralPath $root) -and !(Test-Path "$root\postmaster.pid")) {
        $resolved = (Resolve-Path -LiteralPath $root).Path
        if ($resolved -eq $root -and (Split-Path $resolved -Leaf) -match '^sd-test-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
