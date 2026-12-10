# capture-run.ps1 - the one way a Remote Control session runs a Godot capture in
# the standing capture folder (D:\Naval Wargame-deepseek). Pre-approved by
# .claude\settings.local.json there, so it runs without a prompt.
#
# Guarantees (project rule 6): hard time-out (default 120 s, max 180 s), the game
# process tree is ended at the time-out, the log is saved, only the mono Godot
# build in D:\Godot is used, and no --script/-s overrides are accepted.
#
# Optional prep in the same (pre-approved) call, so a round needs no other command:
#   -Branch claude/<x>  fetch it, stash tracked changes if any ("before <Tag>"), check it out at the
#                       fetched commit (checkout -B), then dotnet build (stops on build errors).
#   -Import             headless GPU import with the mono console exe before the run (time-out 900 s;
#                       Godot's known access violation on exit after an import is reported, not fatal).
#
# Example (one command per round):
#   powershell -NoProfile -ExecutionPolicy Bypass -File .claude\capture-tools\capture-run.ps1 `
#     -Branch claude/project-thread-9vy4zd -Import -Tag js4 -GameArgs "--capture-jetski js4" -OutDir jetski\js4
param(
  [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9._-]{1,40}$')][string]$Tag,
  [string]$GameArgs = "",
  [string]$Env = "",
  [ValidateRange(10,180)][int]$TimeoutSec = 120,
  [switch]$Headless,
  [switch]$NoFixedFps,
  [ValidatePattern('^claude/[A-Za-z0-9._-]{1,60}$')][string]$Branch = "",
  [switch]$Import,
  # Optional: afterwards move captures\<Tag>_*.png/jpg into captures\<OutDir>\ and copy the log there.
  [ValidatePattern('^[A-Za-z0-9._-]{1,40}(\\[A-Za-z0-9._-]{1,40}){0,3}$')][string]$OutDir = ""
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # ...\.claude\capture-tools -> folder root
Set-Location $root
$godot = 'D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe'
if (-not (Test-Path $godot)) { throw "Godot mono build not found at $godot" }

# ---- optional prep: branch, build, import (fixed commands only)
if ($Branch) {
  & git fetch origin $Branch; if ($LASTEXITCODE -ne 0) { throw "git fetch origin $Branch failed" }
  $dirty = & git status --porcelain --untracked-files=no
  if ($dirty) { & git stash push -m "before $Tag"; Write-Output "Stashed tracked changes as 'before $Tag'." }
  & git checkout -B $Branch FETCH_HEAD; if ($LASTEXITCODE -ne 0) { throw "checkout of $Branch failed" }
  Write-Output ("Checked out {0} at {1}" -f $Branch, (& git rev-parse --short HEAD))
  & dotnet build --nologo -v q -clp:ErrorsOnly; if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }
  Write-Output "dotnet build: 0 errors."
}
if ($Import) {
  $console = $godot -replace '\.exe$', '_console.exe'
  if (-not (Test-Path $console)) { throw "Godot console build not found at $console" }
  $isw = [Diagnostics.Stopwatch]::StartNew()
  $ip = Start-Process -FilePath $console -ArgumentList @('--headless', '--path', '.', '--import') -PassThru -WindowStyle Minimized
  if (-not $ip.WaitForExit(900 * 1000)) { & taskkill.exe /PID $ip.Id /T /F | Out-Null; throw "Import timed out after 900 s" }
  Write-Output ("Import finished in {0:N0} s (exit code {1}; a crash on exit after importing is known and harmless)." -f $isw.Elapsed.TotalSeconds, $ip.ExitCode)
}

$tokens = @()
if ($GameArgs.Trim()) { $tokens = $GameArgs.Trim() -split '\s+' }
foreach ($t in $tokens) {
  if ($t -match '^(-s|--script|--editor|-e|--export.*|--import|--build-solutions)$') { throw "Argument '$t' is not allowed in capture runs." }
  if ($t -notmatch '^[A-Za-z0-9._:=,/+-]+$') { throw "Argument '$t' has characters that are not allowed." }
}
# Environment variables: NAME=value pairs separated by ';'
if ($Env.Trim()) {
  foreach ($pair in ($Env -split ';')) {
    if (-not $pair.Trim()) { continue }
    if ($pair -notmatch '^([A-Z][A-Z0-9_]{0,40})=([A-Za-z0-9._:,/+-]{0,120})$') { throw "Env entry '$pair' is not NAME=value." }
    if ($Matches[1] -match '^(PATH|PATHEXT|COMSPEC|PSMODULEPATH|DOTNET_.*|GODOT_.*)$') { throw "Env '$($Matches[1])' may not be set here." }
    [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process')
  }
}

$logDir = Join-Path $root "captures\logs"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$log = Join-Path $logDir "$Tag-$stamp.log"

$argList = @('--path', '.', '--resolution', '1920x1080')
if (-not $NoFixedFps) { $argList += @('--fixed-fps', '30') }
if ($Headless) { $argList += '--headless' }
$argList += @('--log-file', ('"' + $log + '"'))   # quoted: Start-Process joins arguments with spaces and the folder name has one
if ($tokens.Count -gt 0) { $argList += '--'; $argList += $tokens }

$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $godot -ArgumentList $argList -PassThru -WindowStyle Normal
$done = $p.WaitForExit($TimeoutSec * 1000)
$sw.Stop()
if (-not $done) {
  & taskkill.exe /PID $p.Id /T /F | Out-Null
  Write-Output ("TIMEOUT after {0:N0} s - game process tree ended. Log: {1}" -f $sw.Elapsed.TotalSeconds, $log)
  exit 124
}
$code = $p.ExitCode
if ($OutDir) {
  $dest = Join-Path $root ("captures\" + $OutDir)
  New-Item -ItemType Directory -Force -Path $dest | Out-Null
  $moved = 0
  Get-ChildItem (Join-Path $root 'captures') -File | Where-Object { $_.Name -like "$($Tag)_*" -and $_.Extension -match '^\.(png|jpe?g)$' } |
    ForEach-Object { Move-Item -Force $_.FullName $dest; $moved++ }
  if (Test-Path $log) { Copy-Item $log (Join-Path $dest "log_$Tag.txt") -Force }
  Write-Output "Moved $moved images to captures\$OutDir"
}
Write-Output ("Finished in {0:N1} s, exit code {1}. Log: {2}" -f $sw.Elapsed.TotalSeconds, $code, $log)
if (Test-Path $log) {
  $bad = Select-String -Path $log -Pattern 'ERROR|SCRIPT ERROR|Unhandled exception|shader compil' -SimpleMatch:$false | Select-Object -First 15
  if ($bad) { Write-Output "Problem lines:"; $bad | ForEach-Object { Write-Output ("  " + $_.Line) } } else { Write-Output "No ERROR lines in the log." }
}
exit $code
