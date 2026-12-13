#ifndef AppVersion
  #define AppVersion "1.2.0"
#endif

[Setup]
AppId={{A7C5E9F1-4B2D-4C8A-9E12-7D3B6A0F8C41}
AppName=WinTools Personal Utilities
AppVersion={#AppVersion}
AppVerName=WinTools Personal Utilities v{#AppVersion}
AppPublisher=diegoeguz90
AppPublisherURL=https://github.com/diegoeguz90/WinToolsPersonalUtilities
AppSupportURL=https://github.com/diegoeguz90/WinToolsPersonalUtilities/issues
AppUpdatesURL=https://github.com/diegoeguz90/WinToolsPersonalUtilities/releases
DefaultDirName={localappdata}\Programs\WinToolsPersonalUtilities
DefaultGroupName=WinTools Personal Utilities
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=WinToolsPersonalUtilities-Setup-v{#AppVersion}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
CloseApplications=yes
RestartApplications=yes
SetupIconFile=..\launcher\WinToolsLauncher\Resources\AppIcon.ico
UninstallDisplayIcon={app}\WinToolsLauncher.exe

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\WinToolsSuite\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\WinTools Command Center"; Filename: "{app}\WinToolsLauncher.exe"
Name: "{group}\CleanWin"; Filename: "{app}\apps\CleanWin\CleanWin.exe"
Name: "{group}\SmartNotch"; Filename: "{app}\apps\SmartNotch\SmartNotch.exe"
Name: "{group}\Wallpaper4x"; Filename: "{app}\apps\Wallpaper4x\Wallpaper4x.exe"
Name: "{group}\ReunionNotesWin"; Filename: "{app}\apps\ReunionNotesWin\ReunionNotesWin.exe"
Name: "{group}\PomodoroGlass"; Filename: "{app}\apps\PomodoroGlass\PomodoroGlass.exe"
Name: "{group}\Desinstalar WinTools"; Filename: "{uninstallexe}"
Name: "{userdesktop}\WinTools Command Center"; Filename: "{app}\WinToolsLauncher.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WinToolsLauncher.exe"; Description: "{cm:LaunchProgram,WinTools Command Center}"; Flags: nowait postinstall skipifsilent
