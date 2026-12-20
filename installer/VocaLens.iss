; Windows installer for VocaLens (Inno Setup 6).
; Build it with Build-Installer.ps1, which passes AppVersion and SourceDir.
; The installer puts the app in the user's own program folder (no admin rights needed),
; adds a Start menu entry, an optional desktop icon and an uninstaller.
; Uninstalling does NOT delete the user's cards (they live in AppData\Local\User Name\com.companyname.vocalens).

#ifndef AppVersion
  #error AppVersion is missing. Example: ISCC.exe /DAppVersion=1.0.16 /DSourceDir=..\publish VocaLens.iss
#endif
#ifndef SourceDir
  #error SourceDir is missing. It must be the folder that contains VocaLens.exe.
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif

[Setup]
; Never change AppId: Windows uses it to find the installed app for updates and uninstall.
AppId={{6F1C2A4E-8B3D-4E7A-9C51-2D7B0E5A9F13}
AppName=VocaLens
AppVersion={#AppVersion}
AppVerName=VocaLens {#AppVersion}
AppPublisher=Zaher Rezai
AppPublisherURL=https://github.com/zaherrezai/VocaLens
DefaultDirName={localappdata}\Programs\VocaLens
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=VocaLens-{#AppVersion}-Windows-Setup
SetupIconFile=VocaLens.ico
UninstallDisplayIcon={app}\VocaLens.exe
UninstallDisplayName=VocaLens
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\VocaLens"; Filename: "{app}\VocaLens.exe"
Name: "{autodesktop}\VocaLens"; Filename: "{app}\VocaLens.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\VocaLens.exe"; Description: "{cm:LaunchProgram,VocaLens}"; Flags: nowait postinstall skipifsilent
