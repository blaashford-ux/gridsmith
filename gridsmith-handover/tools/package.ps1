<#
.SYNOPSIS
  Builds the portable zip (and the Claude connector) from source.
.DESCRIPTION
  Publishes Gridsmith.App and the MCP server self-contained for win-x64 (no .NET needed on the target machine), puts the MCP server in
  <app>\mcp-server where the app expects it, adds the notices, and zips the folder to dist\Gridsmith-<Version>-portable.zip.
  The installer (installer\gridsmith.iss, Inno Setup) is built from the same dist\app folder:  iscc installer\gridsmith.iss
.EXAMPLE
  powershell -File tools\package.ps1
#>
param(
  [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
)
$ErrorActionPreference = "Stop"
# one source of truth for the version: Directory.Build.props (every assembly, the connector manifest and the file names use it)
$Version = ([xml](Get-Content (Join-Path $Root "Directory.Build.props"))).Project.PropertyGroup.Version
$dist = Join-Path $Root "dist"; $app = Join-Path $dist "app"
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
New-Item -ItemType Directory -Force $app | Out-Null

dotnet publish (Join-Path $Root "src\Gridsmith.App\Gridsmith.App.csproj") -c Release -r win-x64 --self-contained true -o $app
if ($LASTEXITCODE -ne 0) { throw "publishing the app failed" }
dotnet publish (Join-Path $Root "src\Gridsmith.Mcp\Gridsmith.Mcp.csproj") -c Release -r win-x64 --self-contained true -o (Join-Path $app "mcp-server")
if ($LASTEXITCODE -ne 0) { throw "publishing the MCP server failed" }

Copy-Item (Join-Path $Root "THIRD-PARTY-NOTICES.md") $app
Copy-Item (Join-Path $Root "LICENSE") $app
Copy-Item (Join-Path $Root "docs\help") (Join-Path $app "help") -Recurse
# the agent skills ship inside the app too (Claude > Save agent skills...) and are released as a separate download
& (Join-Path $PSScriptRoot "package-skills.ps1") -Root $Root
New-Item -ItemType Directory -Force (Join-Path $app "skills") | Out-Null
Copy-Item (Join-Path $dist "Gridsmith-skills.zip") (Join-Path $app "skills")
Set-Content (Join-Path $app "README.txt") @"
Gridsmith $Version (portable)

Run Gridsmith.exe. Nothing is installed and nothing is written outside your projects folder and %APPDATA%\Gridsmith.
To connect Claude: Claude > Save Claude connector (.mcpb)... in the app, then drag the file into Claude Desktop > Settings > Extensions.
So it uses Gridsmith well: Claude > Save agent skills (.zip)... (Claude and GPT guides; see README.md inside the zip).
Help is in the app (F1) and in the help folder. Gridsmith itself is 0BSD (LICENSE). Notices: THIRD-PARTY-NOTICES.md.
"@

$zip = Join-Path $dist "Gridsmith-$Version-portable.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $app "*") -DestinationPath $zip -CompressionLevel Optimal
$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Built $zip ($mb MB). Installer: iscc installer\gridsmith.iss /DAppVersion=$Version"
