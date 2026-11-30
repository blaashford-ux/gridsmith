; Inno Setup script for the Gridsmith installer. Build the portable folder first (tools\package.ps1), then:  iscc installer\gridsmith.iss /DAppVersion=0.12.1
; Needs Inno Setup 6 (free). The installer is not code-signed; Windows SmartScreen will warn until a certificate is bought (open question in the design spec).
; No licence page: the app is 0BSD (LICENSE), which asks nothing of the user, so there is nothing to accept.
#ifndef AppVersion
  #define AppVersion "0.12.1"
#endif

[Setup]
AppId={{6F0B8B5A-3C7E-4B1E-9D0B-5E2A7D3C9A11}
AppName=Gridsmith
AppVersion={#AppVersion}
AppPublisher=Gridsmith
DefaultDirName={autopf}\Gridsmith
DefaultGroupName=Gridsmith
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=Gridsmith-{#AppVersion}-setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\Gridsmith.exe
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "mcpb"; Description: "Save the Claude connector (Gridsmith.mcpb) to my Documents folder"; GroupDescription: "Claude:"; Flags: unchecked

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Gridsmith"; Filename: "{app}\Gridsmith.exe"
Name: "{group}\Uninstall Gridsmith"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Gridsmith"; Filename: "{app}\Gridsmith.exe"; Tasks: desktopicon

[Run]
; the app writes the connector and exits when GRIDSMITH_MAKE_MCPB is set (see MainWindow)
Filename: "{cmd}"; Parameters: "/C set GRIDSMITH_MAKE_MCPB={userdocs}\Gridsmith.mcpb&& ""{app}\Gridsmith.exe"""; Tasks: mcpb; Flags: runhidden
Filename: "{app}\Gridsmith.exe"; Description: "Start Gridsmith"; Flags: nowait postinstall skipifsilent
