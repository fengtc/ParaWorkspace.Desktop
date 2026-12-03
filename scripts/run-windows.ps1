$ErrorActionPreference = 'Stop'
$exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\Windows\ParaWorkspace.Desktop\ParaWorkspace.Desktop.Maui.exe'
if (-not (Test-Path -LiteralPath $exe)) { & (Join-Path $PSScriptRoot 'publish-windows.ps1') }
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe)
