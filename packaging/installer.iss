; Inno Setup single-EXE installer for KleiKodesh Widget & Feed Dashboard

[Setup]
AppName=כלי קודש · ווידג׳טים ולוח
AppVersion={#AppVersion}
AppPublisher=KleiKodesh Community
DefaultDirName={tmp}\KleiKodeshWidgetInstall
CreateAppDir=yes
Uninstallable=no
OutputBaseFilename=KleiKodeshWidget-{#AppVersion}-x64-setup
OutputDir={#OutputDir}
Compression=lzma2/ultra64
SolidCompression=yes
PrivilegesRequired=admin
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
WizardStyle=modern
SetupIconFile={#IconPath}

[Languages]
Name: "hebrew"; MessagesFile: "compiler:Languages\Hebrew.isl"

[Files]
Source: "{#MsixPath}"; DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall
Source: "{#CerPath}";  DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall
Source: "{#PolicyScript}"; DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall
Source: "{#RuntimeScript}"; DestDir: "{tmp}"; Flags: ignoreversion deleteafterinstall

[Run]
; 1. Trust signing certificate cleanly (remove stale KleiKodeshDev certs)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""try {{ $c = Import-Certificate -FilePath '{tmp}\KleiKodeshDev.cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople -ErrorAction Stop; Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object {{ $_.Subject -eq $c.Subject -and $_.Thumbprint -ne $c.Thumbprint }} | Remove-Item -Force -ErrorAction SilentlyContinue }} catch {{ Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show('ייבוא תעודת החתימה נכשל:' + [Environment]::NewLine + $_.Exception.Message, 'כלי קודש', 'OK', 'Error') | Out-Null; exit 1 }}"""; \
  StatusMsg: "מייבא תעודת חתימה..."; \
  Flags: runhidden

; 2. Enable third-party Feed tabs in Windows 11 Widgets Board (region policy)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{tmp}\patch-policy.ps1"""; \
  StatusMsg: "פותח תמיכה בכרטיסיות ווידג׳טים באזור..."; \
  Flags: runhidden

; 3. Ensure Windows App Runtime 1.8 is installed (download only if missing)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""try {{ & '{tmp}\install-runtime.ps1' }} catch {{ Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show('התקנת סביבת Windows App Runtime נכשלה:' + [Environment]::NewLine + $_.Exception.Message, 'כלי קודש', 'OK', 'Error') | Out-Null; exit 1 }}"""; \
  StatusMsg: "בודק סביבת Windows App Runtime..."; \
  Flags: runhidden

; 4. Install MSIX for the active user & refresh Widgets Board + WidgetService
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""try {{ Get-Process KleiKodeshWidget -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 400; Add-AppxPackage -Path '{tmp}\{#MsixName}' -ForceApplicationShutdown -ForceUpdateFromAnyVersion -ErrorAction Stop; Get-Process Widgets, WidgetBoard, WidgetService -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; exit 0 }} catch {{ Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show('התקנת החבילה נכשלה:' + [Environment]::NewLine + $_.Exception.Message, 'כלי קודש', 'OK', 'Error') | Out-Null; exit 1 }}"""; \
  StatusMsg: "מתקין את כלי קודש ללוח הווידג׳טים..."; \
  Flags: runhidden runasoriginaluser

[Messages]
hebrew.SetupWindowTitle=התקנת כלי קודש · ווידג׳טים וכרטיסייה
hebrew.WelcomeLabel1=ברוכים הבאים להתקנת לוח כלי קודש וכתבי הקודש
hebrew.WelcomeLabel2=אשף זה יתקין:%n• כרטיסייה ייעודית ("כלי קודש") בלוח הווידג׳טים של Windows 11%n• חבילת ווידג׳טים אישיים (ספרים אחרונים מתוכנה ומוורד, לימוד יומי, זמני היום, לוח עברי ומסמכי Word)%n• סנכרון אוטומטי עם כתבי הקודש ותוסף Word%n%nלאחר ההתקנה, פתח את לוח הווידג׳טים (Win+W).
hebrew.FinishedLabel=ההתקנה הושלמה בהצלחה!%n%nפתח את לוח הווידג׳טים (Win+W) ולחץ על הכרטיסייה "כלי קודש" בסרגל הצד, או לחץ "+" כדי להוסיף ווידג׳טים בודדים.
