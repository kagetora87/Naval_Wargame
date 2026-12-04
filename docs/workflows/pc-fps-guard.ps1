# PC FPS guard: run before any FPS check on Takeru's PC.
# A 10 s idle run of the game (no capture mode, --print-fps). If the median idle frame is
# above the threshold, the PC is in a slow state: log what is using the GPU and CPU while the
# game is still running, so the cause is caught live, and stop (exit code 2) instead of measuring.
#
#   powershell -ExecutionPolicy Bypass -File docs\workflows\pc-fps-guard.ps1 [-ThresholdMs 12] [-OutDir <folder>]
#
# Exit codes: 0 = PC normal, go ahead with the FPS check; 2 = slow, read the report; 1 = run failed.
# Uses the existing build (no dotnet build), changes no settings and no files in the repo.
param(
    [double]$ThresholdMs = 12,
    [string]$Godot = "D:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [string]$Project = (Resolve-Path "$PSScriptRoot\..\.."),
    [string]$OutDir = (Join-Path $env:TEMP "naval-fps-guard")
)
$ErrorActionPreference = "Continue"
New-Item -ItemType Directory -Force $OutDir | Out-Null
$stamp = Get-Date -Format "yyyy-MM-dd_HHmmss"
$log = Join-Path $OutDir "guard_$stamp.log"
$report = Join-Path $OutDir "guard_$stamp.report.txt"

Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Throttle {
  [StructLayout(LayoutKind.Sequential)] struct PPT { public uint Version, ControlMask, StateMask; }
  [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr h, int cls, ref PPT info, int size);
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  // "EcoQoS on" means Windows Efficiency mode is throttling the process (ProcessPowerThrottling = 4)
  public static string State(int pid) {
    IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return "unknown";
    PPT p = new PPT(); p.Version = 1;
    bool ok = GetProcessInformation(h, 4, ref p, Marshal.SizeOf(typeof(PPT))); CloseHandle(h);
    if (!ok) return "unknown";
    return "control=0x" + p.ControlMask.ToString("x") + " state=0x" + p.StateMask.ToString("x") + ((p.StateMask & 1) != 0 ? " (EcoQoS on)" : " (EcoQoS off)");
  }
}
'@

$p = Start-Process $Godot -ArgumentList "--path `"$Project`" --resolution 1920x1080 --print-fps --quit-after 3000" -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
$t0 = Get-Date
# wait for 10 s of fps lines after loading (2-minute time-out)
while (-not $p.HasExited -and ((Get-Date) - $t0).TotalSeconds -lt 110) {
    Start-Sleep 2
    if (@(Select-String $log -Pattern "mspf" -EA SilentlyContinue).Count -ge 12) { break }
}
$ms = @(Select-String $log -Pattern "\(([\d\.]+) mspf\)" -EA SilentlyContinue | % { [double]$_.Matches[0].Groups[1].Value } | Select -Skip 2)
$median = if ($ms.Count) { ($ms | Sort)[[int]($ms.Count / 2)] } else { -1 }
$slow = $median -lt 0 -or $median -gt $ThresholdMs

$out = @("PC FPS guard $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') (local time)", "idle median: $median ms over $($ms.Count) s (threshold $ThresholdMs ms)")
if ($slow -and -not $p.HasExited) {
    # snapshot while the game is still running
    $out += "", "== Godot process", ("priority {0}, {1}" -f $p.PriorityClass, [Throttle]::State($p.Id))
    $parent = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)"
    for ($i = 0; $i -lt 6 -and $parent; $i++) {
        $pp = Get-Process -Id $parent.ProcessId -EA SilentlyContinue
        $out += "  {0} ({1}) priority {2}, {3}" -f $parent.Name, $parent.ProcessId, $pp.PriorityClass, [Throttle]::State($parent.ProcessId)
        $parent = Get-CimInstance Win32_Process -Filter "ProcessId=$($parent.ParentProcessId)"
    }
    $out += "", "== Power", (powercfg /getactivescheme), ("battery status {0} (2 = AC)" -f (Get-CimInstance Win32_Battery).BatteryStatus)
    $out += "", "== nvidia-smi", (& nvidia-smi --query-gpu=pstate,clocks.gr,clocks.mem,utilization.gpu,memory.used,memory.total,power.draw,power.limit,temperature.gpu,clocks_event_reasons.active --format=csv)
    $out += "", "== GPU engine use by process (%)"
    $eng = (Get-Counter '\GPU Engine(*)\Utilization Percentage' -EA SilentlyContinue).CounterSamples | ? { $_.CookedValue -gt 0.5 }
    $out += $eng | Group-Object { [regex]::Match($_.InstanceName, 'pid_(\d+)').Groups[1].Value } | % {
        [pscustomobject]@{ Pct = [math]::Round(($_.Group | Measure CookedValue -Sum).Sum, 1); Pid = $_.Name; Name = (Get-Process -Id $_.Name -EA SilentlyContinue).ProcessName }
    } | Sort Pct -Desc | Select -First 10 | Format-Table -Auto | Out-String
    $out += "== Dedicated VRAM by process (MB, over 100)"
    $vr = (Get-Counter '\GPU Process Memory(*)\Dedicated Usage' -EA SilentlyContinue).CounterSamples | ? { $_.CookedValue -gt 100MB -and $_.CookedValue -lt 16GB }
    $out += $vr | % { $id = [regex]::Match($_.InstanceName, 'pid_(\d+)').Groups[1].Value; "{0,8:N0}  {1} ({2})" -f ($_.CookedValue / 1MB), (Get-Process -Id $id -EA SilentlyContinue).ProcessName, $id } | Sort -Desc
    $out += "", "== Top CPU processes (% of one core over 2 s)"
    $a = Get-Process | Select Id, ProcessName, CPU; Start-Sleep 2; $b = Get-Process | Select Id, ProcessName, CPU
    $out += $b | % { $o = $a | ? Id -eq $_.Id; [pscustomobject]@{ Pct = [math]::Round(($_.CPU - $o.CPU) / 2 * 100); Name = $_.ProcessName; Id = $_.Id } } | Sort Pct -Desc | Select -First 12 | Format-Table -Auto | Out-String
    $out += "== CPU clock", ("{0}% of max" -f [math]::Round((Get-Counter '\Processor Information(_Total)\% Processor Performance').CounterSamples[0].CookedValue))
}
# quit the game (window close request, the game's normal path)
if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(10000)) { $p.Kill(); $out += "game did not close in 10 s, killed" } }
$out | Out-File $report -Encoding utf8
$out
"report: $report"
if ($median -lt 0) { exit 1 }
if ($slow) { exit 2 }
exit 0
