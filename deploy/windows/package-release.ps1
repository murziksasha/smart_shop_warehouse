# SoftForTorg v2.0 — build release package (wave 12)
# Output: dist/SoftForTorg-v2.0-win-x64/
param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
if (-not $OutDir) {
    $OutDir = Join-Path $Root "dist\SoftForTorg-v2.0-win-x64"
}

Write-Host "Packaging SoftForTorg 2.0 -> $OutDir" -ForegroundColor Cyan

# Web
Push-Location (Join-Path $Root "web")
npm run build
Pop-Location
Remove-Item -Recurse -Force (Join-Path $Root "server\wwwroot") -ErrorAction SilentlyContinue
Copy-Item -Recurse (Join-Path $Root "web\dist") (Join-Path $Root "server\wwwroot")

Remove-Item -Recurse -Force $OutDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Join-Path $OutDir "server") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $OutDir "agent") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $OutDir "deploy") | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $OutDir "docs") | Out-Null

dotnet publish (Join-Path $Root "server\SoftForTorg.Server.csproj") -c Release -o (Join-Path $OutDir "server") --nologo
dotnet publish (Join-Path $Root "agent\SoftForTorg.Agent.csproj") -c Release -o (Join-Path $OutDir "agent") --nologo

Copy-Item -Recurse (Join-Path $Root "deploy\windows\*") (Join-Path $OutDir "deploy") -ErrorAction SilentlyContinue
Copy-Item (Join-Path $Root "docs\user-guide-ua.md") (Join-Path $OutDir "docs") -ErrorAction SilentlyContinue
Copy-Item (Join-Path $Root "docs\parity-checklist.md") (Join-Path $OutDir "docs") -ErrorAction SilentlyContinue
Copy-Item (Join-Path $Root "README.md") $OutDir -ErrorAction SilentlyContinue
Copy-Item (Join-Path $Root "docker-compose.yml") $OutDir -ErrorAction SilentlyContinue

@"
SoftForTorg 2.0 (waves 0-12)
============================
1) Dev:  .\deploy\start-all.ps1  (from this package: run server+agent exes)
2) API:  server\SoftForTorg.Server.exe
3) Agent: agent\SoftForTorg.Agent.exe
4) Services (Admin): .\deploy\install-services.ps1
5) Login: admin / admin

Data: %ProgramData%\SoftForTorg\
"@ | Set-Content -Path (Join-Path $OutDir "README-RELEASE.txt") -Encoding UTF8

Write-Host "OK: $OutDir" -ForegroundColor Green
