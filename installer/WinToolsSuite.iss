#ifndef AppVersion
  #define AppVersion "1.3.0"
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
Name: "{group}\TaskbarGlass"; Filename: "{app}\apps\TaskbarGlass\TaskbarGlass.exe"
Name: "{group}\Desinstalar WinTools"; Filename: "{uninstallexe}"
Name: "{userdesktop}\WinTools Command Center"; Filename: "{app}\WinToolsLauncher.exe"; Tasks: desktopicon

[Run]
Filename: "{tmp}\windowsdesktop-runtime-8-win-x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Instalando Microsoft .NET 8.0 Desktop Runtime (x64)..."; Check: NeedsDotNet8Install; Flags: waituntilterminated
Filename: "{app}\WinToolsLauncher.exe"; Description: "{cm:LaunchProgram,WinTools Command Center}"; Flags: nowait postinstall skipifsilent

[Code]
var
  DownloadPage: TDownloadWizardPage;
  DotNetInstallerPath: string;

function IsDotNet8DesktopInstalled(): Boolean;
var
  FindRec: TFindRec;
  SearchPath: string;
begin
  Result := False;
  SearchPath := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*');
  if FindFirst(SearchPath, FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Break;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function NeedsDotNet8Install(): Boolean;
begin
  Result := (not IsDotNet8DesktopInstalled()) and (DotNetInstallerPath <> '') and FileExists(DotNetInstallerPath);
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  if ProgressMax <> 0 then
    Log(Format('Descargando %s: %d%%', [FileName, (Progress * 100) div ProgressMax]));
  Result := True;
end;

procedure InitializeWizard();
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), @OnDownloadProgress);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and (not IsDotNet8DesktopInstalled()) then
  begin
    DownloadPage.Clear;
    DownloadPage.Add('https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe', 'windowsdesktop-runtime-8-win-x64.exe', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
        DotNetInstallerPath := ExpandConstant('{tmp}\windowsdesktop-runtime-8-win-x64.exe');
        Result := True;
      except
        if DownloadPage.AbortedByUser then
          Log('Descarga de .NET 8.0 Desktop Runtime cancelada por el usuario.')
        else
          SuppressibleMsgBox(AddPeriod(GetExceptionMessage), mbCriticalError, MB_OK, IDOK);
        Result := False;
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if WizardSilent() and (not IsDotNet8DesktopInstalled()) and (DotNetInstallerPath = '') then
  begin
    try
      DownloadTemporaryFile('https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe', 'windowsdesktop-runtime-8-win-x64.exe', '', @OnDownloadProgress);
      DotNetInstallerPath := ExpandConstant('{tmp}\windowsdesktop-runtime-8-win-x64.exe');
    except
      Result := 'No se pudo descargar Microsoft .NET 8.0 Desktop Runtime (x64): ' + GetExceptionMessage();
    end;
  end;
end;
