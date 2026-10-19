@echo off
cd /d "%~dp0"
start "GpuLog publish" powershell.exe -NoExit -ExecutionPolicy Bypass -Command ^
  "Remove-Item Env:MSBuildSDKsPath -ErrorAction SilentlyContinue; Set-Location -LiteralPath '%~dp0.'; Write-Host 'Press Enter to build GpuLog'; Read-Host; & '%~dp0build\publish.ps1'"
