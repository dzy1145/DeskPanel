param(
    [ValidateSet('Scan', 'Block', 'Unblock', 'Status')]
    [string]$Action = 'Status',
    [string]$ScanFile = '',
    [string]$RequestFile = ''
)

$ErrorActionPreference = 'Stop'
$stateDir = Join-Path $env:LOCALAPPDATA 'DeskPanel'
$stateFile = Join-Path $stateDir 'wired-guard.json'
$logFile = Join-Path $stateDir 'wired-guard.log'

function Write-GuardLog([string]$message) {
    try {
        if (-not (Test-Path -LiteralPath $stateDir)) {
            New-Item -ItemType Directory -Force -Path $stateDir | Out-Null
        }
        Add-Content -LiteralPath $logFile -Encoding UTF8 -Value ("[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $message)
    } catch { }
}

function Test-IsAdmin {
    try {
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        $principal = New-Object Security.Principal.WindowsPrincipal($identity)
        return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch { return $false }
}

function Get-WiredAdapters {
    # Physical wired Ethernet only: exclude WAN Miniport, Kernel Debug, Wi-Fi Direct and VPN.
    # MediaType 802.3 = Ethernet; Wi-Fi is Native 802.11 and never matches.
    Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue |
        Where-Object {
            $_.HardwareInterface -eq $true -and
            $_.Virtual -eq $false -and
            ($_.MediaType -eq '802.3' -or $_.PhysicalMediaType -eq '802.3')
        }
}

function Convert-ToEntry($adapter) {
    return [pscustomobject]@{
        Guid        = [string]$adapter.InterfaceGuid
        Name        = [string]$adapter.Name
        Description = [string]$adapter.InterfaceDescription
    }
}

function Read-State {
    if (-not (Test-Path -LiteralPath $stateFile)) { return $null }
    try { return (Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

function Set-AdapterAdmin([string]$name, [string]$admin) {
    # Primary: NetAdapter cmdlets. Fallback: netsh (independent of CIM).
    try {
        if ($admin -eq 'disable') {
            Disable-NetAdapter -Name $name -Confirm:$false -ErrorAction Stop
        } else {
            Enable-NetAdapter -Name $name -Confirm:$false -ErrorAction Stop
        }
        return 'netadapter'
    } catch {
        $firstError = $_.Exception.Message
    }

    try {
        & netsh.exe interface set interface "name=$name" "admin=$admin" | Out-Null
        if ($LASTEXITCODE -eq 0) { return 'netsh' }
        Write-GuardLog ("netsh {0} failed: {1} (exit {2})" -f $admin, $name, $LASTEXITCODE)
    } catch {
        Write-GuardLog ("netsh {0} exception: {1} :: {2}" -f $admin, $name, $_.Exception.Message)
    }
    Write-GuardLog ("{0} failed: {1} :: {2}" -f $admin, $name, $firstError)
    return ''
}

try {
    if ($Action -eq 'Status') {
        if (Test-Path -LiteralPath $stateFile) { exit 10 }
        exit 0
    }

    if ($Action -eq 'Scan') {
        # Non-elevated scan: verified it sees the physical Realtek Ethernet adapter.
        if ([string]::IsNullOrWhiteSpace($ScanFile)) { exit 1 }
        $list = @()
        foreach ($a in @(Get-WiredAdapters | Where-Object { $_.AdminStatus -eq 'Up' })) {
            $list += Convert-ToEntry $a
        }
        [pscustomobject]@{ Adapters = @($list) } | ConvertTo-Json -Depth 5 |
            Set-Content -LiteralPath $ScanFile -Encoding UTF8
        Write-GuardLog ("Scan: found {0} enabled wired adapter(s)" -f $list.Count)
        if ($list.Count -eq 0) { exit 2 }
        exit 0
    }

    if (-not (Test-IsAdmin)) {
        Write-GuardLog ("{0}: requires administrator" -f $Action)
        exit 3
    }

    if ($Action -eq 'Block') {
        if ([string]::IsNullOrWhiteSpace($RequestFile) -or -not (Test-Path -LiteralPath $RequestFile)) {
            Write-GuardLog 'Block: request file missing'
            exit 2
        }
        try {
            $request = Get-Content -LiteralPath $RequestFile -Raw -Encoding UTF8 | ConvertFrom-Json
        } catch {
            Write-GuardLog ("Block: unreadable request :: {0}" -f $_.Exception.Message)
            exit 6
        }

        $targets = @($request.Adapters)
        Write-GuardLog ("Block: request has {0} adapter(s)" -f $targets.Count)
        if ($targets.Count -eq 0) { exit 2 }

        $blocked = @()
        foreach ($entry in $targets) {
            $name = [string]$entry.Name
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            $method = Set-AdapterAdmin $name 'disable'
            if ($method) {
                $blocked += $entry
                Write-GuardLog ("disabled wired adapter: {0} via {1}" -f $name, $method)
            }
        }

        if ($blocked.Count -eq 0) { exit 4 }

        [pscustomobject]@{
            Blocked  = $true
            At       = (Get-Date).ToString('o')
            Adapters = @($blocked)
        } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $stateFile -Encoding UTF8
        exit 0
    }

    if ($Action -eq 'Unblock') {
        if (-not (Test-Path -LiteralPath $stateFile)) {
            Write-GuardLog 'Unblock: no state file'
            exit 0
        }
        $state = Read-State
        if ($null -eq $state) {
            Write-GuardLog 'Unblock: unreadable state'
            Remove-Item -LiteralPath $stateFile -Force -ErrorAction SilentlyContinue
            exit 5
        }

        $remaining = @()
        foreach ($entry in @($state.Adapters)) {
            $name = [string]$entry.Name
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            $method = Set-AdapterAdmin $name 'enable'
            if ($method) {
                Write-GuardLog ("enabled wired adapter: {0} via {1}" -f $name, $method)
            } else {
                $remaining += $entry
            }
        }

        if ($remaining.Count -eq 0) {
            Remove-Item -LiteralPath $stateFile -Force -ErrorAction SilentlyContinue
            exit 0
        }

        $state.Adapters = @($remaining)
        $state | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $stateFile -Encoding UTF8
        exit 4
    }

    exit 1
} catch {
    Write-GuardLog ("{0}: fatal :: {1}" -f $Action, $_.Exception.Message)
    exit 1
}
