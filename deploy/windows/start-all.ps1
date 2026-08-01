# SoftForTorg — start API + Agent (Windows)
$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..\..")

Write-Host "SoftForTorg root: $Root" -ForegroundColor Cyan

$api = Start-Process -FilePath "dotnet" -ArgumentList "run --project `"$Root\server\SoftForTorg.Server.csproj`"" -WorkingDirectory "$Root\server" -PassThru -WindowStyle Normal
Start-Sleep -Seconds 2
$agent = Start-Process -FilePath "dotnet" -ArgumentList "run --project `"$Root\agent\SoftForTorg.Agent.csproj`"" -WorkingDirectory "$Root\agent" -PassThru -WindowStyle Normal

Write-Host "API PID=$($api.Id)  Agent PID=$($agent.Id)" -ForegroundColor Green
Write-Host "Open http://127.0.0.1:5080  (admin / admin)"
Write-Host "Press Ctrl+C in each window to stop, or:"
Write-Host "  Stop-Process -Id $($api.Id),$($agent.Id)"
