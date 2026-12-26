# Turns services from the list off and on again. Only for GitHub's computers.
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub' }
$app = "$PWD\out\AtlasControl\AtlasControl.exe"; $global:bad = 0
function Result($ok, $what) { if ($ok) { "OK: $what" } else { "FAILED: $what"; $global:bad++ } }
function Go($words) { (Start-Process $app $words -Wait -PassThru).ExitCode }
function Look($n) { if (-not (Test-Path "HKLM:\SYSTEM\CurrentControlSet\Services\$n")) { return 'none' }; $s = Get-CimInstance Win32_Service -Filter "Name='$n'"; "$($s.StartMode) $($s.State) $((Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$n").DelayedAutostart)" }
Set-Service Spooler -StartupType Automatic; Start-Service Spooler
sc.exe config MapsBroker start= delayed-auto | Out-Null; Stop-Service MapsBroker -ErrorAction SilentlyContinue
$a = Look Spooler; $b = Look MapsBroker; "before: Spooler $a, MapsBroker $b"
$code = Go '--service off Spooler'; $now = Look Spooler
Result ($code -eq 0 -and $now -match '^Disabled Stopped') "Spooler off, code ${code}: $now"
$code = Go '--service off MapsBroker'; $now = Look MapsBroker
Result ($code -eq 0 -and $now -match '^Disabled') "MapsBroker off, code ${code}: $now"
$code = Go '--service off Spooler'; Result ($code -eq 0) "off again changes nothing, code $code"
$code = Go '--service on Spooler'; $now = Look Spooler
Result ($code -eq 0 -and $now -eq $a) "Spooler on, code ${code}: $now"
foreach ($n in 'WinDefend', 'mpssvc', 'Audiosrv', 'NoSuchService') {
  $was = Look $n; $code = Go "--service off $n"
  Result ($code -eq 20 -and (Look $n) -eq $was) "$n is refused, code $code"
}
$code = Go '--services-back'; $now = Look MapsBroker
Result ($code -eq 0 -and $now -eq $b) "all back, code ${code}: $now"
Result (-not (Test-Path HKLM:\SOFTWARE\AtlasControl)) 'no notes are left'
$k = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power'; $fast = (Get-ItemProperty $k).HiberbootEnabled
$code = Go '--hibernate on'
if ($code -eq 0) { $code = Go '--hibernate off' } else { "this computer can't hibernate, code $code"; $code = 0 }
Result ($code -eq 0 -and (Get-ItemProperty $k).HiberbootEnabled -eq $fast -and -not (Test-Path HKLM:\SOFTWARE\AtlasControl)) "hibernation as before, code $code"
exit $global:bad
