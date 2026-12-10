param(
    [Parameter(Mandatory = $true)][string]$CerPath
)

$ErrorActionPreference = 'Stop'

try {
    if (-not (Test-Path $CerPath)) {
        throw "Certificate file not found: $CerPath"
    }

    $cert = Import-Certificate -FilePath $CerPath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' -ErrorAction Stop
    Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $cert.Subject -and $_.Thumbprint -ne $cert.Thumbprint } |
        Remove-Item -Force -ErrorAction SilentlyContinue
    exit 0
}
catch {
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show(
            ("ייבוא תעודת החתימה נכשל:" + [Environment]::NewLine + $_.Exception.Message),
            'כלי קודש · שגיאת התקנה',
            'OK',
            'Error'
        ) | Out-Null
    } catch { }
    exit 1
}
