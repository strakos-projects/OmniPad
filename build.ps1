$ErrorActionPreference = "Stop"

Write-Host "=== 1. Running OmniPad.Core tests ===" -ForegroundColor Cyan
dotnet run --project "$PSScriptRoot\tests\OmniPad.Tests\OmniPad.Tests.csproj" -c Release

Write-Host "`n=== 2. Publishing OmniPad (win-x64, framework-dependent single-file) ===" -ForegroundColor Cyan
$outDir = Join-Path $PSScriptRoot "publish\win-x64"
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

dotnet publish "$PSScriptRoot\src\OmniPad\OmniPad.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -o $outDir

$exe = Get-Item (Join-Path $outDir "OmniPad.exe")
Write-Host "`nDone! Output: $($exe.FullName) ($([Math]::Round($exe.Length / 1KB, 1)) KB)" -ForegroundColor Green
