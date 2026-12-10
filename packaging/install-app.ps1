param(
    [Parameter(Mandatory = $true)][string]$MsixPath
)

$ErrorActionPreference = 'Stop'

$logFile = Join-Path $env:TEMP 'kleikodesh-install.log'
function Write-Log([string]$msg) {
    try {
        Add-Content -Path $logFile -Value ("$(Get-Date -Format 'HH:mm:ss') $msg") -ErrorAction SilentlyContinue
    } catch { }
}

try {
    Write-Log "install-app.ps1 starting. MsixPath=$MsixPath User=$env:USERNAME"
    if (-not (Test-Path $MsixPath)) {
        throw "MSIX package not found: $MsixPath"
    }

    Get-Process -Name 'KleiKodeshWidget' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400

    Add-AppxPackage -Path $MsixPath -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop

    $pkg = Get-AppxPackage -Name 'KleiKodesh.Widget' -ErrorAction SilentlyContinue
    if (-not $pkg) {
        throw "KleiKodesh.Widget was not registered for user $env:USERNAME."
    }
    Write-Log "Registered $($pkg.PackageFullName)"

    # Refresh Widgets Board and WidgetService so the Feed tab and all 7 widgets appear immediately
    Get-Process -Name 'Widgets', 'WidgetBoard', 'WidgetService' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Write-Log "Widgets processes refreshed cleanly"
    exit 0
}
catch {
    $errMsg = $_.Exception.Message
    Write-Log "ERROR: $errMsg"
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show(
            ("התקנת חבילת ה־MSIX נכשלה:" + [Environment]::NewLine + $errMsg),
            'כלי קודש · שגיאת התקנה',
            'OK',
            'Error'
        ) | Out-Null
    } catch { }
    exit 1
}
