# Enables third-party Feeds tabs in Windows 11 Widgets Board for the machine's region (e.g. IL).
# Safely backs up IntegratedServicesRegionPolicySet.json to .orig if not already patched.
param([switch]$Restore)

$ErrorActionPreference = 'Stop'
$Policy = "$env:windir\System32\IntegratedServicesRegionPolicySet.json"
if (-not (Test-Path $Policy)) { exit 0 }

$Rules = @(
    '16d2b50e-fa7c-4bb1-ab17-01d766530b3b', # Third party feed is shown in Widgets
    '92ca7dcf-f422-4a4b-892e-7883a3ca8d70', # First party Widget feed can be disabled
    '3d0c862c-bfd8-4350-af2f-4c42884cc3a8'  # Use default web protocol for Widget links
)

function Get-RegionCode {
    try {
        Add-Type -Namespace KK -Name Geo -MemberDefinition '[DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern int GetGeoInfoW(int id, int type, System.Text.StringBuilder data, int len, ushort lang);' -ErrorAction SilentlyContinue
        $id = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\DeviceRegion').DeviceRegion
        $sb = [Text.StringBuilder]::new(8)
        if ([KK.Geo]::GetGeoInfoW([int]$id, 4, $sb, 8, 0) -gt 0 -and $sb.ToString() -match '^[A-Z]{2}$') {
            return $sb.ToString()
        }
    } catch { }
    return 'IL'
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
    $orig = "$Policy.orig"
    if (-not (Test-Path $orig)) { exit 0 }
    Unlock-SysFile $Policy; Unlock-SysFile $orig
    $old = "$Policy.kk-old"
    if (Test-Path $old) { Unlock-SysFile $old; Remove-Item $old -Force -ErrorAction SilentlyContinue }
    Rename-Item $Policy (Split-Path $old -Leaf)
    Rename-Item $orig (Split-Path $Policy -Leaf)
    Lock-SysFile $Policy
    Remove-Item $old -Force -ErrorAction SilentlyContinue
    exit 0
}

$cc = Get-RegionCode
$bytes = [IO.File]::ReadAllBytes($Policy)
$bom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
$text = [IO.File]::ReadAllText($Policy)
$new = $text

foreach ($g in $Rules) {
    $i = $new.IndexOf("{$g}", [StringComparison]::OrdinalIgnoreCase)
    if ($i -lt 0) { continue }
    $j = $new.IndexOf('"enabled"', $i)
    $n = $new.IndexOf('"guid"', $i + 1)
    if ($j -lt 0 -or ($n -ge 0 -and $n -lt $j)) { continue }
    $k = $new.IndexOf('[', $j)
    $e = $new.IndexOf(']', $k)
    if ($k -ge 0 -and $e -gt $k -and $new.Substring($k, $e - $k) -notmatch "`"$cc`"") {
        $new = $new.Insert($k + 1, "`"$cc`", ")
    }
}

if ($new -eq $text) { exit 0 }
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
