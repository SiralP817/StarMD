$ErrorActionPreference="Stop"
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $scratch=Join-Path (Get-Location) ('test-run\'+[guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $scratch -Force | Out-Null
    $csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /utf8output /codepage:65001 /platform:x64 /target:exe "/out:$scratch\test.exe" /r:System.Web.Extensions.dll native\Vault.cs native\Exchange.cs native\SyncFolders.cs tests\VaultTest.cs
    if($LASTEXITCODE){throw 'compile failed'}
    & "$scratch\test.exe" "$scratch\data"
    if($LASTEXITCODE){throw 'test failed'}
    node --test tests/core.test.mjs
    if($LASTEXITCODE){throw 'test failed'}
} finally {Pop-Location}

