# Turns stand-ins for Acer's services off and on again. Only for GitHub's computers.
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub' }
$app = "$PWD\out\AtlasControl\AtlasControl.exe"; $global:bad = 0
# This program can be a service under any name, and does nothing here.
$dir = "$env:RUNNER_TEMP\stand-in"; mkdir $dir | Out-Null; Copy-Item out\AtlasControl\AtlasControl.Fans.exe $dir
function Result($ok, $what) { if ($ok) { "OK: $what" } else { "FAILED: $what"; $global:bad++ } }
function Look { ('AASHHSvc', 'ALSSvc', 'AcerServiceSvc', 'AcerCCAgentSvis' | ForEach-Object { $s = Get-CimInstance Win32_Service -Filter "Name='$_'"; "$_ $($s.StartMode) $($s.State)" }) + "task $((Get-ScheduledTask PredatorHandheldLauncher).State)" -join ', ' }
function Switch-Acer($to) { (Start-Process $app "--acer $to" -Wait -PassThru).ExitCode }
foreach ($s in @('AASHHSvc', 'auto'), @('ALSSvc', 'demand'), @('AcerServiceSvc', 'delayed-auto'), @('AcerCCAgentSvis', 'auto')) { sc.exe create $s[0] binPath= "$dir\AtlasControl.Fans.exe" start= $s[1] | Out-Null }
Register-ScheduledTask PredatorHandheldLauncher -Action (New-ScheduledTaskAction -Execute cmd.exe -Argument '/c exit') -Trigger (New-ScheduledTaskTrigger -AtLogOn) | Out-Null
# Two of them at once isn't possible, because they would use the same line.
Start-Service AASHHSvc
$before = Look
Result ($before -eq 'AASHHSvc Auto Running, ALSSvc Manual Stopped, AcerServiceSvc Auto Stopped, AcerCCAgentSvis Auto Stopped, task Ready') "before: $before"
$code = Switch-Acer off; $now = Look
Result ($code -eq 0 -and $now -eq 'AASHHSvc Disabled Stopped, ALSSvc Disabled Stopped, AcerServiceSvc Disabled Stopped, AcerCCAgentSvis Auto Stopped, task Disabled') "off, code ${code}: $now"
# An update brings one back. Turning it off again must not forget the first state.
sc.exe config AASHHSvc start= demand | Out-Null
$code = Switch-Acer off; $now = Look
Result ($code -eq 0 -and $now -match 'AASHHSvc Disabled') "off again, code ${code}: $now"
Start-Process $app '--fans on' -Wait; Start-Process $app '--fans off' -Wait
Result (Test-Path HKLM:\SOFTWARE\AtlasControl\Acer) 'removing the fan service keeps the notes'
$code = Switch-Acer on; $now = Look
Result ($code -eq 0 -and $now -eq $before) "on, code ${code}: $now"
Result ((Get-ItemProperty HKLM:\SYSTEM\CurrentControlSet\Services\AcerServiceSvc).DelayedAutostart -eq 1) 'delayed start is back'
Result (-not (Test-Path HKLM:\SOFTWARE\AtlasControl\Acer)) 'no notes are left'
Stop-Service AASHHSvc
'AASHHSvc', 'ALSSvc', 'AcerServiceSvc', 'AcerCCAgentSvis' | ForEach-Object { sc.exe delete $_ | Out-Null }
Unregister-ScheduledTask PredatorHandheldLauncher -Confirm:$false
exit $global:bad
