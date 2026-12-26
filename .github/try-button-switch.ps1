# Tries the Predator button switch on a computer without Acer's software. Only for GitHub's computers.
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub' }
$d = 'C:\Program Files\PredatorHandheld\Prerequisites'; $l = "$d\PredatorHandheldLauncher.exe"; $log = "$env:RUNNER_TEMP\launcher.txt"
$key = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\PredatorHandheldLauncher.exe'
$app = "$PWD\out\AtlasControl\AtlasControl.exe"
$global:bad = 0
function Result($ok, $what) { if ($ok) { "OK: $what" } else { "FAILED: $what"; $global:bad++ } }
function Expect($what, $want) {
  Start-Sleep 2
  $got = if (Test-Path $log) { Get-Content -Raw $log } else { '' }
  Result ($got -ceq $want) "$what, got '$got'"
  Remove-Item $log -ErrorAction SilentlyContinue
}
function Press($a) { if ($a) { Start-Process $l -ArgumentList $a } else { Start-Process $l } }

# A stand-in for Acer's launcher, that writes down how it was started
mkdir $d | Out-Null
Add-Type -OutputType WindowsApplication -OutputAssembly $l -TypeDefinition 'public class P { public static void Main(string[] a) { System.IO.File.AppendAllText(System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("RUNNER_TEMP"), "launcher.txt"), "[" + string.Join(" ", a) + "]"); } }'

Press; Expect 'before: PredatorSense opens' '[]'
Start-Process $app '--button on' -Wait
Result ((Get-ItemProperty $key -ErrorAction SilentlyContinue).Debugger -eq '"C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"') 'turned on'
Press; Expect 'on, app closed: PredatorSense opens' '[]'
Press '/launch-widget'; Expect 'on, app closed: left button' '[/launch-widget]'
$p = Start-Process $app -PassThru; Start-Sleep 5
Press; Expect 'on, app open: PredatorSense stays closed' ''
Press '/launch-widget'; Expect 'on, app open: left button' '[/launch-widget]'
Press '/navigate gamepadcustom/Gamepad'; Expect 'on, app open: other words' '[/navigate gamepadcustom/Gamepad]'
"The helper takes $([int](Measure-Command { Start-Process $l -Wait }).TotalMilliseconds) ms"
Start-Process $app '--button off' -Wait
Press; Expect 'off, app open: PredatorSense opens' '[]'
Stop-Process $p.Id
Result (-not (Test-Path $key) -and -not (Test-Path 'C:\Program Files\AtlasControl')) 'nothing is left behind'
New-Item $key | Set-ItemProperty -Name Debugger -Value 'other.exe'
$q = Start-Process $app '--button on' -Wait -PassThru
Result ($q.ExitCode -eq 3 -and (Get-ItemProperty $key).Debugger -eq 'other.exe') "leaves another program's setting alone"
Remove-Item $key
exit $global:bad
