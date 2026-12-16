#requires -Version 7
<#
    Releases a tool, or Loadout itself, and points the catalog at the new file.

      tools\release.ps1 -Id warp    -Version 1.0.2 -File C:\path\Warp.exe -Notes 'What changed'
      tools\release.ps1 -Id loadout -Version 2.0.1 -File dist\Loadout.exe -Notes 'What changed'

    It creates the GitHub release in the tool's own repository, writes version, address, size and
    SHA-256 into app\catalog.json, and stops. Commit and push app\catalog.json to make it live:
    every Loadout picks it up the next time it checks.
#>
param(
    [Parameter(Mandatory)] [string] $Id,
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version,
    [Parameter(Mandatory)] [string] $File,
    [string] $Notes = '',
    [switch] $CatalogOnly
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '..\app\catalog.json'
$cat = Get-Content $path -Raw | ConvertFrom-Json -AsHashtable -DateKind String
$f = Get-Item $File
if ($f.Name -notmatch '^[A-Za-z0-9._-]+$') { throw 'Use only letters, digits, dots and dashes in the file name.' }

if ($Id -eq 'loadout') { $repo = 'loadout' }
else {
    $tool = $cat.tools | Where-Object id -EQ $Id
    if (-not $tool) { throw "No tool '$Id' in the catalog." }
    $repo = $tool.repo
}
$tag = "v$Version"
$sha = (Get-FileHash $f -Algorithm SHA256).Hash.ToLower()
if (-not $CatalogOnly) {
    gh release create $tag $f.FullName -R "mickeyperry/$repo" --title "$($tool ? $tool.name : 'Loadout') $Version" --notes "$Notes`n`nSHA-256 ``$sha``"
    if ($LASTEXITCODE) { throw 'The release failed, the catalog was not changed.' }
}
$package = [ordered]@{ url = "https://github.com/mickeyperry/$repo/releases/download/$tag/$($f.Name)"; size = $f.Length; sha256 = $sha }
if ($Id -eq 'loadout') { $cat.loadout = [ordered]@{ version = $Version } + $package }
else { $tool.version = $Version; $tool.package = $package }
$cat.updated = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
[IO.File]::WriteAllText((Resolve-Path $path), ($cat | ConvertTo-Json -Depth 20) + "`n")
"$Id $Version is in the catalog. For tools with detect.type 'hash', update detect.sha256 too."
