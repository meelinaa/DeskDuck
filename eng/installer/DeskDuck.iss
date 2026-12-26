; The installer for Windows. Do not compile it directly, use eng/Build-Installer.ps1.
;
; It installs DeskDuck for the current user only, so it needs no administrator rights. Everything
; the app needs is included. The settings are in %LocalAppData%\DeskDuck and survive an update.

#ifndef AppVersion
  #error Use eng/Build-Installer.ps1
#endif

; eng/Test-Installer.ps1 uses other values, so it does not touch an installed DeskDuck and the
; real PATH. InstanceName has to match AppPaths.InstanceName in the code.
#ifndef AppName
  #define AppName "DeskDuck"
  #define AppId "B6B7D6C5-1B0E-4C0B-9B35-5C1F6A1D7E42"
  #define InstanceName "DeskDuck"
  #define EnvironmentKey "Environment"
#endif

[Setup]
AppId={{{#AppId}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=meelinaa
AppPublisherURL=https://github.com/meelinaa/DeskDuck
VersionInfoVersion={#FileVersion}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
MinVersion=10.0.17763
ArchitecturesAllowed={#Architecture}
ArchitecturesInstallIn64BitMode={#Architecture}
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
SetupIconFile=..\..\src\DeskDuck.Desktop\Assets\AppIcon.ico
UninstallDisplayIcon={app}\DeskDuck.exe
WizardStyle=modern
Compression=lzma2/ultra64
LZMADictionarySize=262144
SolidCompression=yes
ChangesEnvironment=yes
; The running app is ended below. This way, it can save everything and remove its icon.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[CustomMessages]
en.AddToPath=Make the "deskduck" command available in the terminal
de.AddToPath=Den Befehl „deskduck“ im Terminal verfügbar machen
fr.AddToPath=Rendre la commande « deskduck » disponible dans le terminal
es.AddToPath=Hacer disponible el comando «deskduck» en el terminal
zh.AddToPath=在终端中启用“deskduck”命令

en.StillRunning=DeskDuck could not be closed. Please close it using the menu and try again.
de.StillRunning=DeskDuck ließ sich nicht beenden. Bitte beende es über das Menü und versuche es erneut.
fr.StillRunning=DeskDuck n’a pas pu être fermé. Fermez-le avec son menu, puis réessayez.
es.StillRunning=No se pudo cerrar DeskDuck. Ciérralo desde su menú e inténtalo de nuevo.
zh.StillRunning=无法关闭 DeskDuck。请通过菜单将其关闭，然后重试。

en.DeleteData=Do you also want to delete your settings, reminders, chats and own characters?
de.DeleteData=Möchtest du auch deine Einstellungen, Erinnerungen, Chats und eigenen Figuren löschen?
fr.DeleteData=Voulez-vous aussi supprimer vos paramètres, rappels, discussions et personnages ?
es.DeleteData=¿Quieres eliminar también tu configuración, recordatorios, chats y personajes?
zh.DeleteData=是否同时删除设置、提醒、聊天记录和自定义角色？

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "addtopath"; Description: "{cm:AddToPath}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; In its own folder, because Windows does not distinguish "deskduck.exe" and "DeskDuck.exe".
Source: "{#SourceDir}\cli\*"; DestDir: "{app}\cli"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\DeskDuck.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\DeskDuck.exe"; Tasks: desktopicon

[Registry]
; The app creates this entry when the user turns on the automatic start. It must not stay behind.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; \
  ValueName: "{#AppName}"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\DeskDuck.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  AppMutex = 'Local\{#InstanceName}.SingleInstance';
  WaitSteps = 50;
  WaitTime = 200;

{ Asks the running app to end and waits for it. The mutex exists as long as the app is running. }
function EndApp(): Boolean;
var
  ResultCode, Step: Integer;
  Command: String;
begin
  Command := ExpandConstant('{app}\cli\deskduck.exe');
  if CheckForMutexes(AppMutex) and FileExists(Command) then
    Exec(Command, 'exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  Step := 0;
  while CheckForMutexes(AppMutex) and (Step < WaitSteps) do
  begin
    Sleep(WaitTime);
    Step := Step + 1;
  end;

  Result := not CheckForMutexes(AppMutex);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if EndApp() then
    Result := ''
  else
    Result := CustomMessage('StillRunning');
end;

function InitializeUninstall(): Boolean;
begin
  Result := EndApp();
  if not Result then
    SuppressibleMsgBox(CustomMessage('StillRunning'), mbError, MB_OK, IDOK);
end;

{ Adds the folder of the command to the PATH of the user or removes it. Nothing else changes. }
procedure UpdatePath(IsWanted: Boolean);
var
  OldPath, NewPath, Folder: String;
begin
  if not RegQueryStringValue(HKEY_CURRENT_USER, '{#EnvironmentKey}', 'Path', OldPath) then
    OldPath := '';

  { With a separator on both sides, the folder is also found at the beginning and at the end. }
  Folder := ExpandConstant('{app}\cli');
  NewPath := ';' + OldPath + ';';
  StringChangeEx(NewPath, ';' + Folder + ';', ';', True);
  if Length(NewPath) > 2 then
    NewPath := Copy(NewPath, 2, Length(NewPath) - 2)
  else
    NewPath := '';

  if IsWanted then
  begin
    if (NewPath <> '') and (NewPath[Length(NewPath)] <> ';') then
      NewPath := NewPath + ';';
    NewPath := NewPath + Folder;
  end;

  { "Expand" keeps variables such as %USERPROFILE% that are already part of the PATH. }
  if NewPath <> OldPath then
    RegWriteExpandStringValue(HKEY_CURRENT_USER, '{#EnvironmentKey}', 'Path', NewPath);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    UpdatePath(WizardIsTaskSelected('addtopath'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep = usUninstall then
    UpdatePath(False);

  if CurUninstallStep = usPostUninstall then
  begin
    { Without a question, for example during an automatic uninstall, nothing is deleted. }
    Data := ExpandConstant('{localappdata}\{#AppName}');
    if DirExists(Data)
      and (SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
      DelTree(Data, True, True, True);
  end;
end;
