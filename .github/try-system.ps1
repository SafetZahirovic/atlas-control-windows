# Tries Windows' own settings on a computer that is thrown away afterwards.
$app = "$PWD/out/AtlasControl/AtlasControl.exe"
function Run { param($most, [string[]]$words) $p = Start-Process $app -ArgumentList $words -PassThru; $null = $p.Handle; if (-not $p.WaitForExit($most * 1000)) { $p.Kill(); throw "It did not finish: $words" }; $p.ExitCode }
function Must { param($ok, $what) Write-Host "$(if ($ok) { 'OK' } else { $script:bad++; 'FAILED' }): $what" }
$bad = 0
$code = Run 400 '--system-try', "$PWD/system.txt"
Get-Content system.txt
Must ($code -eq 0) 'all of the above'

$location = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location'
if (-not (Test-Path $location)) { New-Item $location -Force | Out-Null }
Set-ItemProperty $location Value Deny
Must ((Run 30 '--location', 'on') -eq 0 -and (Get-ItemProperty $location).Value -eq 'Allow') 'location on'
Must ((Run 30 '--location', 'on') -eq 0) 'location on twice'
Must ((Run 30 '--location', 'off') -eq 0 -and (Get-ItemProperty $location).Value -eq 'Deny') 'location as before'
Must (-not (Test-Path 'HKLM:\SOFTWARE\AtlasControl')) 'no notes left'

$run = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'; $notes = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
Set-ItemProperty $run AtlasTry 'none'
Must ((Run 30 '--startup', 'off', 'All', 'AtlasTry') -eq 0 -and (Get-ItemProperty $notes).AtlasTry[0] -eq 3) 'startup app off'
Must ((Run 30 '--startup', 'on', 'All', 'AtlasTry') -eq 0 -and (Get-ItemProperty $notes).AtlasTry[0] -eq 2) 'startup app on'
Must ((Run 30 '--startup', 'off', 'All', 'NotThere') -ne 0) 'something unknown is refused'
Remove-ItemProperty $run AtlasTry
exit $bad
