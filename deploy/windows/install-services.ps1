# SoftForTorg wave 9 — install API + Agent as Windows Services (requires Admin)
# Usage (elevated PowerShell):
#   .\deploy\windows\install-services.ps1
#   .\deploy\windows\install-services.ps1 -Uninstall
param(
    [switch]$Uninstall,
    [string]$InstallRoot = "$env:ProgramData\SoftForTorg\app"
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..\..")

function Assert-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $p = New-Object Security.Principal.WindowsPrincipal($id)
    if (-not $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "Run as Administrator"
    }
}

Assert-Admin

$serverName = "SoftForTorg.Server"
$agentName = "SoftForTorg.Agent"
$serverDir = Join-Path $InstallRoot "server"
$agentDir = Join-Path $InstallRoot "agent"

function Stop-And-Delete([string]$name) {
    $svc = Get-Service -Name $name -ErrorAction SilentlyContinue
    if ($svc) {
        if ($svc.Status -ne "Stopped") {
            Stop-Service $name -Force -ErrorAction SilentlyContinue
            Start-Sleep 2
        }
        sc.exe delete $name | Out-Null
        Start-Sleep 1
    }
}

if ($Uninstall) {
    Write-Host "Uninstalling services..." -ForegroundColor Yellow
    Stop-And-Delete $serverName
    Stop-And-Delete $agentName
    Write-Host "Done. App files left at $InstallRoot (remove manually if needed)." -ForegroundColor Green
    exit 0
}

Write-Host "Publishing Release builds..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $serverDir | Out-Null
New-Item -ItemType Directory -Force -Path $agentDir | Out-Null

# build web into server wwwroot first
Push-Location (Join-Path $Root "web")
if (Test-Path "package.json") {
    npm run build
    Remove-Item -Recurse -Force (Join-Path $Root "server\wwwroot") -ErrorAction SilentlyContinue
    Copy-Item -Recurse (Join-Path $Root "web\dist") (Join-Path $Root "server\wwwroot")
}
Pop-Location

dotnet publish (Join-Path $Root "server\SoftForTorg.Server.csproj") -c Release -o $serverDir --nologo
dotnet publish (Join-Path $Root "agent\SoftForTorg.Agent.csproj") -c Release -o $agentDir --nologo

# ensure data dir
New-Item -ItemType Directory -Force -Path "$env:ProgramData\SoftForTorg" | Out-Null

$serverExe = Join-Path $serverDir "SoftForTorg.Server.exe"
$agentExe = Join-Path $agentDir "SoftForTorg.Agent.exe"
if (-not (Test-Path $serverExe)) { throw "Server publish missing: $serverExe" }
if (-not (Test-Path $agentExe)) { throw "Agent publish missing: $agentExe" }

Stop-And-Delete $serverName
Stop-And-Delete $agentName

# ASP.NET Core as service: set ASPNETCORE_URLS via registry/env for the service
# binPath for sc.exe needs careful quoting
$serverBin = "`"$serverExe`""
$agentBin = "`"$agentExe`""

Write-Host "Creating services..." -ForegroundColor Cyan
sc.exe create $serverName binPath= $serverBin start= auto DisplayName= "SoftForTorg API Server" | Out-Null
sc.exe description $serverName "SoftForTorg trade/warehouse API + web UI (LAN)" | Out-Null
sc.exe create $agentName binPath= $agentBin start= auto DisplayName= "SoftForTorg Hardware Agent" | Out-Null
sc.exe description $agentName "Local COM/print/scales agent for SoftForTorg" | Out-Null

# environment for server service (URLs)
[Environment]::SetEnvironmentVariable("ASPNETCORE_URLS", "http://0.0.0.0:5080", "Machine")
[Environment]::SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Production", "Machine")

# Firewall LAN
try {
    $rule = Get-NetFirewallRule -DisplayName "SoftForTorg API 5080" -ErrorAction SilentlyContinue
    if (-not $rule) {
        New-NetFirewallRule -DisplayName "SoftForTorg API 5080" -Direction Inbound -Protocol TCP -LocalPort 5080 -Action Allow | Out-Null
    }
} catch {
    Write-Warning "Firewall rule skipped: $($_.Exception.Message)"
}

Start-Service $serverName
Start-Service $agentName
Start-Sleep 2

Write-Host ""
Write-Host "Installed:" -ForegroundColor Green
Write-Host "  $serverName -> $serverExe"
Write-Host "  $agentName  -> $agentExe"
Write-Host "  Data: $env:ProgramData\SoftForTorg"
Write-Host "  UI:   http://127.0.0.1:5080  (admin / admin)"
Write-Host "  Agent http://127.0.0.1:5088"
Write-Host ""
Write-Host "Uninstall: .\install-services.ps1 -Uninstall"
Get-Service $serverName, $agentName | Format-Table Name, Status, StartType
