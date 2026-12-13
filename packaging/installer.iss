; Inno Setup single-EXE installer for KleiKodesh Widget & Feed Dashboard

[Setup]
AppName=כלי קודש · ווידג׳טים ולוח
AppVersion={#AppVersion}
AppPublisher=KleiKodesh Community
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
DefaultDirName={tmp}\KleiKodeshWidgetInstall
CreateAppDir=no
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
Source: "{#MsixPath}";      DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall
Source: "{#CerPath}";       DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall
Source: "{#CertScript}";    DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall
Source: "{#PolicyScript}";  DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall
Source: "{#RuntimeScript}"; DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall
Source: "{#AppScript}";     DestDir: "{commonappdata}\KleiKodeshWidget\Setup"; Flags: ignoreversion deleteafterinstall

[Run]
; 1. Trust signing certificate cleanly (remove stale KleiKodeshDev certs)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{commonappdata}\KleiKodeshWidget\Setup\install-cert.ps1"" -CerPath ""{commonappdata}\KleiKodeshWidget\Setup\KleiKodeshDev.cer"""; \
  StatusMsg: "מייבא תעודת חתימה..."; \
  Flags: runhidden

; 2. Enable third-party Feed tabs in Windows 11 Widgets Board (64-bit System32 region policy)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{commonappdata}\KleiKodeshWidget\Setup\patch-policy.ps1"""; \
  StatusMsg: "פותח תמיכה בכרטיסיות ווידג׳טים באזור..."; \
  Flags: runhidden

; 3. Ensure Windows App Runtime 1.8 is installed (download only if missing)
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{commonappdata}\KleiKodeshWidget\Setup\install-runtime.ps1"""; \
  StatusMsg: "בודק סביבת Windows App Runtime..."; \
  Flags: runhidden

; 4. Install MSIX for the active user & refresh Widgets Board + WidgetService
Filename: "powershell.exe"; \
  Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{commonappdata}\KleiKodeshWidget\Setup\install-app.ps1"" -MsixPath ""{commonappdata}\KleiKodeshWidget\Setup\{#MsixName}"""; \
  StatusMsg: "מתקין את כלי קודש ללוח הווידג׳טים..."; \
  Flags: runhidden runasoriginaluser

[Code]
procedure DeinitializeSetup();
begin
  DelTree(ExpandConstant('{commonappdata}\KleiKodeshWidget'), True, True, True);
end;

[Messages]
hebrew.SetupWindowTitle=התקנת כלי קודש · ווידג׳טים וכרטיסייה
hebrew.WelcomeLabel1=ברוכים הבאים להתקנת לוח כלי קודש וכתבי הקודש
hebrew.WelcomeLabel2=אשף זה יתקין:%n• כרטיסייה ייעודית ("כלי קודש") בלוח הווידג׳טים של Windows 11%n• חבילת ווידג׳טים אישיים (ספרים אחרונים מתוכנה ומוורד, לימוד יומי, זמני היום, לוח עברי ומסמכי Word)%n• סנכרון אוטומטי עם כתבי הקודש ותוסף Word%n%nלאחר ההתקנה, פתח את לוח הווידג׳טים (Win+W).
hebrew.FinishedLabel=ההתקנה הושלמה בהצלחה!%n%nפתח את לוח הווידג׳טים (Win+W) ולחץ על הכרטיסייה "כלי קודש" בסרגל הצד, או לחץ "+" כדי להוסיף ווידג׳טים בודדים.
