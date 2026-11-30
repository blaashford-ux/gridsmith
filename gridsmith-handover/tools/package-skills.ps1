<#
.SYNOPSIS
  Builds dist\Gridsmith-skills.zip from skills\: Claude skill folders and per-skill upload zips, plus GPT instructions, knowledge files and an AGENTS.md.
.EXAMPLE
  powershell -File tools\package-skills.ps1
#>
param([string]$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$Version = ([xml](Get-Content (Join-Path $Root "Directory.Build.props"))).Project.PropertyGroup.Version
$src = Join-Path $Root "skills"; $dist = Join-Path $Root "dist"; New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist "Gridsmith-skills.zip"; if (Test-Path $out) { Remove-Item $out -Force }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$skills = Get-ChildItem $src -Directory | Where-Object { Test-Path (Join-Path $_.FullName "SKILL.md") } | Sort-Object Name

function Read-Lf([string]$path) { (Get-Content $path -Raw -Encoding UTF8) -replace "`r`n", "`n" }
function Add-Bytes($zip, [string]$name, [byte[]]$bytes) {
  $e = $zip.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal); $s = $e.Open(); $s.Write($bytes, 0, $bytes.Length); $s.Close()
}
function Remove-Frontmatter([string]$t) {
  if ($t.StartsWith("---`n")) { $i = $t.IndexOf("`n---`n", 4); if ($i -gt 0) { $t = $t.Substring($i + 5).TrimStart() } }
  $t
}

$zip = [System.IO.Compression.ZipFile]::Open($out, "Create")
try {
  Add-Bytes $zip "README.md" ($utf8.GetBytes((Read-Lf (Join-Path $src "README.md")).Replace("VERSION", "$Version")))
  $all = New-Object System.Text.StringBuilder
  [void]$all.Append("# Gridsmith: how to drive it (all guides)`n`nRead the first guide always, then the one for the kind of asset you are making.`n`n")
  foreach ($d in $skills) {
    $text = Read-Lf (Join-Path $d.FullName "SKILL.md")
    Add-Bytes $zip "claude/$($d.Name)/SKILL.md" ($utf8.GetBytes($text))
    # one zip per skill with the skill folder at its root: what claude.ai asks for
    $ms = New-Object System.IO.MemoryStream
    $inner = New-Object System.IO.Compression.ZipArchive($ms, [System.IO.Compression.ZipArchiveMode]::Create, $true)
    Add-Bytes $inner "$($d.Name)/SKILL.md" ($utf8.GetBytes($text)); $inner.Dispose()
    Add-Bytes $zip "claude/upload/$($d.Name).zip" $ms.ToArray()
    $body = Remove-Frontmatter $text
    Add-Bytes $zip "gpt/knowledge/$($d.Name).md" ($utf8.GetBytes($body))
    [void]$all.Append($body).Append("`n`n---`n`n")
  }
  Add-Bytes $zip "gpt/instructions.md" ($utf8.GetBytes((Read-Lf (Join-Path $src "gpt-instructions.md"))))
  Add-Bytes $zip "gpt/AGENTS.md" ($utf8.GetBytes($all.ToString()))
} finally { $zip.Dispose() }
Write-Host ("Built {0} ({1} KB, {2} skills)." -f $out, [math]::Round((Get-Item $out).Length / 1KB), $skills.Count)
