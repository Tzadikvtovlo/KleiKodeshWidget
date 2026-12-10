param(
    [Parameter(Mandatory = $true)][string]$MsixPath
)

$ErrorActionPreference = 'Stop'
$logFile = Join-Path $env:TEMP 'kleikodesh-install.log'
function Write-Log([string]$msg) {
    try { Add-Content -Path $logFile -Value ("$(Get-Date -Format 'HH:mm:ss') [app] $msg") -ErrorAction SilentlyContinue } catch { }
}

try {
    Write-Log "Starting install-app.ps1. MsixPath=$MsixPath User=$env:USERNAME"
    if (-not (Test-Path $MsixPath)) {
        throw "MSIX package not found: $MsixPath"
    }

    Get-Process -Name 'KleiKodeshWidget' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400

    # Remove any loose dev-registered copy before installing signed MSIX
    Get-AppxPackage -Name 'KleiKodesh.Widget' -ErrorAction SilentlyContinue |
        Where-Object { $_.IsDevelopmentMode } |
        Remove-AppxPackage -ErrorAction SilentlyContinue

    Add-AppxPackage -Path $MsixPath -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop

    $pkg = Get-AppxPackage -Name 'KleiKodesh.Widget' -ErrorAction SilentlyContinue
    if (-not $pkg) {
        throw "KleiKodesh.Widget was not registered for user $env:USERNAME."
    }
    Write-Log "Registered $($pkg.PackageFullName)"

    # Refresh Widgets Board and WidgetService so Feed tab and all 7 widgets appear immediately
    Get-Process -Name 'Widgets', 'WidgetBoard', 'WidgetService' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Write-Log "Widgets processes refreshed cleanly"
    exit 0
}
catch {
    $errMsg = $_.Exception.Message
    Write-Log "ERROR: $errMsg"
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $title = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String("15vXnNeZINen15XXk9epIMK3INep15LXmdeQ16og15TXqten16DXlA=="))
        $prefix = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String("15TXqten16DXqiDXl9eR15nXnNeqINeULU1TSVgg16DXm9ep15zXlDo="))
        [System.Windows.Forms.MessageBox]::Show(($prefix + [Environment]::NewLine + $errMsg), $title, 'OK', 'Error') | Out-Null
    } catch { }
    exit 1
}
