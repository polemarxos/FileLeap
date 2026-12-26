; Inno Setup for FileLeap.
; Always only for the current user (%LOCALAPPDATA%\Programs, no administrator). There is no "for all users" on purpose:
; the app updates itself, so its folder would have to be writable for everyone, and then any user of the PC could
; replace a program that others run.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{84F7C43E-C083-4182-80CE-51197337FDD2}
AppName=FileLeap
AppVersion={#AppVersion}
AppVerName=FileLeap {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/fileleap/
AppSupportURL=https://github.com/polemarxos/FileLeap/issues
DefaultDirName={autopf}\FileLeap
DefaultGroupName=FileLeap
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=FileLeap-Setup-{#AppVersion}
SetupIconFile=..\FileLeap\app.ico
UninstallDisplayIcon={app}\FileLeap.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\FileLeap.exe"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
; Files the app made itself (update leftovers, downloaded tools, settings, logs)
Type: files; Name: "{app}\FileLeap*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"
Type: files; Name: "{usersendto}\FileLeap.lnk"

[Registry]
; "Start with Windows" is set by the app
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "FileLeap"; Flags: uninsdeletevalue dontcreatekey
; The app makes these itself (right-click menu); here only their removal.
Root: HKCU; Subkey: "Software\Classes\*\shell\FileLeap"; Flags: uninsdeletekey dontcreatekey
Root: HKCU; Subkey: "Software\Classes\Directory\shell\FileLeap"; Flags: uninsdeletekey dontcreatekey
Root: HKCU; Subkey: "Software\Classes\CLSID\{{7C1D3E52-9B0A-4F2C-8E6B-5A4F0D2C91E7}"; Flags: uninsdeletekey dontcreatekey

[Icons]
Name: "{group}\FileLeap"; Filename: "{app}\FileLeap.exe"
Name: "{group}\{cm:UninstallProgram,FileLeap}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\FileLeap"; Filename: "{app}\FileLeap.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\FileLeap.exe"; Description: "{cm:LaunchProgram,FileLeap}"; Flags: nowait postinstall skipifsilent shellexec
