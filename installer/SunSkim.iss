; Inno Setup script for SunSkim
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

[Setup]
AppId={{8F3C2A51-5B7D-4E2A-9C1D-5A1E7B2C9D11}
AppName=SunSkim
AppVersion={#MyAppVersion}
AppVerName=SunSkim v{#MyAppVersion}
AppPublisher=IU4JNR
AppPublisherURL=https://github.com/IU4JNR/SUNSKIM
AppSupportURL=https://github.com/IU4JNR/SUNSKIM/issues
AppUpdatesURL=https://github.com/IU4JNR/SUNSKIM/releases
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\SunSkim
DefaultGroupName=SunSkim
DisableProgramGroupPage=yes
OutputDir=..\out
OutputBaseFilename=SunSkim_v{#MyAppVersion}_Setup
SetupIconFile=..\SunSkim\sunskim.ico
UninstallDisplayIcon={app}\SunSkim.exe
UninstallDisplayName=SunSkim v{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\out\SunSkim.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\SunSkim v{#MyAppVersion}"; Filename: "{app}\SunSkim.exe"
Name: "{group}\Leggimi"; Filename: "{app}\README.md"
Name: "{group}\{cm:UninstallProgram,SunSkim}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\SunSkim v{#MyAppVersion}"; Filename: "{app}\SunSkim.exe"; Tasks: desktopicon

[InstallDelete]
; old versioned desktop shortcuts
Type: files; Name: "{autodesktop}\SunSkim v*.lnk"

[Run]
; allow inbound UDP (FlexRadio DAX IQ) and the telnet spot server through Windows Firewall
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""SunSkim"""; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""SunSkim"" dir=in action=allow program=""{app}\SunSkim.exe"" enable=yes profile=any"; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{app}\SunSkim.exe"; Description: "{cm:LaunchProgram,SunSkim}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""SunSkim"""; Flags: runhidden; RunOnceId: "DelFirewallRule"; Check: IsAdminInstallMode
