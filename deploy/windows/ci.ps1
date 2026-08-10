# SoftForTorg local CI (wave 38)
# Usage: .\deploy\windows\ci.ps1
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Set-Location $root
Write-Host "== SoftForTorg CI ==" -ForegroundColor Cyan
Write-Host "Root: $root"

Write-Host "`n[1/4] dotnet test" -ForegroundColor Yellow
dotnet test SoftForTorg.sln -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }

Write-Host "`n[2/5] web unit" -ForegroundColor Yellow
Push-Location web
npm.cmd run test:unit
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "web unit failed" }

Write-Host "`n[3/5] web lint" -ForegroundColor Yellow
npm.cmd run lint
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "lint failed" }

Write-Host "`n[4/5] web build" -ForegroundColor Yellow
npm.cmd run build
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "build failed" }
Pop-Location

Write-Host "`n[5/5] optional e2e (set SFT_RUN_E2E=1)" -ForegroundColor Yellow
if ($env:SFT_RUN_E2E -eq "1") {
  Push-Location web
  npx.cmd playwright test e2e/ux-wave34-38.spec.mjs --reporter=line
  if ($LASTEXITCODE -ne 0) { Pop-Location; throw "e2e failed" }
  Pop-Location
} else {
  Write-Host "Skip e2e (server must be running for SFT_RUN_E2E=1)"
}

Write-Host "`nCI OK" -ForegroundColor Green
