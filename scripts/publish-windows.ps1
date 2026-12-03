$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts\Windows\ParaWorkspace.Desktop'
New-Item -ItemType Directory -Force -Path $output | Out-Null
dotnet publish (Join-Path $root 'src\ParaWorkspace.Desktop.Maui\ParaWorkspace.Desktop.Maui.csproj') -c Release -f net10.0-windows10.0.19041.0 -r win-arm64 --self-contained false -o $output
Write-Host "发布目录: $output"
