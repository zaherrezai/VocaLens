<#
.SYNOPSIS
    Builds the Windows release of VocaLens: the update zip and the installer (setup .exe).

.DESCRIPTION
    1. Publishes the Windows app (self-contained, x64) into installer\publish, and the card tools for
       AI apps (tools\VocaLens.Mcp) into installer\publish\mcp.
    2. Zips it as VocaLens-<version>-Windows-x64.zip (the in-app updater needs exactly this name).
    3. Builds VocaLens-<version>-Windows-Setup.exe with Inno Setup.
    All results are written to installer\output.

    Needs Inno Setup 6 once:  winget install JRSoftware.InnoSetup
    Run from the repository folder:  powershell -ExecutionPolicy Bypass -File installer\Build-Installer.ps1
#>
$ErrorActionPreference = 'Stop'

$installerFolder = $PSScriptRoot
$repositoryFolder = Split-Path $installerFolder -Parent
$project = Join-Path $repositoryFolder 'VocaLens\VocaLens.csproj'
$publishFolder = Join-Path $installerFolder 'publish'
$outputFolder = Join-Path $installerFolder 'output'

# The version comes from the project file, so it is always the same as the app's version.
[xml]$projectXml = Get-Content $project
$version = ($projectXml.Project.PropertyGroup | Where-Object { $_.ApplicationDisplayVersion } | Select-Object -First 1).ApplicationDisplayVersion
if (-not $version) { throw 'ApplicationDisplayVersion was not found in VocaLens.csproj.' }
Write-Host "VocaLens version: $version"

# The German dictionary is not packed into the app: users download it in Settings.

# Find the Inno Setup compiler before the long build starts.
$compiler = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Inno Setup 6 was not found. Install it with: winget install JRSoftware.InnoSetup' }

# 1. Publish
if (Test-Path $publishFolder) { Remove-Item $publishFolder -Recurse -Force }
# TargetFrameworks is set too, so the restore does not also look for Android/iOS packages for win-x64.
dotnet publish $project -f net10.0-windows10.0.19041.0 -c Release -r win-x64 `
    -p:TargetFrameworks=net10.0-windows10.0.19041.0 -p:SelfContained=true -p:WindowsAppSDKSelfContained=true -o $publishFolder
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
if (-not (Test-Path (Join-Path $publishFolder 'VocaLens.exe'))) { throw 'VocaLens.exe is missing in the publish folder.' }

# Card tools for AI apps on this computer (local MCP server, one self-contained file in publish\mcp).
# Settings > "Connect AI apps" copies it next to the library and registers it in the AI apps.
$mcpProject = Join-Path $repositoryFolder 'tools\VocaLens.Mcp\VocaLens.Mcp.csproj'
dotnet publish $mcpProject -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -o (Join-Path $publishFolder 'mcp')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish of the card tools (VocaLens.Mcp) failed.' }
if (-not (Test-Path (Join-Path $publishFolder 'mcp\VocaLens.Mcp.exe'))) { throw 'mcp\VocaLens.Mcp.exe is missing in the publish folder.' }

# 2. Update zip
New-Item -ItemType Directory -Force $outputFolder | Out-Null
$zip = Join-Path $outputFolder "VocaLens-$version-Windows-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publishFolder '*') -DestinationPath $zip

# 3. Installer
& $compiler "/DAppVersion=$version" "/DSourceDir=$publishFolder" "/DOutputDir=$outputFolder" (Join-Path $installerFolder 'VocaLens.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

Write-Host ''
Write-Host 'Done. Files for the release:'
Get-ChildItem $outputFolder | ForEach-Object { Write-Host ("  {0}  ({1:N1} MB)" -f $_.Name, ($_.Length / 1MB)) }
