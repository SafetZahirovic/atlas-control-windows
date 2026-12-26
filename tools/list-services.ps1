# Lists running Windows services with a mark, memory and processor time.
# Read-only: it changes nothing and sends nothing. The marks are explained in SERVICES.md.
$safe = @('Spooler','DiagTrack','MapsBroker','Fax','RetailDemo','WMPNetworkSvc','RpcLocator','SCardSvr','WalletService','workfolderssvc','MSiSCSI','SNMPTRAP')
$depends = @('WSearch','PhoneSvc','lfsvc','LanmanServer','TrkWks','PcaSvc','BcastDVRUserService','wisvc','WpcMonSvc','icssvc','RasMan','WbioSrvc','CDPSvc','stisvc')
$keep = @('SysMain','Audiosrv','AudioEndpointBuilder','WLANSVC','bthserv','Wcmsvc','NlaSvc','wuauserv','BITS','XblAuthManager','XblGameSave','XboxNetApiSvc','XboxGipSvc','AppXSVC','ClipSVC','LicenseManager','InstallService','wlidsvc','TokenBroker','SensorService','SensrSvc','TabletInputService','defragsvc','VSS','camsvc','NgcSvc','Themes','GamingServices','GamingServicesNet','WinDefend','mpssvc')

$services = @(Get-CimInstance Win32_Service -Filter "State='Running'")
$perProcess = $services | Group-Object ProcessId -AsHashTable -AsString
$processes = @{}
Get-Process | ForEach-Object { $processes[[int]$_.Id] = $_ }

$services | ForEach-Object {
    # Per-user services end in a random code, like CDPUserSvc_4f2a1
    $name = $_.Name -replace '_[0-9a-f]+$', ''
    $process = $processes[[int]$_.ProcessId]
    $mark = 'Not judged'
    if ($safe -contains $name) { $mark = 'Safe' }
    elseif ($depends -contains $name) { $mark = 'Depends' }
    elseif ($keep -contains $name) { $mark = 'Keep' }
    [pscustomobject]@{
        Mark       = $mark
        Service    = $name
        Name       = $_.DisplayName
        MemoryMB   = if ($process) { [math]::Round($process.PrivateMemorySize64 / 1MB, 1) }
        CpuSeconds = if ($process -and $null -ne $process.CPU) { [math]::Round($process.CPU, 1) }
        SharedWith = @($perProcess[[string]$_.ProcessId]).Count - 1
        Starts     = $_.StartMode
    }
} | Sort-Object MemoryMB -Descending | Format-Table -AutoSize | Out-String -Width 200
