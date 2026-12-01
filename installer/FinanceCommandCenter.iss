; Inno Setup script for Personal Finance Command Center.
; Built by .github/workflows/windows-build.yml from the self-contained publish in ..\publish.
; Per-user install: no administrator rights needed. Uninstalling never deletes your data in
; %LOCALAPPDATA%\PersonalFinanceCommandCenter (the encrypted database and key file).

#ifndef MyAppVersion
  #define MyAppVersion "0.5.0"
#endif
#define MyAppName "Personal Finance Command Center"
#define MyAppExeName "FinanceCommandCenter.exe"

[Setup]
AppId={{88F8415D-0AEB-4EB8-BD70-8652BD8D5AA1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Personal
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=Output
OutputBaseFilename=FinanceCommandCenter-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
