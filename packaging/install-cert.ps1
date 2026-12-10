param(
    [Parameter(Mandatory = $true)][string]$CerPath
)

$ErrorActionPreference = 'Stop'
$logFile = Join-Path $env:TEMP 'kleikodesh-install.log'
function Write-Log([string]$msg) {
    try { Add-Content -Path $logFile -Value ("$(Get-Date -Format 'HH:mm:ss') [cert] $msg") -ErrorAction SilentlyContinue } catch { }
}

try {
    Write-Log "Importing certificate from $CerPath"
    if (-not (Test-Path $CerPath)) {
        throw "Certificate file not found: $CerPath"
    }

    $cert = Import-Certificate -FilePath $CerPath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' -ErrorAction Stop
    Write-Log "Imported thumbprint=$($cert.Thumbprint)"
    Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $cert.Subject -and $_.Thumbprint -ne $cert.Thumbprint } |
        Remove-Item -Force -ErrorAction SilentlyContinue
    exit 0
}
catch {
    $errMsg = $_.Exception.Message
    Write-Log "ERROR: $errMsg"
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $title = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String("15vXnNeZINen15XXk9epIMK3INep15LXmdeQ16og15TXqten16DXlA=="))
        $prefix = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String("15nXmdeR15XXkCDXqtei15XXk9eqINeU15fXqteZ157XlCDXoNeb16nXnDo="))
        [System.Windows.Forms.MessageBox]::Show(($prefix + [Environment]::NewLine + $errMsg), $title, 'OK', 'Error') | Out-Null
    } catch { }
    exit 1
}
