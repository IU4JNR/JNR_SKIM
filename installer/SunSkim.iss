; Inno Setup script for JNR_SKM (formerly SunSkim)
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef MyShortVer
  #define MyShortVer MyAppVersion
#endif

[Setup]
; same AppId as SunSkim: installing JNR_SKM upgrades/replaces an existing SunSkim installation
AppId={{8F3C2A51-5B7D-4E2A-9C1D-5A1E7B2C9D11}
AppName=JNR_SKM
AppVersion={#MyAppVersion}
AppVerName=JNR_SKM V{#MyShortVer}
AppPublisher=IU4JNR
AppPublisherURL=https://github.com/IU4JNR/JNR_SKIM
AppSupportURL=https://github.com/IU4JNR/JNR_SKIM/issues
AppUpdatesURL=https://github.com/IU4JNR/JNR_SKIM/releases
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\JNR_SKM
UsePreviousAppDir=no
DefaultGroupName=JNR_SKM
UsePreviousGroup=no
DisableProgramGroupPage=yes
OutputDir=..\out
OutputBaseFilename=JNR_SKM_V{#MyShortVer}_Setup
SetupIconFile=..\SunSkim\sunskim.ico
UninstallDisplayIcon={app}\JNR_SKM.exe
UninstallDisplayName=JNR_SKM V{#MyShortVer}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
WizardStyle=modern
ShowLanguageDialog=yes
LanguageDetectionMethod=uilanguage
CloseApplications=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
italian.ReadmeName=Leggimi
english.ReadmeName=Read me

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\out\JNR_SKM.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README_IT.md"; DestDir: "{app}"; DestName: "README.md"; Flags: ignoreversion; Languages: italian
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion; Languages: english
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\help_en.html"; DestDir: "{app}\help"; Flags: ignoreversion
Source: "..\docs\help_it.html"; DestDir: "{app}\help"; Flags: ignoreversion

[INI]
; the language chosen in this installer is the program's language (it can be changed later in Settings)
Filename: "{app}\JNR_SKM.ini"; Section: "General"; Key: "Language"; String: "{language}"; Flags: uninsdeletesection

[Icons]
Name: "{group}\JNR_SKM V{#MyShortVer}"; Filename: "{app}\JNR_SKM.exe"
Name: "{group}\{cm:ReadmeName}"; Filename: "{app}\README.md"
Name: "{group}\{cm:UninstallProgram,JNR_SKM}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\JNR_SKM V{#MyShortVer}"; Filename: "{app}\JNR_SKM.exe"; Tasks: desktopicon

[InstallDelete]
; old versioned shortcuts of JNR_SKM
Type: files; Name: "{autodesktop}\JNR_SKM V*.lnk"
Type: files; Name: "{group}\JNR_SKM V*.lnk"
Type: files; Name: "{group}\Leggimi.lnk"
Type: files; Name: "{group}\Read me.lnk"
; leftovers of the old SunSkim name
Type: files; Name: "{autodesktop}\SunSkim v*.lnk"
Type: filesandordirs; Name: "{autoprograms}\SunSkim"
Type: files; Name: "{autopf}\SunSkim\SunSkim.exe"
Type: files; Name: "{autopf}\SunSkim\README.md"
Type: dirifempty; Name: "{autopf}\SunSkim"

[Run]
; allow inbound UDP (FlexRadio DAX IQ) and the telnet spot server through Windows Firewall
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""SunSkim"""; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JNR_SKM"""; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""JNR_SKM"" dir=in action=allow program=""{app}\JNR_SKM.exe"" enable=yes profile=any"; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{app}\JNR_SKM.exe"; Description: "{cm:LaunchProgram,JNR_SKM}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; automatic update from the program (silent install): start it again
Filename: "{app}\JNR_SKM.exe"; Flags: nowait skipifnotsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""JNR_SKM"""; Flags: runhidden; RunOnceId: "DelFirewallRule"; Check: IsAdminInstallMode

[UninstallDelete]
Type: files; Name: "{app}\JNR_SKM.ini"
