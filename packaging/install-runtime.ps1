# Ensures Microsoft.WindowsAppRuntime.1.8 (x64 >= 8000.806.2252.0) is present.
# Downloads and installs the official Microsoft redistributable only if missing.
$ErrorActionPreference = 'Stop'

$minVer = [version]'8000.806.2252.0'
$existing = Get-AppxPackage -Name 'Microsoft.WindowsAppRuntime.1.8' -ErrorAction SilentlyContinue |
    Where-Object { $_.Architecture -eq 'X64' -and [version]$_.Version -ge $minVer }
if (-not $existing) {
    try {
        $existing = Get-AppxPackage -AllUsers -Name 'Microsoft.WindowsAppRuntime.1.8' -ErrorAction SilentlyContinue |
            Where-Object { $_.Architecture -eq 'X64' -and [version]$_.Version -ge $minVer }
    } catch { }
}

if ($existing) {
    exit 0
}

$url = 'https://aka.ms/windowsappsdk/1.8/latest/windowsappruntimeinstall-x64.exe'
$tempExe = Join-Path $env:TEMP "KleiKodesh-WindowsAppRuntime-1.8-x64.exe"

try {
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        & curl.exe -sSfL --retry 2 --connect-timeout 20 -o $tempExe $url
        if ($LASTEXITCODE -ne 0) {
            throw "curl failed with exit code $LASTEXITCODE"
        }
    } else {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $url -OutFile $tempExe -UseBasicParsing
    }

    if (-not (Test-Path $tempExe) -or (Get-Item $tempExe).Length -lt 1000000) {
        throw "Downloaded runtime installer is missing or incomplete."
    }

    $proc = Start-Process -FilePath $tempExe -ArgumentList '--quiet' -Wait -PassThru
    if ($proc.ExitCode -ne 0 -and $proc.ExitCode -ne 3010) {
        throw "Windows App Runtime installer exited with code $($proc.ExitCode)."
    }

    $verified = Get-AppxPackage -Name 'Microsoft.WindowsAppRuntime.1.8' -ErrorAction SilentlyContinue |
        Where-Object { $_.Architecture -eq 'X64' -and [version]$_.Version -ge $minVer }
    if (-not $verified) {
        throw "Microsoft.WindowsAppRuntime.1.8 was not detected after installation."
    }
}
finally {
    if (Test-Path $tempExe) {
        Remove-Item -Path $tempExe -Force -ErrorAction SilentlyContinue
    }
}
