$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts\win-x64'
if (Test-Path $out) {
    Remove-Item $out -Recurse -Force
}
New-Item -ItemType Directory -Path $out | Out-Null

$projects = @(
    'src\GpuLog.Service\GpuLog.Service.csproj',
    'src\GpuLog.Viewer\GpuLog.Viewer.csproj'
)

foreach ($project in $projects) {
    dotnet publish (Join-Path $root $project) `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:PublishReadyToRun=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false
}

Get-ChildItem -Path (Join-Path $root 'src') -Recurse -Filter '*.exe' |
    Where-Object { $_.FullName -match '[\\/]win-x64[\\/]publish[\\/][^\\/]+\.exe$' } |
    ForEach-Object { Copy-Item $_.FullName -Destination $out -Force }

Write-Host "Published to $out"
Write-Host "Give that folder to a Windows PC. Double-click GpuLog.exe and choose Install."
