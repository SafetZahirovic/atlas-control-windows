# Installs, uses and removes the fan service on a computer that is no Atlas, so no fan can change. Only for GitHub's computers.
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub' }
$app = "$PWD\out\AtlasControl\AtlasControl.exe"; $n = 'AtlasControlFans'; $folder = 'C:\Program Files\AtlasControl'
$global:bad = 0
function Result($ok, $what) { if ($ok) { "OK: $what" } else { "FAILED: $what"; $global:bad++ } }
function Id { (Get-CimInstance Win32_Service -Filter "Name='$n'").ProcessId }
function Ask($bytes) {
  $p = New-Object IO.Pipes.NamedPipeClientStream '.', 'AtlasControl.Fans', 'InOut'
  try { $p.Connect(3000); $p.Write($bytes, 0, 10); $a = New-Object byte[] 4; $got = $p.Read($a, 0, 4); "$got`: $($a -join ' ')" } catch { "error: $($_.Exception.InnerException.Message)" } finally { $p.Dispose() }
}

$q = Start-Process $app '--fans on' -Wait -PassThru
Result ($q.ExitCode -eq 0) "installed, code $($q.ExitCode)"
$s = Get-CimInstance Win32_Service -Filter "Name='$n'"
Result ($s.PathName -eq "`"$folder\AtlasControl.Fans.exe`"" -and $s.StartMode -eq 'Manual' -and $s.State -eq 'Stopped') "$($s.PathName), $($s.StartMode), $($s.State)"
Result ((sc.exe sdshow $n) -join '' -match 'A;;CCLCSWLOCRRCRP|A;;CCLCSWRPLOCRRC;;;IU') "people may start it: $((sc.exe sdshow $n) -join '')"
Start-Service $n; Start-Sleep 1
Result ((Get-Service $n).Status -eq 'Running') 'runs'
$r = Ask ([byte[]](3, 30, 30, 30, 30, 35, 45, 60, 75, 100)); Result ($r -eq '4: 0 1 0 0') "says it is not for this device: $r"
Start-Sleep 1
$r = Ask ([byte[]](1, 35, 50, 75, 100, 1, 35, 50, 75, 100)); Result ($r -notmatch '^4') "no answer to nonsense: $r"
Start-Sleep 1
$r = Ask ([byte[]](3, 30, 30, 30, 30, 35, 45, 60, 75, 100)); Result ($r -eq '4: 0 1 0 0') "still answers: $r"
"The service uses $([int]((Get-Process -Id (Id)).WorkingSet64 / 1MB)) MB, file $([math]::Round((Get-Item "$folder\AtlasControl.Fans.exe").Length / 1MB, 1)) MB"
$before = Id; Stop-Process -Id $before -Force; Start-Sleep 4
Result ((Id) -ne 0 -and (Id) -ne $before) 'starts again after a crash'
$q = Start-Process $app '--fans on' -Wait -PassThru
Result ($q.ExitCode -eq 0) "update while it runs, code $($q.ExitCode)"
Start-Service $n; Start-Sleep 24
Result ((Get-Service $n).Status -eq 'Stopped') 'stops by itself when nobody asks'
$q = Start-Process $app '--fans off' -Wait -PassThru
Result ($q.ExitCode -eq 0 -and -not (Get-Service $n -ErrorAction SilentlyContinue) -and -not (Test-Path $folder) -and -not (Test-Path HKLM:\SOFTWARE\AtlasControl)) "removed, nothing is left behind, code $($q.ExitCode)"
exit $global:bad
