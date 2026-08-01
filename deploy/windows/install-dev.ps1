# SoftForTorg — dev install helper (Windows)
$ErrorActionPreference = "Stop"
$Root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not (Test-Path (Join-Path $Root "SoftForTorg.sln"))) {
    $Root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
}

Write-Host "Root: $Root" -ForegroundColor Cyan

Push-Location $Root
try {
    Write-Host "Restoring .NET..." -ForegroundColor Yellow
    dotnet restore

    Write-Host "Building solution..." -ForegroundColor Yellow
    dotnet build --no-restore

    Write-Host "Installing web deps..." -ForegroundColor Yellow
    Push-Location (Join-Path $Root "web")
    npm install
    Pop-Location

    Write-Host ""
    Write-Host "Готово. Запуск у двох терміналах:" -ForegroundColor Green
    Write-Host "  1) cd server; dotnet run"
    Write-Host "  2) cd web; npm run dev"
    Write-Host "UI:  http://127.0.0.1:5173"
    Write-Host "API: http://127.0.0.1:5080"
    Write-Host "Login: admin / admin"
}
finally {
    Pop-Location
}
