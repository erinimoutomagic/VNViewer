$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host 'Running tests...'
dotnet run --project tests\SentenceFlow.Tests\SentenceFlow.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

Write-Host 'Publishing VNViewer.exe...'
if (Test-Path 'dist\SentenceFlow.exe') { Remove-Item 'dist\SentenceFlow.exe' -Force }
dotnet publish src\SentenceFlow\SentenceFlow.csproj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=none -o dist
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

Get-ChildItem dist\VNViewer.exe | Select-Object FullName, Length, LastWriteTime
