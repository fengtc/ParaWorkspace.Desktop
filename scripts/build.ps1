$ErrorActionPreference = 'Stop'
dotnet restore "$PSScriptRoot\..\ParaWorkspace.Desktop.slnx"
dotnet build "$PSScriptRoot\..\ParaWorkspace.Desktop.slnx" -c Release
dotnet run --project "$PSScriptRoot\..\tests\ParaWorkspace.Desktop.Tests\ParaWorkspace.Desktop.Tests.csproj" -c Release --no-restore
