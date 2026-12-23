<#
    WOTBO Defender engine.

    Phases:
      prepare  - export registry, record files/tasks, write journal
      apply    - stop services, take ownership, rename files, disable services,
                 drivers, tasks, policies, firewall, SmartScreen, SAC, Security UI
      restore  - reverse everything recorded in the journal
      verify   - write verify.ini with the real Defender state
      watchdog - remove safeboot if the safe-mode stage did not finish

    The script is ASCII-only on purpose: Windows PowerShell 5.1 reads a
    BOM-less file as ANSI.
#>
param(
    [ValidateSet('prepare', 'apply', 'restore', 'verify', 'watchdog', 'finalize')]
    [string]$Phase = 'verify',
    [string]$Root = '',
    [switch]$SafeMode
)

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Join-Path $env:ProgramData 'oixro\wotbo\defender'
}

$script:Root = $Root
$script:LogDir = Join-Path $Root 'logs'
$script:RegDir = Join-Path $Root 'reg'
$script:TaskDir = Join-Path $Root 'tasks'
$script:JournalPath = Join-Path $Root 'journal.json'
$script:StatePath = Join-Path $Root 'state.ini'
$script:VerifyPath = Join-Path $Root 'verify.ini'
$script:LogPath = Join-Path $script:LogDir ("{0}-{1}.log" -f $Phase, (Get-Date -Format 'yyyyMMdd-HHmmss'))
$script:PublicLog = Join-Path $env:WINDIR 'Temp\wotbo-defender.log'
$script:RunOnceKey = 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce'
$script:RunOnceValue = 'WotboDefenderStage'
$script:Desktop = Join-Path $env:PUBLIC 'Desktop'

$script:StageTask = '\WOTBO\DefenderStage'
$script:WatchdogTask = '\WOTBO\DefenderWatchdog'

New-Item -ItemType Directory -Force -Path $Root, $script:LogDir, $script:RegDir, $script:TaskDir | Out-Null

$script:TaskNames = @(
    'Microsoft\Windows\Windows Defender\Windows Defender Cache Maintenance',
    'Microsoft\Windows\Windows Defender\Windows Defender Cleanup',
    'Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan',
    'Microsoft\Windows\Windows Defender\Windows Defender Verification',
    'Microsoft\Windows\AppID\SmartScreenSpecific'
)

$script:FixedServices = @(
    'WinDefend',
    'WdNisSvc',
    'WdNisDrv',
    'WdBoot',
    'WdFilter',
    'Sense',
    'SgrmBroker',
    'SgrmAgent',
    'MDCoreSvc',
    'MpDefenderCoreService',
    'MsSecFlt',
    'MsSecCore',
    'MsSecWfp',
    'SecurityHealthService',
    'MpsSvc',
    'webthreatdefsvc'
)

function Write-Log([string]$Message) {
    $line = ('[{0}] {1}' -f (Get-Date -Format 'HH:mm:ss'), $Message)
    try { Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8 } catch { }
    try { Add-Content -LiteralPath $script:PublicLog -Value $line -Encoding UTF8 } catch { }
    Write-Host $line
}

function Write-State([string]$Stage, [string]$Result, [string]$Message) {
    $mode = 'fast'
    if ($SafeMode) { $mode = 'safemode' }
    $lines = @(
        ('stage=' + $Stage),
        ('result=' + $Result),
        ('message=' + (($Message -replace '[\r\n]+', ' '))),
        ('mode=' + $mode),
        ('phase=' + $Phase),
        ('updated=' + (Get-Date).ToString('o'))
    )
    try { Set-Content -LiteralPath $script:StatePath -Value $lines -Encoding ASCII } catch { }
}

function Exec([string]$FilePath, [string[]]$Arguments) {
    Write-Log ('exec: ' + $FilePath + ' ' + ($Arguments -join ' '))
    $output = & $FilePath @Arguments 2>&1
    if ($output) {
        $output | ForEach-Object { Write-Log ('  ' + [string]$_) }
    }
    return $LASTEXITCODE
}

function Test-RegKey([string]$Key) {
    & reg.exe query $Key 2>&1 | Out-Null
    return ($LASTEXITCODE -eq 0)
}

function Get-DefenderServiceNames {
    $names = New-Object System.Collections.Generic.List[string]
    foreach ($name in $script:FixedServices) { $names.Add($name) }
    try {
        Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Services' -ErrorAction SilentlyContinue |
            Where-Object { $_.PSChildName -like 'webthreatdefusersvc_*' } |
            ForEach-Object { $names.Add($_.PSChildName) }
    } catch { }
    return ($names | Select-Object -Unique)
}

function Get-DefenderDirectories {
    $list = New-Object System.Collections.Generic.List[string]
    $list.Add((Join-Path $env:ProgramFiles 'Windows Defender'))
    $list.Add((Join-Path $env:ProgramFiles 'Windows Defender Advanced Threat Protection'))
    $list.Add((Join-Path $env:ProgramData 'Microsoft\Windows Defender Advanced Threat Protection'))
    $list.Add((Join-Path $env:ProgramData 'Microsoft\Windows Security Health'))
    if (${env:ProgramFiles(x86)}) {
        $list.Add((Join-Path ${env:ProgramFiles(x86)} 'Windows Defender'))
    }
    $existing = @()
    foreach ($path in $list) {
        if ($path -and (Test-Path -LiteralPath $path)) { $existing += $path }
    }
    return ($existing | Select-Object -Unique)
}

function Get-RegistryTargets {
    return @(
        'HKLM\SOFTWARE\Microsoft\Windows Defender',
        'HKLM\SOFTWARE\Microsoft\Windows Defender Security Center',
        'HKLM\SOFTWARE\Microsoft\Windows Advanced Threat Protection',
        'HKLM\SOFTWARE\Microsoft\Windows Security Health',
        'HKLM\SOFTWARE\Policies\Microsoft\Windows Defender',
        'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run',
        'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run',
        'HKLM\SOFTWARE\Policies\Microsoft\Windows\System',
        'HKLM\SOFTWARE\Policies\Microsoft\MicrosoftEdge\PhishingFilter',
        'HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy',
        'HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy',
        'HKCR\*\shellex\ContextMenuHandlers\EPP',
        'HKCR\Directory\shellex\ContextMenuHandlers\EPP',
        'HKCR\Drive\shellex\ContextMenuHandlers\EPP'
    )
}

function New-Journal {
    $mode = 'fast'
    if ($SafeMode) { $mode = 'safemode' }
    return [pscustomobject]@{
        version   = 2
        createdAt = (Get-Date).ToString('o')
        stage     = 'prepared'
        mode      = $mode
        exports   = @()
        files     = @()
        tasks     = @()
        exclusions = @()
        values    = @()
        keys      = @()
        firewall  = $false
        heartbeat = (Get-Date).ToString('o')
    }
}

function Load-Journal {
    if (-not (Test-Path -LiteralPath $script:JournalPath)) { return $null }
    try {
        return (Get-Content -LiteralPath $script:JournalPath -Raw -Encoding UTF8 | ConvertFrom-Json)
    } catch {
        Write-Log ('journal read failed: ' + $_.Exception.Message)
        return $null
    }
}

function Save-Journal($Journal) {
    if (-not $Journal) { return }
    $Journal.heartbeat = (Get-Date).ToString('o')
    try {
        ($Journal | ConvertTo-Json -Depth 8) | Set-Content -LiteralPath $script:JournalPath -Encoding UTF8
    } catch {
        Write-Log ('journal write failed: ' + $_.Exception.Message)
    }
}

function Open-RegistryKey([string]$Key, [bool]$Writable) {
    if ([string]::IsNullOrWhiteSpace($Key)) { return $null }
    $parts = $Key -split '\\', 2
    $hive = $parts[0].ToUpperInvariant()
    $sub = ''
    if ($parts.Count -gt 1) { $sub = $parts[1] }

    switch ($hive) {
        'HKLM' { $base = [Microsoft.Win32.Registry]::LocalMachine }
        'HKEY_LOCAL_MACHINE' { $base = [Microsoft.Win32.Registry]::LocalMachine }
        'HKCR' { $base = [Microsoft.Win32.Registry]::ClassesRoot }
        'HKEY_CLASSES_ROOT' { $base = [Microsoft.Win32.Registry]::ClassesRoot }
        'HKCU' { $base = [Microsoft.Win32.Registry]::CurrentUser }
        'HKEY_CURRENT_USER' { $base = [Microsoft.Win32.Registry]::CurrentUser }
        'HKU' { $base = [Microsoft.Win32.Registry]::Users }
        'HKEY_USERS' { $base = [Microsoft.Win32.Registry]::Users }
        default { throw ('unsupported registry hive: ' + $hive) }
    }

    if ([string]::IsNullOrEmpty($sub)) { return $base }
    return $base.OpenSubKey($sub, $Writable)
}

function Ensure-RegistryKeySnapshot($Journal, [string]$Key) {
    if (-not ($Journal.PSObject.Properties.Name -contains 'keys')) {
        $Journal | Add-Member -NotePropertyName keys -NotePropertyValue @() -Force
    }
    foreach ($entry in @($Journal.keys)) {
        if ([string]::Equals([string]$entry.key, $Key, [System.StringComparison]::OrdinalIgnoreCase)) {
            return
        }
    }

    $exists = $false
    $keyObj = $null
    try {
        $keyObj = Open-RegistryKey $Key $false
        $exists = ($null -ne $keyObj)
    } catch {
    } finally {
        if ($keyObj) { $keyObj.Close() }
    }

    $Journal.keys += [pscustomobject]@{ key = $Key; existed = $exists }
}

function Snapshot-RegistryKey($Journal, [string]$Key) {
    Ensure-RegistryKeySnapshot $Journal $Key
}

function Snapshot-RegistryValue($Journal, [string]$Key, [string]$Name) {
    Ensure-RegistryKeySnapshot $Journal $Key
    if (-not ($Journal.PSObject.Properties.Name -contains 'values')) {
        $Journal | Add-Member -NotePropertyName values -NotePropertyValue @() -Force
    }
    foreach ($entry in @($Journal.values)) {
        if ([string]::Equals([string]$entry.key, $Key, [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$entry.name, $Name, [System.StringComparison]::OrdinalIgnoreCase)) {
            return
        }
    }

    $exists = $false
    $kind = ''
    $value = $null
    $keyObj = $null
    try {
        $keyObj = Open-RegistryKey $Key $false
        if ($keyObj) {
            foreach ($candidate in $keyObj.GetValueNames()) {
                if ([string]::Equals($candidate, $Name, [System.StringComparison]::OrdinalIgnoreCase)) {
                    $exists = $true
                    break
                }
            }
            if ($exists) {
                $kind = $keyObj.GetValueKind($Name).ToString()
                $raw = $keyObj.GetValue(
                    $Name,
                    $null,
                    [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                switch ($kind) {
                    'DWord' { $value = [int64]([int]$raw) }
                    'QWord' { $value = [int64]$raw }
                    'String' { $value = [string]$raw }
                    'ExpandString' { $value = [string]$raw }
                    'MultiString' { $value = @($raw) }
                    'Binary' { $value = [Convert]::ToBase64String([byte[]]$raw) }
                    default { $value = [string]$raw }
                }
            }
        }
    } catch {
        Write-Log ('value snapshot failed: ' + $Key + '\' + $Name + ' :: ' + $_.Exception.Message)
    } finally {
        if ($keyObj) { $keyObj.Close() }
    }

    $Journal.values += [pscustomobject]@{
        key     = $Key
        name    = $Name
        existed = $exists
        kind    = $kind
        value   = $value
    }
}

function Get-RegistryValueSnapshot($Journal, [string]$Key, [string]$Name) {
    if (-not ($Journal.PSObject.Properties.Name -contains 'values')) { return $null }
    foreach ($entry in @($Journal.values)) {
        if ([string]::Equals([string]$entry.key, $Key, [System.StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([string]$entry.name, $Name, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $entry
        }
    }
    return $null
}

function Backup-RegistryChanges($Journal) {
    $policy = 'HKLM\SOFTWARE\Policies\Microsoft\Windows Defender'
    Snapshot-RegistryKey $Journal $policy
    Snapshot-RegistryValue $Journal $policy 'DisableAntiSpyware'
    Snapshot-RegistryValue $Journal $policy 'DisableAntiVirus'

    $realtime = $policy + '\Real-Time Protection'
    Snapshot-RegistryKey $Journal $realtime
    foreach ($name in 'DisableRealtimeMonitoring', 'DisableBehaviorMonitoring', 'DisableOnAccessProtection', 'DisableScanOnRealtimeEnable') {
        Snapshot-RegistryValue $Journal $realtime $name
    }

    $spynet = $policy + '\Spynet'
    Snapshot-RegistryKey $Journal $spynet
    foreach ($name in 'SpynetReporting', 'SubmitSamplesConsent') {
        Snapshot-RegistryValue $Journal $spynet $name
    }

    Snapshot-RegistryValue $Journal 'HKLM\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen'
    Snapshot-RegistryValue $Journal 'HKLM\SOFTWARE\Policies\Microsoft\MicrosoftEdge\PhishingFilter' 'EnabledV9'
    Snapshot-RegistryValue $Journal 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled'
    Snapshot-RegistryValue $Journal 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' 'SecurityHealth'

    foreach ($service in Get-DefenderServiceNames) {
        $key = 'HKLM\SYSTEM\CurrentControlSet\Services\' + $service
        if (-not (Test-RegKey $key)) { continue }
        Snapshot-RegistryValue $Journal $key 'Start'
        Snapshot-RegistryValue $Journal $key 'LaunchProtected'
    }

    foreach ($profile in 'DomainProfile', 'StandardProfile', 'PublicProfile') {
        $key = 'HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\' + $profile
        if (-not (Test-RegKey $key)) { continue }
        Snapshot-RegistryValue $Journal $key 'EnableFirewall'
    }
}

function Backup-Registry($Journal) {
    $targets = @()
    $targets += Get-RegistryTargets
    foreach ($service in Get-DefenderServiceNames) {
        $targets += ('HKLM\SYSTEM\CurrentControlSet\Services\' + $service)
    }

    $index = 0
    foreach ($key in $targets) {
        $index++
        $exists = Test-RegKey $key
        $exportOk = $false
        $file = Join-Path $script:RegDir ('{0:D3}.reg' -f $index)
        if ($exists) {
            $code = Exec 'reg.exe' @('export', $key, $file, '/y')
            $exportOk = ($code -eq 0) -and (Test-Path -LiteralPath $file) -and ((Get-Item -LiteralPath $file).Length -gt 0)
            if (-not $exportOk) {
                Write-Log ('registry export FAILED: ' + $key + ' code=' + [string]$code)
            }
        }
        $Journal.exports += [pscustomobject]@{
            key      = $key
            file     = $file
            existed  = $exists
            exportOk = $exportOk
        }
        Write-Log ('registry backup: ' + $key + ' exists=' + [string]$exists + ' exportOk=' + [string]$exportOk)
    }
}

function Backup-Files($Journal) {
    foreach ($path in Get-DefenderDirectories) {
        $owner = ''
        $ownerSid = ''
        $sddl = ''
        try {
            $acl = Get-Acl -LiteralPath $path
            $owner = $acl.Owner
            $sddl = $acl.Sddl
            $ownerSid = (New-Object System.Security.Principal.NTAccount($owner)).Translate([System.Security.Principal.SecurityIdentifier]).Value
        } catch { }

        $Journal.files += [pscustomobject]@{
            path     = $path
            bak      = ($path + '.wotbo_bak')
            owner    = $owner
            ownerSid = $ownerSid
            sddl     = $sddl
            renamed  = $false
        }
        Write-Log ('file backup: ' + $path + ' owner=' + $owner)
    }
}

function Backup-Tasks($Journal) {
    $index = 0
    foreach ($name in $script:TaskNames) {
        $index++
        $file = Join-Path $script:TaskDir ('{0:D3}.xml' -f $index)
        $exists = $false
        & schtasks.exe /query /tn $name /xml 2>$null | Out-File -LiteralPath $file -Encoding Unicode -Force
        if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $file)) {
            $exists = $true
        } else {
            Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        }
        $Journal.tasks += [pscustomobject]@{
            name    = $name
            file    = $file
            existed = $exists
            disabled = $false
        }
        Write-Log ('task backup: ' + $name + ' exists=' + $exists)
    }
}

function Add-DefenderExclusions($Journal) {
    $service = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
    if (-not $service -or $service.Status -ne 'Running') { return }
    $drive = $env:SystemDrive + '\'
    try {
        Add-MpPreference -ExclusionPath $drive -ErrorAction Stop
        $Journal.exclusions += [pscustomobject]@{ path = $drive }
        Save-Journal $Journal
        Write-Log ('exclusion added: ' + $drive)
    } catch {
        Write-Log ('exclusion failed: ' + $_.Exception.Message)
    }
}

function Stop-DefenderServices {
    $names = @('WdNisSvc', 'Sense', 'MDCoreSvc', 'MpDefenderCoreService', 'SecurityHealthService', 'WinDefend')
    foreach ($name in $names) {
        $service = Get-Service -Name $name -ErrorAction SilentlyContinue
        if (-not $service) { continue }
        if ($service.Status -eq 'Stopped') { continue }
        try {
            Stop-Service -Name $name -Force -ErrorAction Stop
            Write-Log ('stopped: ' + $name)
        } catch {
            Write-Log ('stop failed: ' + $name + ' :: ' + $_.Exception.Message)
        }
    }

    Start-Sleep -Milliseconds 500
    $winDefend = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
    if ($winDefend -and $winDefend.Status -ne 'Stopped') {
        Write-Log 'windefend is still running - tamper protection is active'
        return $false
    }
    return $true
}

function Protect-DefenderPath([string]$Path) {
    Write-Log ('taking ownership: ' + $Path)
    & takeown.exe /f $Path /r /d Y 2>&1 | ForEach-Object { Write-Log ('  ' + [string]$_) } | Out-Null
    & icacls.exe $Path /grant '*S-1-5-32-544:(OI)(CI)F' /t /c /q 2>&1 | ForEach-Object { Write-Log ('  ' + [string]$_) } | Out-Null
    try {
        $item = Get-Item -LiteralPath $Path -Force
        if ($item.Attributes -band [System.IO.FileAttributes]::ReadOnly) {
            $item.Attributes = ($item.Attributes -bxor [System.IO.FileAttributes]::ReadOnly)
        }
    } catch { }
}

function Rename-DefenderDirectories($Journal) {
    $ok = $true
    foreach ($entry in @($Journal.files)) {
        if (-not (Test-Path -LiteralPath $entry.path)) { continue }

        if (Test-Path -LiteralPath $entry.bak) {
            # Never delete an existing backup: it may be the only original copy.
            $ok = $false
            Write-Log ('rename refused, backup already exists: ' + $entry.bak)
            continue
        }

        try {
            # Rename-Item, а не Move-Item -Force: при существующей цели
            # Move-Item складывает папку внутрь неё и ломает дерево.
            Rename-Item -LiteralPath $entry.path -NewName (Split-Path -Leaf $entry.bak) -ErrorAction Stop
            $entry.renamed = $true
            Write-Log ('renamed: ' + $entry.path)
        } catch {
            $ok = $false
            Write-Log ('rename failed: ' + $entry.path + ' :: ' + $_.Exception.Message)
        }
    }
    return $ok
}

function Disable-DefenderServices {
    $ok = $true
    foreach ($name in Get-DefenderServiceNames) {
        $key = 'HKLM:\SYSTEM\CurrentControlSet\Services\' + $name
        if (-not (Test-Path -LiteralPath $key)) { continue }

        # sc config идёт через SCM и работает там, где прямой write в реестр
        # получает "access denied" (защищённые службы Defender).
        Exec 'sc.exe' @('config', $name, 'start=', 'disabled') | Out-Null

        $start = (Get-ItemProperty -LiteralPath $key -Name 'Start' -ErrorAction SilentlyContinue).Start
        if ($start -ne 4) {
            try {
                Set-ItemProperty -LiteralPath $key -Name 'Start' -Value 4 -Type DWord -Force -ErrorAction Stop
                $start = 4
            } catch { }
        }

        if ($start -eq 4) {
            $protected = Get-ItemProperty -LiteralPath $key -Name 'LaunchProtected' -ErrorAction SilentlyContinue
            if ($protected) {
                try {
                    Set-ItemProperty -LiteralPath $key -Name 'LaunchProtected' -Value 4 -Type DWord -Force -ErrorAction Stop
                } catch { }
            }
            Write-Log ('disabled service: ' + $name)
        } else {
            $ok = $false
            Write-Log ('service still enabled: ' + $name)
        }
    }
    return $ok
}

function Disable-DefenderTasks($Journal) {
    $ok = $true
    foreach ($entry in @($Journal.tasks)) {
        if (-not $entry.existed) { continue }
        if ($entry.PSObject.Properties.Name -contains 'disabled' -and $entry.disabled) { continue }
        $code = Exec 'schtasks.exe' @('/change', '/tn', $entry.name, '/disable')
        if ($code -eq 0) {
            $entry.disabled = $true
            Write-Log ('task disabled: ' + $entry.name)
        } else {
            $ok = $false
            Write-Log ('task disable failed: ' + $entry.name + ' code=' + [string]$code)
        }
    }
    return $ok
}

function Set-RegValue([string]$Key, [string]$Name, [object]$Value, [string]$Kind) {
    try {
        if (-not (Test-Path -LiteralPath $Key)) {
            New-Item -Path $Key -Force -ErrorAction Stop | Out-Null
        }
        New-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -PropertyType $Kind -Force -ErrorAction Stop | Out-Null
        Write-Log ('policy: ' + $Key + '\' + $Name + '=' + [string]$Value)
    } catch {
        Write-Log ('policy failed: ' + $Key + '\' + $Name + ' :: ' + $_.Exception.Message)
    }
}

function Apply-DefenderPolicies {
    $policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender'
    Set-RegValue $policy 'DisableAntiSpyware' 1 'DWord'
    Set-RegValue $policy 'DisableAntiVirus' 1 'DWord'

    $realtime = $policy + '\Real-Time Protection'
    Set-RegValue $realtime 'DisableRealtimeMonitoring' 1 'DWord'
    Set-RegValue $realtime 'DisableBehaviorMonitoring' 1 'DWord'
    Set-RegValue $realtime 'DisableOnAccessProtection' 1 'DWord'
    Set-RegValue $realtime 'DisableScanOnRealtimeEnable' 1 'DWord'

    $spynet = $policy + '\Spynet'
    Set-RegValue $spynet 'SpynetReporting' 0 'DWord'
    Set-RegValue $spynet 'SubmitSamplesConsent' 2 'DWord'

    Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen' 0 'DWord'
    Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\MicrosoftEdge\PhishingFilter' 'EnabledV9' 0 'DWord'
    Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled' 'Off' 'String'
}

function Disable-Firewall($Journal) {
    $ok = $true
    foreach ($profile in @('DomainProfile', 'StandardProfile', 'PublicProfile')) {
        $keyPath = 'HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\' + $profile
        $key = $null
        try {
            $key = Open-RegistryKey $keyPath $true
            if (-not $key) { throw 'firewall profile key is missing' }
            $key.SetValue('EnableFirewall', 0, [Microsoft.Win32.RegistryValueKind]::DWord)
            Write-Log ('firewall profile disabled: ' + $profile + ' EnableFirewall=0')
        } catch {
            $ok = $false
            Write-Log ('firewall profile disable failed: ' + $profile + ' :: ' + $_.Exception.Message)
        } finally {
            if ($key) { $key.Close() }
        }
    }

    # In safe mode MpsSvc is not running, so netsh cannot contact it. The
    # registry values above still disable the profiles after the reboot.
    $netshCode = Exec 'netsh.exe' @('advfirewall', 'set', 'allprofiles', 'state', 'off')
    if ($netshCode -ne 0) {
        Write-Log ('firewall live update failed: netsh exit=' + [string]$netshCode)
    }

    $Journal.firewall = $true
    Save-Journal $Journal
    if ($ok) {
        Write-Log 'firewall profiles disabled'
    } else {
        Write-Log 'firewall profile disable incomplete'
    }
    return $ok
}

function Remove-EppHandlers {
    foreach ($key in @(
            'HKCR\*\shellex\ContextMenuHandlers\EPP',
            'HKCR\Directory\shellex\ContextMenuHandlers\EPP',
            'HKCR\Drive\shellex\ContextMenuHandlers\EPP')) {
        if (Test-RegKey $key) {
            Exec 'reg.exe' @('delete', $key, '/f') | Out-Null
            Write-Log ('epp handler removed: ' + $key)
        }
    }
}

function Remove-SecurityHealthRun {
    $run = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
    try {
        if (Get-ItemProperty -LiteralPath $run -Name 'SecurityHealth' -ErrorAction SilentlyContinue) {
            Remove-ItemProperty -LiteralPath $run -Name 'SecurityHealth' -Force -ErrorAction Stop
            Write-Log 'security health run value removed'
        }
    } catch {
        Write-Log ('run value failed: ' + $_.Exception.Message)
    }
}

function Get-DefenderStatus {
    $status = [ordered]@{
        windefend = 'Absent'
        wdfilter  = 'Absent'
        mp        = 'unavailable'
        tamper    = ''
        antivirus = ''
        realtime  = ''
        amservice = ''
        processes = ''
    }

    $service = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
    if ($service) { $status.windefend = [string]$service.Status }

    $driver = Get-Service -Name 'WdFilter' -ErrorAction SilentlyContinue
    if ($driver) { $status.wdfilter = [string]$driver.Status }

    $processes = @(Get-Process -Name 'MsMpEng', 'MpDefenderCoreService', 'NisSrv', 'MsSense', 'SecurityHealthService' -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Name -Unique)
    $status.processes = ($processes -join ',')

    try {
        $mp = Get-CimInstance -Namespace 'root\Microsoft\Windows\Defender' -ClassName 'MSFT_MpComputerStatus' -ErrorAction Stop
        $status.mp = 'ok'
        try { $status.tamper = [string]([int]$mp.IsTamperProtected) } catch { }
        try { $status.antivirus = [string]([int]$mp.AntivirusEnabled) } catch { }
        try { $status.realtime = [string]([int]$mp.RealTimeProtectionEnabled) } catch { }
        try { $status.amservice = [string]([int]$mp.AMServiceEnabled) } catch { }
    } catch {
        $status.mp = 'unavailable'
    }

    return $status
}

function Write-VerifyFile($Status) {
    $lines = @()
    foreach ($key in $Status.Keys) {
        $lines += ($key + '=' + [string]$Status[$key])
    }
    try { Set-Content -LiteralPath $script:VerifyPath -Value $lines -Encoding ASCII } catch { }
}

function Register-ResultLauncher([string]$Mode) {
    $exe = ''
    $appPath = Join-Path $script:Root 'app-path.txt'
    if (Test-Path -LiteralPath $appPath) {
        $exe = (Get-Content -LiteralPath $appPath -Raw).Trim()
    }
    if (-not $exe -or -not (Test-Path -LiteralPath $exe)) {
        $exe = Join-Path $script:Root 'WotboDefender.exe'
    }
    if (-not (Test-Path -LiteralPath $exe)) {
        Write-Log 'result launcher: exe not found'
        return
    }

    try {
        Set-ItemProperty -LiteralPath ('Registry::' + $script:RunOnceKey) `
            -Name 'WotboDefenderResult' `
            -Value ('"' + $exe + '" --defender-result ' + $Mode) `
            -Type String -Force
        Write-Log ('result launcher registered: ' + $Mode)
    } catch {
        Write-Log ('result launcher failed: ' + $_.Exception.Message)
    }
}

function Remove-SafeBoot {
    Exec 'bcdedit.exe' @('/deletevalue', '{current}', 'safeboot') | Out-Null
    $enum = (& bcdedit.exe /enum '{current}' 2>&1 | Out-String)
    if ($enum -match '(?im)^\s*safeboot\s') {
        Write-Log 'safeboot flag is STILL PRESENT'
        return $false
    }
    Write-Log 'safeboot flag removed'
    return $true
}

function Remove-StageTasks {
    foreach ($name in @($script:StageTask, $script:WatchdogTask)) {
        Exec 'schtasks.exe' @('/delete', '/tn', $name, '/f') | Out-Null
    }
}

function Restore-WinDefendSafeBoot {
    $file = Join-Path $script:Root 'windefend-safeboot.txt'
    if (-not (Test-Path -LiteralPath $file)) { return }
    try {
        $root = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SYSTEM\CurrentControlSet\Control\SafeBoot', $true)
        if ($root) {
            foreach ($line in (Get-Content -LiteralPath $file -Encoding UTF8)) {
                $parts = $line -split '=', 2
                if ($parts.Count -ne 2) { continue }
                $group = $parts[0].Trim()
                if ($group -ne 'Minimal' -and $group -ne 'Network') { continue }
                $value = $parts[1]
                $sub = $group + '\WinDefend'
                if ($value -eq '__ABSENT__') {
                    try { $root.DeleteSubKeyTree($sub, $false) } catch { }
                } else {
                    $key = $root.CreateSubKey($sub)
                    if ($key) {
                        $key.SetValue('', $value)
                        $key.Close()
                    }
                }
            }
            $root.Close()
        }
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        Write-Log 'windefend safeboot entry restored'
    } catch {
        Write-Log ('windefend safeboot restore failed: ' + $_.Exception.Message)
    }
}

function Test-DefenderArmed {
    $undo = Join-Path $env:SystemDrive 'WOTBO-UNDO-SAFE-MODE.bat'
    if (Test-Path -LiteralPath $undo) { return $true }
    # service-phase.txt exists during any one-shot helper run (including a
    # normal-mode restore), so it is not an armed safe-mode marker here.
    & schtasks.exe /query /tn $script:StageTask 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { return $true }
    return $false
}

function Remove-ArmedHelpers {
    Restore-WinDefendSafeBoot

    try {
        Remove-ItemProperty -LiteralPath ('Registry::' + $script:RunOnceKey) -Name $script:RunOnceValue -Force -ErrorAction SilentlyContinue
        Write-Log 'runonce helper removed'
    } catch { }

    try {
        $winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
        $originalFile = Join-Path $script:Root 'userinit-original.txt'
        $loginRunner = Join-Path $script:Root 'wotbo-login.cmd'

        if (Test-Path -LiteralPath $originalFile) {
            $original = Get-Content -LiteralPath $originalFile -Raw
            Set-ItemProperty -LiteralPath $winlogon -Name 'Userinit' -Value $original -Type String -Force
            Remove-Item -LiteralPath $originalFile -Force -ErrorAction SilentlyContinue
            Write-Log 'userinit restored from backup'
        } else {
            $current = (Get-ItemProperty -LiteralPath $winlogon -Name 'Userinit' -ErrorAction Stop).Userinit
            if ($current -and $current.Contains(',' + $loginRunner)) {
                $cleaned = $current.Replace(',' + $loginRunner, '')
                Set-ItemProperty -LiteralPath $winlogon -Name 'Userinit' -Value $cleaned -Type String -Force
                Write-Log 'userinit hook removed'
            }
        }
    } catch {
        Write-Log ('userinit cleanup failed: ' + $_.Exception.Message)
    }

    try {
        Exec 'sc.exe' @('delete', 'WotboDefender') | Out-Null
        Remove-Item -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Minimal\WotboDefender' -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\WotboDefender' -Recurse -Force -ErrorAction SilentlyContinue
        foreach ($name in 'service-phase.txt', 'WotboDefender.exe') {
            $file = Join-Path $script:Root $name
            if (Test-Path -LiteralPath $file) {
                Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
            }
        }
        Write-Log 'service helper removed'
    } catch { }

    try {
        if (Test-Path -LiteralPath $script:Desktop) {
            Get-ChildItem -LiteralPath $script:Desktop -Filter 'WOTBO - *.cmd' -ErrorAction SilentlyContinue |
                ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }
            Write-Log 'desktop helpers removed'
        }
    } catch { }

    try {
        $undo = Join-Path $env:SystemDrive 'WOTBO-UNDO-SAFE-MODE.bat'
        if (Test-Path -LiteralPath $undo) {
            Remove-Item -LiteralPath $undo -Force -ErrorAction SilentlyContinue
            Write-Log 'undo bat removed'
        }
    } catch { }
}

function Test-SafeModeBoot {
    # BCD-флаг safeboot стоит и в обычной загрузке (он же взведён на следующую),
    # поэтому смотрим признак текущей загрузки, который создаёт только safe mode.
    if (Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Option') {
        return $true
    }
    return $false
}

function Invoke-Prepare {
    $journal = New-Journal
    Backup-Registry $journal
    Backup-Files $journal
    Backup-Tasks $journal
    Backup-RegistryChanges $journal
    Save-Journal $journal
    Write-State 'prepared' 'ok' 'backup complete'
    Write-Log 'prepare complete'
}

function Invoke-Apply {
    $journal = Load-Journal
    if (-not $journal) {
        Write-Log 'no journal, preparing now'
        Invoke-Prepare
        $journal = Load-Journal
    }
    if (-not $journal) {
        Write-State 'failed' 'error' 'journal is not available'
        return
    }

    Write-Log ('apply stage=' + $journal.stage + ' safeMode=' + [string]$SafeMode)

    if ($SafeMode -and -not (Test-SafeModeBoot)) {
        Write-Log 'safe mode was requested but the current boot is normal, skipping'
        if ($journal.stage -ne 'applied' -and $journal.stage -ne 'restored') {
            Write-State 'blocked' 'blocked' 'not booted in safe mode'
        }
        # Task Scheduler is unavailable in safe mode; finish disabling the
        # Defender tasks now that the normal boot is running.
        if ($journal.stage -eq 'applied') {
            if (Disable-DefenderTasks $journal) {
                Write-Log 'deferred defender tasks disabled after reboot'
            } else {
                Write-Log 'deferred defender task disable incomplete'
            }
            Save-Journal $journal
        }
        # Задача/служба могли остаться после аварийного завершения в safe mode.
        # В обычной загрузке они больше не нужны — снимаем хвосты и safeboot.
        Remove-SafeBoot | Out-Null
        Remove-StageTasks
        Remove-ArmedHelpers
        return
    }

    if ($journal.stage -eq 'applied' -and -not $SafeMode) {
        Write-Log 'already applied'
        return
    }

    Write-State 'applying' 'ok' 'started'
    Add-DefenderExclusions $journal

    if (-not $SafeMode) {
        if (-not (Stop-DefenderServices)) {
            Save-Journal $journal
            Write-State 'blocked' 'blocked' 'windefend is protected by tamper protection'
            return
        }
    } else {
        # В safe mode службы обычно не запущены, но SecurityHealth/MDCoreSvc
        # могут работать и возвращать Defender в строй — гасим их.
        foreach ($name in @('SecurityHealthService', 'Sense', 'MDCoreSvc', 'WinDefend')) {
            $service = Get-Service -Name $name -ErrorAction SilentlyContinue
            if ($service -and $service.Status -ne 'Stopped') {
                Exec 'sc.exe' @('stop', $name) | Out-Null
            }
        }
    }

    foreach ($path in @(Get-DefenderDirectories)) {
        Protect-DefenderPath $path
    }

    $renamed = Rename-DefenderDirectories $journal
    $services = Disable-DefenderServices
    if (-not $services) {
        Start-Sleep -Seconds 4
        $services = Disable-DefenderServices
    }
    $tasksOk = Disable-DefenderTasks $journal
    if (-not $tasksOk) {
        Write-Log 'defender task disable incomplete; if Task Scheduler is unavailable it will be retried after reboot'
    }
    Apply-DefenderPolicies
    $firewallOk = Disable-Firewall $journal
    Remove-EppHandlers
    Remove-SecurityHealthRun

    Save-Journal $journal

    if (-not $renamed -or -not $services -or -not $firewallOk) {
        Save-Journal $journal
        if (-not $SafeMode) {
            Write-State 'blocked' 'blocked' 'files or services are locked'
            return
        }

        # Safe mode stage failed: do not claim success.
        Write-State 'failed' 'error' 'files or services are locked in safe mode'
        if (Remove-SafeBoot) {
            if ($tasksOk) { Remove-StageTasks }
            Remove-ArmedHelpers
        }
        Register-ResultLauncher 'apply'
        Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: Defender changes failed, rebooting') | Out-Null
        return
    }

    $journal.stage = 'applied'
    Save-Journal $journal
    Write-State 'applied' 'ok' 'defender disabled'

    if ($SafeMode) {
        if (-not (Remove-SafeBoot)) {
            Write-State 'failed' 'error' 'could not clear safeboot flag'
            return
        }
        Remove-ArmedHelpers
        if ($tasksOk) {
            Remove-StageTasks
        } else {
            Write-Log 'stage task kept for normal-mode defender task cleanup'
        }
        Register-ResultLauncher 'apply'
        Write-Log 'rebooting to normal mode'
        Start-Sleep -Seconds 2
        Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: Defender disabled, rebooting') | Out-Null
    } else {
        Remove-ArmedHelpers
    }
}

function Restore-DefenderAcl($Entry) {
    if (-not (Test-Path -LiteralPath $Entry.path)) { return $true }

    if ($Entry.sddl) {
        try {
            $current = Get-Acl -LiteralPath $Entry.path
            $sameSddl = [string]::Equals(
                [string]$current.Sddl,
                [string]$Entry.sddl,
                [System.StringComparison]::OrdinalIgnoreCase)
            $sameOwner = $true
            if ($Entry.ownerSid) {
                try {
                    $currentOwnerSid = (New-Object System.Security.Principal.NTAccount(
                        $current.Owner)).Translate(
                        [System.Security.Principal.SecurityIdentifier]).Value
                    $sameOwner = [string]::Equals(
                        [string]$currentOwnerSid,
                        [string]$Entry.ownerSid,
                        [System.StringComparison]::OrdinalIgnoreCase)
                } catch {
                    $sameOwner = $false
                }
            }
            if ($sameSddl -and $sameOwner) {
                Write-Log ('acl already restored: ' + $Entry.path)
                return $true
            }
        } catch {
        }
    }

    $ok = $true
    if ($Entry.ownerSid) {
        & icacls.exe $Entry.path /setowner ('*' + $Entry.ownerSid) /t /c /q 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) {
            $ok = $false
            Write-Log ('acl owner restore failed: ' + $Entry.path + ' code=' + [string]$LASTEXITCODE)
        }
    }
    if ($Entry.sddl) {
        try {
            $sd = New-Object System.Security.AccessControl.DirectorySecurity
            $sd.SetSecurityDescriptorSddlForm([string]$Entry.sddl)
            Set-Acl -LiteralPath $Entry.path -AclObject $sd -ErrorAction Stop
            Write-Log ('acl restored: ' + $Entry.path)
        } catch {
            $ok = $false
            Write-Log ('acl restore failed: ' + $Entry.path + ' :: ' + $_.Exception.Message)
        }
    }
    return $ok
}

function Restore-DefenderDirectories($Journal) {
    $ok = $true
    foreach ($entry in @($Journal.files)) {
        # Restore owner/ACL even if the directory was not renamed.
        if (-not $entry.renamed) {
            if (-not (Restore-DefenderAcl $entry)) { $ok = $false }
            continue
        }

        $targetExists = Test-Path -LiteralPath $entry.path
        $backupExists = Test-Path -LiteralPath $entry.bak
        if (-not $backupExists) {
            if ($targetExists) {
                # A previous restore already moved the directory back but did
                # not save the journal before failing later.
                Write-Log ('already restored path: ' + $entry.path)
                if (-not (Restore-DefenderAcl $entry)) { $ok = $false }
                $entry.renamed = $false
                Save-Journal $Journal
                continue
            }
            Write-Log ('restore failed, backup missing: ' + $entry.bak)
            $ok = $false
            continue
        }

        try {
            if ($targetExists) {
                $items = @(Get-ChildItem -LiteralPath $entry.path -Force -ErrorAction SilentlyContinue)
                if ($items.Count -gt 0) {
                    # Do not delete a non-empty folder: move it aside.
                    $conflict = (Split-Path -Leaf $entry.path) + '.conflict-' + (Get-Date -Format 'yyyyMMddHHmmss')
                    Rename-Item -LiteralPath $entry.path -NewName $conflict -ErrorAction SilentlyContinue
                    Write-Log ('conflict dir kept: ' + $conflict)
                } else {
                    Remove-Item -LiteralPath $entry.path -Recurse -Force -ErrorAction SilentlyContinue
                }
            }

            Rename-Item -LiteralPath $entry.bak -NewName (Split-Path -Leaf $entry.path) -ErrorAction Stop
            Write-Log ('restored path: ' + $entry.path)
            $entry.renamed = $false
            Save-Journal $Journal
            if (-not (Restore-DefenderAcl $entry)) { $ok = $false }
        } catch {
            $ok = $false
            Write-Log ('restore path failed: ' + $entry.path + ' :: ' + $_.Exception.Message)
        }
    }
    return $ok
}

function Get-RegExportShape([string]$File) {
    $shape = @{}
    $key = $null
    foreach ($line in Get-Content -LiteralPath $File) {
        if ($line -match '^\[(.+)\]$') {
            $key = $Matches[1]
            if (-not $shape.ContainsKey($key)) { $shape[$key] = @() }
            continue
        }
        if (-not $key) { continue }
        if ($line -match '^"([^"]*)"=') {
            $shape[$key] = @($shape[$key]) + $Matches[1]
        } elseif ($line -match '^@=') {
            $shape[$key] = @($shape[$key]) + ''
        }
    }
    return $shape
}

function Remove-ExtraRegistryData($Shape) {
    foreach ($key in $Shape.Keys) {
        $path = 'Registry::' + $key
        if (-not (Test-Path -LiteralPath $path)) { continue }

        $allowed = @($Shape[$key])
        $item = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
        if ($item) {
            foreach ($name in $item.GetValueNames()) {
                if ($allowed -notcontains $name) {
                    Remove-ItemProperty -LiteralPath $path -Name $name -Force -ErrorAction SilentlyContinue
                }
            }
        }

        foreach ($sub in Get-ChildItem -LiteralPath $path -ErrorAction SilentlyContinue) {
            $full = $key + '\' + $sub.PSChildName
            if (-not $Shape.ContainsKey($full)) {
                Remove-Item -LiteralPath $sub.PSPath -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }
}

function Convert-SnapshotValue($Entry) {
    switch ([string]$Entry.kind) {
        'DWord' { return [int]([int64]$Entry.value) }
        'QWord' { return [int64]$Entry.value }
        'String' { return [string]$Entry.value }
        'ExpandString' { return [string]$Entry.value }
        'MultiString' { return [string[]]@($Entry.value) }
        'Binary' { return [Convert]::FromBase64String([string]$Entry.value) }
        default { return $Entry.value }
    }
}

function Restore-RegistryValues($Journal) {
    $ok = $true
    $entries = @()
    if ($Journal.PSObject.Properties.Name -contains 'values') {
        $entries = @($Journal.values)
    }
    if ($entries.Count -eq 0) { return $true }

    foreach ($entry in $entries) {
        $key = $null
        try {
            $key = Open-RegistryKey ([string]$entry.key) $true
            if (-not $key) {
                if ($entry.existed) {
                    if ([string]$entry.key -match '\\Services\\webthreatdefusersvc_[^\\]+$') {
                        Write-Log ('dynamic service key absent, skipped: ' + $entry.key)
                        continue
                    }
                    throw 'registry key is missing'
                }
                continue
            }

            $hasValue = $false
            foreach ($candidate in $key.GetValueNames()) {
                if ([string]::Equals($candidate, [string]$entry.name, [System.StringComparison]::OrdinalIgnoreCase)) {
                    $hasValue = $true
                    break
                }
            }

            if ($entry.existed) {
                $kind = [Microsoft.Win32.RegistryValueKind]$entry.kind
                $value = Convert-SnapshotValue $entry
                $key.SetValue([string]$entry.name, $value, $kind)
                Write-Log ('registry value restored: ' + $entry.key + '\' + $entry.name)
            } elseif ($hasValue) {
                $key.DeleteValue([string]$entry.name, $false)
                Write-Log ('registry value removed: ' + $entry.key + '\' + $entry.name)
            }
        } catch {
            $ok = $false
            Write-Log ('registry value restore failed: ' + $entry.key + '\' + $entry.name + ' :: ' + $_.Exception.Message)
        } finally {
            if ($key) { $key.Close() }
        }
    }

    $keys = @()
    if ($Journal.PSObject.Properties.Name -contains 'keys') {
        $keys = @($Journal.keys)
    }
    $keys = $keys | Sort-Object { ([string]$_.key).Length } -Descending
    foreach ($entry in $keys) {
        if ($entry.existed) { continue }
        $path = 'Registry::' + [string]$entry.key
        try {
            if (Test-Path -LiteralPath $path) {
                Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop
                Write-Log ('registry key removed: ' + $entry.key)
            }
        } catch {
            $ok = $false
            Write-Log ('registry key remove failed: ' + $entry.key + ' :: ' + $_.Exception.Message)
        }
    }

    return $ok
}

function Restore-ServiceStartSettings($Journal) {
    if (-not ($Journal.PSObject.Properties.Name -contains 'values')) { return }
    foreach ($entry in @($Journal.values)) {
        if (-not $entry.existed) { continue }
        if (-not [string]::Equals([string]$entry.name, 'Start', [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        $key = [string]$entry.key
        $prefix = 'HKLM\SYSTEM\CurrentControlSet\Services\'
        if (-not $key.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        $service = $key.Substring($prefix.Length)
        if ($service.Contains('\')) { continue }

        $start = 0
        try { $start = [int]([int64]$entry.value) } catch { continue }
        $scStart = ''
        switch ($start) {
            0 { $scStart = 'boot' }
            1 { $scStart = 'system' }
            2 { $scStart = 'auto' }
            3 { $scStart = 'demand' }
            4 { $scStart = 'disabled' }
        }
        if ($scStart) {
            $code = Exec 'sc.exe' @('config', $service, 'start=', $scStart)
            if ($code -ne 0) {
                Write-Log ('service start type live update skipped, will apply after reboot: ' + $service)
            }
        }
    }
}

function Test-ExportKeyNeeded($Journal, [string]$Key, [bool]$IsNewJournal) {
    if ($Key -match '\\shellex\\ContextMenuHandlers\\EPP$') { return $true }
    if ($IsNewJournal) { return $false }

    if ([string]::Equals($Key, 'HKLM\SOFTWARE\Policies\Microsoft\Windows Defender', [System.StringComparison]::OrdinalIgnoreCase)) { return $true }
    if ([string]::Equals($Key, 'HKLM\SOFTWARE\Policies\Microsoft\Windows\System', [System.StringComparison]::OrdinalIgnoreCase)) { return $true }
    if ([string]::Equals($Key, 'HKLM\SOFTWARE\Policies\Microsoft\MicrosoftEdge\PhishingFilter', [System.StringComparison]::OrdinalIgnoreCase)) { return $true }
    if ([string]::Equals($Key, 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run', [System.StringComparison]::OrdinalIgnoreCase)) { return $true }
    return $false
}

function Read-RegistryDword([string]$Key, [string]$Name) {
    $regKey = $null
    try {
        $regKey = Open-RegistryKey $Key $false
        if (-not $regKey) { return $null }
        foreach ($candidate in $regKey.GetValueNames()) {
            if ([string]::Equals($candidate, $Name, [System.StringComparison]::OrdinalIgnoreCase)) {
                return [int]$regKey.GetValue($Name)
            }
        }
    } catch {
    } finally {
        if ($regKey) { $regKey.Close() }
    }
    return $null
}

function Get-RegExportDword([string]$File, [string]$Name) {
    foreach ($line in Get-Content -LiteralPath $File) {
        if ($line -match ('^"' + [regex]::Escape($Name) + '"=dword:([0-9a-fA-F]+)')) {
            return [int64][Convert]::ToInt64($Matches[1], 16)
        }
    }
    return $null
}

function Set-RegistryDword([string]$Key, [string]$Name, [int]$Value) {
    $regKey = $null
    try {
        $regKey = Open-RegistryKey $Key $true
        if (-not $regKey) { throw 'registry key is missing' }
        $regKey.SetValue($Name, [int]$Value, [Microsoft.Win32.RegistryValueKind]::DWord)
    } finally {
        if ($regKey) { $regKey.Close() }
    }
}

function Restore-LegacyServiceSettings($Journal) {
    $hasSnapshots = ($Journal.PSObject.Properties.Name -contains 'values') -and (@($Journal.values).Count -gt 0)
    if ($hasSnapshots) { return $true }

    $ok = $true
    $prefix = 'HKLM\SYSTEM\CurrentControlSet\Services\'
    foreach ($entry in @($Journal.exports)) {
        $key = [string]$entry.key
        if ($key -notmatch '^HKLM\\SYSTEM\\CurrentControlSet\\Services\\[^\\]+$') { continue }
        if (-not $entry.existed) { continue }
        if (-not $entry.exportOk -or -not (Test-Path -LiteralPath $entry.file)) {
            $ok = $false
            Write-Log ('legacy service export missing: ' + $key)
            continue
        }

        $service = $key.Substring($prefix.Length)
        $start = Get-RegExportDword $entry.file 'Start'
        if ($null -ne $start) {
            $desiredStart = [int]$start
            $currentStart = Read-RegistryDword $key 'Start'
            if ($null -eq $currentStart -or $currentStart -ne $desiredStart) {
                try {
                    Set-RegistryDword $key 'Start' $desiredStart
                } catch {
                    $ok = $false
                    Write-Log ('legacy service start registry failed: ' + $service + ' :: ' + $_.Exception.Message)
                }
                $scStart = ''
                switch ($desiredStart) {
                    0 { $scStart = 'boot' }
                    1 { $scStart = 'system' }
                    2 { $scStart = 'auto' }
                    3 { $scStart = 'demand' }
                    4 { $scStart = 'disabled' }
                }
                if ($scStart) {
                    $code = Exec 'sc.exe' @('config', $service, 'start=', $scStart)
                    if ($code -ne 0) {
                        $ok = $false
                        Write-Log ('legacy service start type failed: ' + $service + ' code=' + [string]$code)
                    }
                }
                Write-Log ('legacy service start restored: ' + $service + ' start=' + [string]$desiredStart)
            }
        }

        $launchProtected = Get-RegExportDword $entry.file 'LaunchProtected'
        if ($null -ne $launchProtected) {
            $desiredProtected = [int]$launchProtected
            $currentProtected = Read-RegistryDword $key 'LaunchProtected'
            if ($null -eq $currentProtected -or $currentProtected -ne $desiredProtected) {
                try {
                    Set-RegistryDword $key 'LaunchProtected' $desiredProtected
                    Write-Log ('legacy service LaunchProtected restored: ' + $service + '=' + [string]$desiredProtected)
                } catch {
                    $ok = $false
                    Write-Log ('legacy service LaunchProtected failed: ' + $service + ' :: ' + $_.Exception.Message)
                }
            }
        }
    }
    return $ok
}

function Restore-RegistryExports($Journal) {
    $ok = $true
    $hasSnapshots = ($Journal.PSObject.Properties.Name -contains 'values') -and (@($Journal.values).Count -gt 0)
    $exports = @($Journal.exports)
    for ($i = $exports.Count - 1; $i -ge 0; $i--) {
        $entry = $exports[$i]
        if (-not (Test-ExportKeyNeeded $Journal ([string]$entry.key) $hasSnapshots)) {
            continue
        }

        if (-not $entry.existed) {
            if (Test-RegKey $entry.key) {
                $code = Exec 'reg.exe' @('delete', $entry.key, '/f')
                if ($code -ne 0) {
                    $ok = $false
                    Write-Log ('delete created key failed: ' + $entry.key)
                }
            }
            continue
        }

        $hasExportFlag = $entry.PSObject.Properties.Name -contains 'exportOk'
        if ($hasExportFlag -and -not $entry.exportOk) {
            $ok = $false
            Write-Log ('registry restore failed, export was not created: ' + $entry.key)
            continue
        }

        if (-not (Test-Path -LiteralPath $entry.file)) {
            $ok = $false
            Write-Log ('export missing: ' + $entry.file)
            continue
        }

        # Import only restores the backed-up values; Delete-ExtraRegistryData
        # (legacy journals) or the value snapshots (new journals) remove what
        # was added after the backup.
        $code = Exec 'reg.exe' @('import', $entry.file)
        if ($code -ne 0) {
            $ok = $false
            Write-Log ('registry import failed: ' + $entry.key + ' code=' + [string]$code)
        }
    }
    return $ok
}

function Find-ExportEntry($Journal, [string]$Key) {
    foreach ($entry in @($Journal.exports)) {
        if ([string]::Equals([string]$entry.key, $Key, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $entry
        }
    }
    return $null
}

function Restore-LegacyRegistryExtras($Journal) {
    $hasSnapshots = ($Journal.PSObject.Properties.Name -contains 'values') -and (@($Journal.values).Count -gt 0)
    if ($hasSnapshots) { return $true }

    $ok = $true
    foreach ($key in @(
            'HKLM\SOFTWARE\Policies\Microsoft\Windows Defender',
            'HKLM\SOFTWARE\Policies\Microsoft\MicrosoftEdge\PhishingFilter')) {
        $entry = Find-ExportEntry $Journal $key
        if (-not $entry) { continue }
        if (-not $entry.existed) {
            if (Test-RegKey $key) {
                $code = Exec 'reg.exe' @('delete', $key, '/f')
                if ($code -ne 0) {
                    $ok = $false
                    Write-Log ('legacy key delete failed: ' + $key)
                }
            }
            continue
        }
        if (-not $entry.exportOk -or -not (Test-Path -LiteralPath $entry.file)) {
            $ok = $false
            Write-Log ('legacy policy restore missing export: ' + $key)
            continue
        }

        try {
            $shape = Get-RegExportShape $entry.file
            Remove-ExtraRegistryData $shape
            Write-Log ('legacy policy extras removed: ' + $key)
        } catch {
            $ok = $false
            Write-Log ('legacy policy cleanup failed: ' + $key + ' :: ' + $_.Exception.Message)
        }
    }

    $systemKey = 'HKLM\SOFTWARE\Policies\Microsoft\Windows\System'
    $systemEntry = Find-ExportEntry $Journal $systemKey
    if ($systemEntry -and $systemEntry.existed -and $systemEntry.exportOk -and (Test-Path -LiteralPath $systemEntry.file)) {
        try {
            $shape = Get-RegExportShape $systemEntry.file
            $allowed = @()
            if ($shape.ContainsKey($systemKey)) { $allowed = @($shape[$systemKey]) }
            if ($allowed -notcontains 'EnableSmartScreen') {
                $path = 'Registry::' + $systemKey
                if (Test-Path -LiteralPath $path) {
                    Remove-ItemProperty -LiteralPath $path -Name 'EnableSmartScreen' -Force -ErrorAction SilentlyContinue
                    Write-Log 'legacy policy removed: EnableSmartScreen'
                }
            }
        } catch {
            $ok = $false
            Write-Log ('legacy shared policy cleanup failed: ' + $_.Exception.Message)
        }
    }

    $explorerKey = 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer'
    $keyObj = $null
    try {
        $keyObj = Open-RegistryKey $explorerKey $true
        if ($keyObj) {
            $names = @($keyObj.GetValueNames())
            if ($names -contains 'SmartScreenEnabled') {
                $current = [string]$keyObj.GetValue('SmartScreenEnabled', '')
                if ([string]::Equals($current, 'Off', [System.StringComparison]::OrdinalIgnoreCase)) {
                    $keyObj.DeleteValue('SmartScreenEnabled', $false)
                    Write-Log 'legacy policy removed: Explorer SmartScreenEnabled'
                }
            }
        }
    } catch {
        $ok = $false
        Write-Log ('legacy Explorer policy cleanup failed: ' + $_.Exception.Message)
    } finally {
        if ($keyObj) { $keyObj.Close() }
    }

    return $ok
}

function Restore-Registry($Journal) {
    $ok = $true
    if (-not (Restore-RegistryExports $Journal)) { $ok = $false }
    if (-not (Restore-RegistryValues $Journal)) { $ok = $false }
    Restore-ServiceStartSettings $Journal
    if (-not (Restore-LegacyServiceSettings $Journal)) { $ok = $false }
    if (-not (Restore-LegacyRegistryExtras $Journal)) { $ok = $false }
    return $ok
}

function Ensure-ServiceRunning([string]$Name, [int]$TimeoutSeconds = 20) {
    $service = Get-Service -Name $Name -ErrorAction SilentlyContinue
    if (-not $service) { return $false }
    if ($service.Status -eq 'Running') { return $true }

    try {
        Start-Service -Name $Name -ErrorAction Stop
    } catch {
        Exec 'sc.exe' @('start', $Name) | Out-Null
    }

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
        $service = Get-Service -Name $Name -ErrorAction SilentlyContinue
        if ($service -and $service.Status -eq 'Running') { return $true }
    }

    Write-Log ('service did not start: ' + $Name)
    return $false
}

function Enable-DefenderTasks($Journal) {
    $ok = $true
    if (-not (Ensure-ServiceRunning 'Schedule' 20)) {
        Write-Log 'task scheduler service is unavailable'
        return $false
    }

    foreach ($entry in @($Journal.tasks)) {
        if (-not $entry.existed) { continue }
        $code = Exec 'schtasks.exe' @('/change', '/tn', $entry.name, '/enable')
        if ($code -ne 0) {
            $ok = $false
            Write-Log ('task enable failed: ' + $entry.name)
        }
    }
    return $ok
}

function Restore-FirewallState($Journal) {
    if (-not $Journal.firewall) { return $true }

    $ok = $true
    $profiles = @(
        @{ Name = 'domainprofile'; Registry = 'DomainProfile' },
        @{ Name = 'privateprofile'; Registry = 'StandardProfile' },
        @{ Name = 'publicprofile'; Registry = 'PublicProfile' }
    )

    $firewallServiceReady = Ensure-ServiceRunning 'MpsSvc' 20
    foreach ($profile in $profiles) {
        $keyPath = 'HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\' + $profile.Registry
        $snapshot = Get-RegistryValueSnapshot $Journal $keyPath 'EnableFirewall'
        $desired = $true
        if ($snapshot -and $snapshot.existed) {
            try { $desired = (([int64]$snapshot.value) -ne 0) } catch { $desired = $true }
        }
        $value = 0
        if ($desired) { $value = 1 }

        # Restore the stored profile state directly. This also works in safe
        # mode where MpsSvc is not running and after a reboot takes effect.
        $key = $null
        try {
            $key = Open-RegistryKey $keyPath $true
            if (-not $key) { throw 'firewall profile key is missing' }
            $key.SetValue('EnableFirewall', [int]$value, [Microsoft.Win32.RegistryValueKind]::DWord)
            Write-Log ('firewall profile restored: ' + $profile.Registry + ' EnableFirewall=' + [string]$value)
        } catch {
            $ok = $false
            Write-Log ('firewall registry restore failed: ' + $profile.Registry + ' :: ' + $_.Exception.Message)
        } finally {
            if ($key) { $key.Close() }
        }

        if ($firewallServiceReady) {
            $state = 'off'
            if ($desired) { $state = 'on' }
            $code = Exec 'netsh.exe' @('advfirewall', 'set', $profile.Name, 'state', $state)
            if ($code -ne 0) {
                Write-Log ('firewall live update failed: ' + $profile.Registry + ' state=' + $state + ' code=' + [string]$code)
            }
        }
    }

    return $ok
}

function Remove-DefenderExclusions($Journal) {
    $ok = $true
    foreach ($entry in @($Journal.exclusions)) {
        if ($entry.PSObject.Properties.Name -contains 'removed' -and $entry.removed) { continue }
        $removed = $false
        for ($i = 0; $i -lt 3 -and -not $removed; $i++) {
            try {
                Remove-MpPreference -ExclusionPath $entry.path -ErrorAction Stop
                $removed = $true
                Write-Log ('exclusion removed: ' + $entry.path)
            } catch {
                Start-Sleep -Milliseconds 300
            }
        }
        if ($removed) {
            $entry | Add-Member -NotePropertyName removed -NotePropertyValue $true -Force
            Save-Journal $Journal
        } else {
            $ok = $false
            Write-Log ('exclusion remove deferred: ' + $entry.path)
        }
    }
    return $ok
}

function Start-DefenderServices {
    foreach ($name in @('WinDefend', 'WdNisSvc', 'SecurityHealthService')) {
        $service = Get-Service -Name $name -ErrorAction SilentlyContinue
        if (-not $service) { continue }
        try {
            Start-Service -Name $name -ErrorAction Stop
            Write-Log ('started: ' + $name)
        } catch {
            Write-Log ('start failed: ' + $name + ' :: ' + $_.Exception.Message)
        }
    }
}

function Invoke-Restore {
    $journal = Load-Journal
    if (-not $journal) {
        Write-State 'failed' 'error' 'no journal to restore'
        return
    }

    if ($SafeMode -and -not (Test-SafeModeBoot)) {
        Write-Log 'safe mode was requested but the current boot is normal, skipping'
        if ($journal.stage -ne 'applied' -and $journal.stage -ne 'restored') {
            Write-State 'blocked' 'blocked' 'not booted in safe mode'
        }
        # Задача/служба могли остаться после аварийного завершения в safe mode.
        # В обычной загрузке они больше не нужны — снимаем хвосты и safeboot.
        Remove-SafeBoot | Out-Null
        Remove-StageTasks
        Remove-ArmedHelpers
        return
    }

    Write-Log ('restore stage=' + $journal.stage + ' safeMode=' + [string]$SafeMode)

    $wasArmed = $false
    if (-not $SafeMode) {
        $wasArmed = Test-DefenderArmed
    }

    if ($journal.stage -eq 'restored' -and -not $SafeMode) {
        Write-Log 'already restored'
        if ($wasArmed) {
            if (-not (Remove-SafeBoot)) {
                Write-State 'failed' 'error' 'could not clear safeboot flag after restore'
                return
            }
            Remove-StageTasks
            Remove-ArmedHelpers
        }
        return
    }

    Write-State 'restoring' 'ok' 'started'
    $errors = 0

    if (-not (Restore-DefenderDirectories $journal)) {
        $errors++
        Write-Log 'restore errors: defender directories'
    }
    if (-not (Restore-Registry $journal)) {
        $errors++
        Write-Log 'restore errors: registry'
    }
    if (-not (Enable-DefenderTasks $journal)) {
        if ($SafeMode) {
            # Task Scheduler may be unavailable in safe mode; finalize enables
            # the Defender tasks after the normal boot.
            Write-Log 'restore deferred: defender tasks will be enabled by finalize'
        } else {
            $errors++
            Write-Log 'restore errors: tasks'
        }
    }
    if (-not (Restore-FirewallState $journal)) {
        $errors++
        Write-Log 'restore errors: firewall'
    }

    Start-DefenderServices
    $exclusionsRestored = Remove-DefenderExclusions $journal
    if (-not $exclusionsRestored) {
        Write-Log 'restore deferred: exclusions will be removed by finalize'
    }

    if ($errors -gt 0) {
        Write-State 'failed' 'error' ('restore incomplete, errors=' + [string]$errors)
        if ($SafeMode) {
            if (Remove-SafeBoot) {
                Remove-StageTasks
            }
            Remove-ArmedHelpers
            Register-ResultLauncher 'restore'
            Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: Defender restore incomplete, rebooting') | Out-Null
        }
        return
    }

    $enginePath = Join-Path $env:ProgramFiles 'Windows Defender\MsMpEng.exe'
    if (-not (Test-Path -LiteralPath $enginePath)) {
        Write-Log ('WARNING: ' + $enginePath + ' is missing after restore')
    } else {
        Write-Log ('engine present: ' + $enginePath)
    }

    try {
        Set-MpPreference -DisableRealtimeMonitoring $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableBehaviorMonitoring $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableIOAVProtection $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableScriptScanning $false -ErrorAction SilentlyContinue
        Write-Log 'defender preferences re-enabled'
    } catch {
        Write-Log ('preference restore failed: ' + $_.Exception.Message)
    }

    if (-not $SafeMode) {
        Invoke-Verify
    }

    $journal.stage = 'restored'
    Save-Journal $journal
    Write-State 'restored' 'ok' 'defender restored'

    $winDefendService = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
    $needsReboot = (-not $winDefendService) -or ($winDefendService.Status -ne 'Running')

    if ($SafeMode) {
        if (-not (Remove-SafeBoot)) {
            Write-State 'failed' 'error' 'could not clear safeboot flag after restore'
            return
        }
        Remove-ArmedHelpers
        Remove-StageTasks
        $finalize = Join-Path $script:Root 'wotbo-finalize.cmd'
        if (Test-Path -LiteralPath $finalize) {
            Exec 'schtasks.exe' @('/create', '/tn', '\WOTBO\DefenderFinalize', '/tr', $finalize, '/sc', 'onstart', '/delay', '0001:00', '/ru', 'SYSTEM', '/f') | Out-Null
            Write-Log 'finalize task scheduled'
        }
        Register-ResultLauncher 'restore'
        Start-Sleep -Seconds 2
        Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: Defender restored, rebooting') | Out-Null
    } else {
        if ($wasArmed) {
            if (-not (Remove-SafeBoot)) {
                Write-State 'failed' 'error' 'could not clear safeboot flag after restore'
                return
            }
            Remove-StageTasks
        }
        Remove-ArmedHelpers
        if ($needsReboot -or -not $exclusionsRestored) {
            $finalize = Join-Path $script:Root 'wotbo-finalize.cmd'
            if (Test-Path -LiteralPath $finalize) {
                Exec 'schtasks.exe' @('/create', '/tn', '\WOTBO\DefenderFinalize', '/tr', $finalize, '/sc', 'onstart', '/delay', '0001:00', '/ru', 'SYSTEM', '/f') | Out-Null
                if ($needsReboot) {
                    Write-Log 'finalize task scheduled (reboot required to start Defender services)'
                } else {
                    Write-Log 'finalize task scheduled (exclusions will be removed after reboot)'
                }
            }
            if ($needsReboot) {
                Register-ResultLauncher 'restore'
                Write-Log 'restore complete: reboot required to start Defender services'
            }
        }
    }
}

function Invoke-Finalize {
    Write-Log 'finalize: waiting for windefend'
    $deadline = (Get-Date).AddMinutes(3)
    while ((Get-Date) -lt $deadline) {
        $service = Get-Service -Name 'WinDefend' -ErrorAction SilentlyContinue
        if ($service -and $service.Status -eq 'Running') {
            break
        }
        Start-Sleep -Seconds 5
    }

    $journal = Load-Journal
    if ($journal) {
        if (-not (Enable-DefenderTasks $journal)) {
            Write-Log 'finalize: task enable incomplete'
        }
        if (-not (Remove-DefenderExclusions $journal)) {
            Write-Log 'finalize: exclusions still present'
        }
    }

    try {
        Set-MpPreference -DisableRealtimeMonitoring $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableBehaviorMonitoring $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableIOAVProtection $false -ErrorAction SilentlyContinue
        Set-MpPreference -DisableScriptScanning $false -ErrorAction SilentlyContinue
        Write-Log 'finalize: preferences applied'
    } catch {
        Write-Log ('finalize preference failed: ' + $_.Exception.Message)
    }

    Start-Sleep -Seconds 10
    Invoke-Verify

    Exec 'schtasks.exe' @('/delete', '/tn', '\WOTBO\DefenderFinalize', '/f') | Out-Null
    Remove-Item -LiteralPath (Join-Path $script:Root 'wotbo-finalize.cmd') -Force -ErrorAction SilentlyContinue
    Write-Log 'finalize: done'
}

function Invoke-Verify {
    $status = Get-DefenderStatus
    Write-VerifyFile $status
    foreach ($key in $status.Keys) {
        Write-Log ('verify: ' + $key + '=' + [string]$status[$key])
    }
}

function Invoke-Watchdog {
    if (-not (Test-SafeModeBoot)) {
        Write-Log 'not a safe mode boot, watchdog does nothing'
        return
    }

    $journal = Load-Journal
    $stage = ''
    if ($journal) { $stage = [string]$journal.stage }

    Write-Log ('watchdog: stage=' + $stage + ' safe mode boot')
    Remove-SafeBoot
    Remove-StageTasks
    Remove-ArmedHelpers
    if ($stage -ne 'applied' -and $stage -ne 'restored') {
        Write-State 'failed' 'error' 'safe mode stage did not finish'
        Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: safe mode stage failed, rebooting') | Out-Null
    }
}

Write-Log ('phase=' + $Phase + ' safeMode=' + [string]$SafeMode + ' root=' + $Root)

$script:EngineMutex = $null
try {
    $script:EngineMutex = New-Object System.Threading.Mutex($false, 'Global\WOTBO-DefenderEngine')
} catch {
    try {
        $script:EngineMutex = New-Object System.Threading.Mutex($false, 'Local\WOTBO-DefenderEngine')
    } catch {
        $script:EngineMutex = $null
    }
}

function Enter-Engine {
    if (-not $script:EngineMutex) {
        return $true
    }

    try {
        if ($script:EngineMutex.WaitOne(0)) {
            return $true
        }
    } catch {
    }
    Write-Log 'another engine instance is running, skip'
    return $false
}

function Exit-Engine {
    if (-not $script:EngineMutex) { return }
    try { $script:EngineMutex.ReleaseMutex() } catch { }
}

try {
    switch ($Phase) {
        'prepare' { Invoke-Prepare }
        'apply' {
            if (Enter-Engine) {
                try { Invoke-Apply } finally { Exit-Engine }
            }
        }
        'restore' {
            if (Enter-Engine) {
                try { Invoke-Restore } finally { Exit-Engine }
            }
        }
        'verify' { Invoke-Verify }
        'watchdog' {
            if (Enter-Engine) {
                try { Invoke-Watchdog } finally { Exit-Engine }
            }
        }
        'finalize' {
            if (Enter-Engine) {
                try { Invoke-Finalize } finally { Exit-Engine }
            }
        }
    }
} catch {
    Write-Log ('fatal: ' + $_.Exception.Message)
    Write-State 'failed' 'error' $_.Exception.Message

    if ($SafeMode) {
        Remove-SafeBoot
        Remove-StageTasks
        Remove-ArmedHelpers
        Exec 'shutdown.exe' @('/r', '/t', '0', '/f', '/c', 'WOTBO: failed, rebooting to normal mode') | Out-Null
    }
}
