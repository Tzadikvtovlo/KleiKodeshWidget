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
Source: "{#DepsPath}\*.msix"; DestDir: "{tmp}\deps"; Flags: ignoreversion deleteafterinstall skipifsourcedoesntexist

[Run]
; 1. Trust signing certificate
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Import-Certificate -FilePath '{tmp}\KleiKodeshDev.cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null"""; \
  StatusMsg: "מייבא תעודת חתימה..."; \
  Flags: runhidden

; 2. Enable third-party Feed tabs in Windows 11 Widgets Board (region policy)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{tmp}\patch-policy.ps1"""; \
  StatusMsg: "פותח תמיכה בכרטיסיות ווידג׳טים באזור..."; \
  Flags: runhidden

; 3. Install Windows App Runtime 1.8 dependencies
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""$d = '{tmp}\deps'; if (Test-Path $d) {{ Get-ChildItem $d -Filter *.msix | ForEach-Object {{ try {{ Add-AppxPackage -Path $_.FullName -ErrorAction Stop }} catch {{ }} }} }}"""; \
  StatusMsg: "מתקין סביבת Windows App Runtime..."; \
  Flags: runhidden

; 4. Install MSIX & refresh Widgets Board
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Get-Process KleiKodeshWidget -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 400; Add-AppxPackage -Path '{tmp}\{#MsixName}' -ForceApplicationShutdown; Get-Process Widgets, WidgetBoard -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue"""; \
  StatusMsg: "מתקין את כלי קודש ללוח הווידג׳טים..."; \
  Flags: runhidden

[Messages]
hebrew.SetupWindowTitle=התקנת כלי קודש · ווידג׳טים וכרטיסייה
hebrew.WelcomeLabel1=ברוכים הבאים להתקנת לוח כלי קודש וכתבי הקודש
hebrew.WelcomeLabel2=אשף זה יתקין:%n• כרטיסייה ייעודית ("כלי קודש") בלוח הווידג׳טים של Windows 11%n• חבילת ווידג׳טים אישיים (ספרים אחרונים מתוכנה ומוורד, לימוד יומי, זמני היום, לוח עברי ומסמכי Word)%n• סנכרון אוטומטי עם כתבי הקודש ותוסף Word%n%nלאחר ההתקנה, פתח את לוח הווידג׳טים (Win+W). אם הכרטיסייה החדשה עדיין לא מופיעה, מומלץ לבצע הפעלה מחדש פעם אחת.
hebrew.FinishedLabel=ההתקנה הושלמה בהצלחה!%n%nפתח את לוח הווידג׳טים (Win+W) ולחץ על הכרטיסייה "כלי קודש" בסרגל הצד, או לחץ "+" כדי להוסיף ווידג׳טים בודדים.
