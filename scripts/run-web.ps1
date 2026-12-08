param(
    [switch]$SetPassword,
    [uri]$Url = "http://localhost:5268",
    [ValidatePattern('^[A-Za-z0-9_.-]+$')][string]$Environment = "Production"
)
$project = Join-Path $PSScriptRoot "../src/ParaWorkspace.Web"
$previousDotnet = $env:DOTNET_ENVIRONMENT
$previousAspNet = $env:ASPNETCORE_ENVIRONMENT
try {
    $env:DOTNET_ENVIRONMENT = $Environment
    $env:ASPNETCORE_ENVIRONMENT = $Environment
    Write-Host "Web environment: $Environment"
    if ($SetPassword) {
        dotnet run --no-launch-profile --project $project -c Release -- --set-password
    } else {
        dotnet run --no-launch-profile --project $project -c Release -- --Workspace:Url $Url.AbsoluteUri
    }
    $result = $LASTEXITCODE
} finally {
    $env:DOTNET_ENVIRONMENT = $previousDotnet
    $env:ASPNETCORE_ENVIRONMENT = $previousAspNet
}
exit $result
