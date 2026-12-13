# Enables third-party Feed tabs in Windows 11 Widgets Board across regions.
# Always targets native 64-bit System32 (avoiding WOW64 redirection) and backs up .orig safely.
param([switch]$Restore)
$ErrorActionPreference = 'Stop'

$logDir = Join-Path $env:ProgramData 'KleiKodeshWidget'
$logFile = Join-Path $logDir 'policy-patch.log'
function Write-Log([string]$msg) {
    try {
        if (-not (Test-Path $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
        Add-Content -Path $logFile -Value ("$(Get-Date -Format 'HH:mm:ss') [policy] $msg") -ErrorAction SilentlyContinue
    } catch { }
}

$nativeSys32 = if (-not [Environment]::Is64BitProcess -and (Test-Path "$env:windir\Sysnative\cmd.exe")) {
    "$env:windir\Sysnative"
} else {
    "$env:windir\System32"
}

$Targets = @("$nativeSys32\IntegratedServicesRegionPolicySet.json")
$wowPolicy = "$env:windir\SysWOW64\IntegratedServicesRegionPolicySet.json"
if ((Test-Path $wowPolicy) -and ($wowPolicy -ne $Targets[0])) {
    $Targets += $wowPolicy
}

$Rules = @(
    '16d2b50e-fa7c-4bb1-ab17-01d766530b3b', # Third party feed is shown in Widgets
    '92ca7dcf-f422-4a4b-892e-7883a3ca8d70', # First party Widget feed can be disabled
    '3d0c862c-bfd8-4350-af2f-4c42884cc3a8'  # Use default web protocol for Widget links
)

function Get-RegionCodes {
    $codes = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    [void]$codes.Add('IL')
    [void]$codes.Add('US')

    try {
        Add-Type -Namespace KK -Name Geo -MemberDefinition '[DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern int GetGeoInfoW(int id, int type, System.Text.StringBuilder data, int len, ushort lang);' -ErrorAction SilentlyContinue
        $id = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\DeviceRegion' -ErrorAction SilentlyContinue).DeviceRegion
        if ($id) {
            $sb = [Text.StringBuilder]::new(8)
            if ([KK.Geo]::GetGeoInfoW([int]$id, 4, $sb, 8, 0) -gt 0 -and $sb.ToString() -match '^[A-Z]{2}$') {
                [void]$codes.Add($sb.ToString().ToUpperInvariant())
            }
        }
    } catch { }

    try {
        $geoName = (Get-ItemProperty 'HKCU:\Control Panel\International\Geo' -ErrorAction SilentlyContinue).Name
        if ($geoName -match '^[A-Za-z]{2}$') { [void]$codes.Add($geoName.ToUpperInvariant()) }
    } catch { }

    try {
        foreach ($sidKey in Get-ChildItem 'Registry::HKEY_USERS' -ErrorAction SilentlyContinue) {
            $g = (Get-ItemProperty (Join-Path $sidKey.PSPath 'Control Panel\International\Geo') -ErrorAction SilentlyContinue).Name
            if ($g -match '^[A-Za-z]{2}$') { [void]$codes.Add($g.ToUpperInvariant()) }
        }
    } catch { }

    try {
        $r = [System.Globalization.RegionInfo]::CurrentRegion.TwoLetterISORegionName
        if ($r -match '^[A-Za-z]{2}$') { [void]$codes.Add($r.ToUpperInvariant()) }
    } catch { }

    return @($codes)
}

function Unlock-SysFile($f) {
    if (-not (Test-Path $f)) { return }
    $ErrorActionPreference = 'Continue'
    takeown.exe /f $f /a 2>&1 | Out-Null
    icacls.exe $f /grant '*S-1-5-32-544:F' 2>&1 | Out-Null
}

function Lock-SysFile($f) {
    $ErrorActionPreference = 'Continue'
    if (Test-Path $f) { icacls.exe $f /setowner 'NT SERVICE\TrustedInstaller' 2>&1 | Out-Null }
}

if ($Restore) {
    foreach ($Policy in $Targets) {
        $orig = "$Policy.orig"
        if (-not (Test-Path $orig)) { continue }
        Unlock-SysFile $Policy; Unlock-SysFile $orig
        $old = "$Policy.kk-old"
        if (Test-Path $old) { Unlock-SysFile $old; Remove-Item $old -Force -ErrorAction SilentlyContinue }
        Rename-Item $Policy (Split-Path $old -Leaf)
        Rename-Item $orig (Split-Path $Policy -Leaf)
        Lock-SysFile $Policy
        Remove-Item $old -Force -ErrorAction SilentlyContinue
    }
    exit 0
}

$regionCodes = Get-RegionCodes
Write-Log "Patching targets=$($Targets -join ', ') regions=$($regionCodes -join ', ') is64=$([Environment]::Is64BitProcess)"
$anyChanged = $false

foreach ($Policy in $Targets) {
    if (-not (Test-Path $Policy)) {
        Write-Log "Missing policy file: $Policy"
        continue
    }

    $bytes = [IO.File]::ReadAllBytes($Policy)
    $bom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $text = [IO.File]::ReadAllText($Policy)
    $new = $text

    foreach ($g in $Rules) {
        $i = $new.IndexOf("{$g}", [StringComparison]::OrdinalIgnoreCase)
        if ($i -lt 0) { continue }
        $nextGuid = $new.IndexOf('"guid"', $i + 1)
        if ($nextGuid -lt 0) { $nextGuid = $new.Length }
        $block = $new.Substring($i, $nextGuid - $i)

        # Ensure defaultState is enabled so Feeds work regardless of regional lookup quirks
        $updatedBlock = [regex]::Replace($block, '"defaultState"\s*:\s*"disabled"', '"defaultState": "enabled"')

        # Add all detected region codes (+ IL, US) into conditions.region.enabled array
        $enIdx = $updatedBlock.IndexOf('"enabled"')
        if ($enIdx -ge 0) {
            $arrStart = $updatedBlock.IndexOf('[', $enIdx)
            $arrEnd = $updatedBlock.IndexOf(']', $arrStart)
            if ($arrStart -ge 0 -and $arrEnd -gt $arrStart) {
                $arrBody = $updatedBlock.Substring($arrStart, $arrEnd - $arrStart)
                $toAdd = @()
                foreach ($cc in $regionCodes) {
                    if ($arrBody -notmatch "`"$cc`"") { $toAdd += "`"$cc`"" }
                }
                if ($toAdd.Count -gt 0) {
                    $prefix = ($toAdd -join ', ') + ', '
                    $updatedBlock = $updatedBlock.Insert($arrStart + 1, $prefix)
                }
            }
        }

        if ($updatedBlock -ne $block) {
            $new = $new.Remove($i, $block.Length).Insert($i, $updatedBlock)
        }
    }

    if ($new -eq $text) {
        Write-Log "Already up to date: $Policy"
        continue
    }

    $null = $new | ConvertFrom-Json
    $origPath = "$Policy.orig"
    Unlock-SysFile $Policy
    if (Test-Path $origPath) {
        Unlock-SysFile $origPath
        $tmpOld = "$Policy.kk-old"
        if (Test-Path $tmpOld) { Unlock-SysFile $tmpOld; Remove-Item $tmpOld -Force -ErrorAction SilentlyContinue }
        Rename-Item $Policy (Split-Path $tmpOld -Leaf)
    } else {
        Rename-Item $Policy (Split-Path $origPath -Leaf)
    }
    [IO.File]::WriteAllText($Policy, $new, [Text.UTF8Encoding]::new($bom))
    Lock-SysFile $Policy
    Lock-SysFile $origPath
    Remove-Item "$Policy.kk-old" -Force -ErrorAction SilentlyContinue
    Write-Log "Successfully patched: $Policy"
    $anyChanged = $true
}

if ($anyChanged) {
    Get-Process -Name 'Widgets', 'WidgetBoard', 'WidgetService' -ErrorAction SilentlyContinue |
        Stop-Process -Force -ErrorAction SilentlyContinue
}
