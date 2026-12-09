# push-captures.ps1 - the one way a Remote Control session publishes capture
# images from the standing capture folder. Pre-approved by
# .claude\settings.local.json there.
#
# It can only push image/log files from under captures\ to a branch named
# captures/<Name>. It builds the commit with a temporary index, so the working
# tree, the normal index and the checked-out branch are never touched, and it
# can never push code, main, or claude/* branches.
#
# Example:
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\capture-tools\push-captures.ps1 `
#     -Name blasts -From captures\blasts\b1,captures\blasts\b1u
param(
  [Parameter(Mandatory=$true)][ValidatePattern('^[a-z0-9][a-z0-9._-]{0,40}$')][string]$Name,
  [Parameter(Mandatory=$true)][string[]]$From
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$capRoot = (Resolve-Path (Join-Path $root 'captures')).Path
$allowedExt = @('.png', '.jpg', '.jpeg', '.txt', '.log', '.csv', '.json')

$files = @()
foreach ($f in $From) {
  foreach ($part in ($f -split ',')) {
    if (-not $part.Trim()) { continue }
    $full = (Resolve-Path (Join-Path $root $part.Trim())).Path
    if (-not $full.StartsWith($capRoot + '\', [StringComparison]::OrdinalIgnoreCase) -and $full -ne $capRoot) { throw "'$part' is not under captures\." }
    $items = if (Test-Path $full -PathType Container) { Get-ChildItem $full -File -Recurse } else { Get-Item $full }
    foreach ($i in $items) {
      if ($allowedExt -notcontains $i.Extension.ToLower()) { continue }
      if ($i.Length -gt 25MB) { throw "$($i.Name) is over 25 MB." }
      $files += $i.FullName.Substring($root.Length + 1).Replace('\', '/')
    }
  }
}
$files = $files | Sort-Object -Unique
if ($files.Count -eq 0) { throw "No capture files found." }
if ($files.Count -gt 400) { throw "$($files.Count) files is more than the 400-file limit." }

$tmpIndex = Join-Path $env:TEMP ("capidx-" + [guid]::NewGuid().ToString('N'))
$env:GIT_INDEX_FILE = $tmpIndex
try {
  $chunk = 50
  for ($i = 0; $i -lt $files.Count; $i += $chunk) {
    $slice = $files[$i..([Math]::Min($i + $chunk, $files.Count) - 1)]
    & git add -f -- $slice
    if ($LASTEXITCODE -ne 0) { throw "git add failed" }
  }
  $tree = (& git write-tree).Trim()
  $commit = (& git commit-tree $tree -m "captures/$Name ($($files.Count) files, $(Get-Date -Format s))").Trim()
} finally {
  Remove-Item Env:\GIT_INDEX_FILE -ErrorAction SilentlyContinue
  Remove-Item $tmpIndex -ErrorAction SilentlyContinue
}
& git push origin "$($commit):refs/heads/captures/$Name" --force
if ($LASTEXITCODE -ne 0) { throw "git push failed" }
Write-Output "Pushed $($files.Count) files to captures/$Name as $commit"
