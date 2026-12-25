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
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $project" }
}

Get-ChildItem -Path (Join-Path $root 'src') -Recurse -Filter '*.exe' |
    Where-Object { $_.FullName -match '[\\/]win-x64[\\/]publish[\\/][^\\/]+\.exe$' } |
    ForEach-Object { Copy-Item $_.FullName -Destination $out -Force }

Write-Host "Published to $out"

# Build the one-file installer when NSIS is available.
$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) {
    $default = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe'
    if (Test-Path $default) { $makensis = $default }
}
if ($makensis) {
    & $makensis /V2 (Join-Path $PSScriptRoot 'installer.nsi')
    if ($LASTEXITCODE -ne 0) { throw 'makensis failed.' }
    Write-Host "Installer: $(Join-Path $root 'artifacts\GpuLog-Setup.exe')"
} else {
    Write-Host 'NSIS not found, so GpuLog-Setup.exe was not built. Install it with: winget install NSIS.NSIS'
}
