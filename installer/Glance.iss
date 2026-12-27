#define ExeName "Glance.exe"
#define AppVer GetVersionNumbersString("..\bin\Glance.exe")
#define DisplayVer Copy(AppVer, 1, Len(AppVer)-2)
#ifndef Smoke
  #define Product "Glance"
  #define ProductID "Glance.Overview.47AF0623-E370-46F9-B3B8-75CDCE8ED7F6"
#else
  #define Product "Glance Install Test 47AF0623"
  #define ProductID "Glance.InstallTest.47AF0623"
#endif

[Setup]
AppId={#ProductID}
AppName={#Product}
AppVersion={#DisplayVer}
AppPublisher=Glance
VersionInfoVersion={#AppVer}
VersionInfoProductVersion={#AppVer}
VersionInfoProductTextVersion={#DisplayVer}
VersionInfoProductName={#Product}
DefaultDirName={autopf}\{#Product}
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0
SetupIconFile=..\assets\Glance.ico
UninstallDisplayIcon={app}\{#ExeName}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
#ifndef Smoke
OutputDir=..\dist
#else
OutputDir=..\bin\smoke
#endif
OutputBaseFilename=Glance-{#DisplayVer}-Setup-x64
DisableWelcomePage=no
CloseApplications=yes
RestartApplications=no
#ifndef Smoke
AppMutex=Local\Glance_8B2F1834,Local\WinView_8B2F1834
#endif

[Languages]
Name: "zhcn"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
zhcn.Framework=请先安装 .NET Framework 4.8 或更新版本。
en.Framework=Please install .NET Framework 4.8 or later first.
zhcn.InvalidDir=请使用默认的 Program Files 安装目录。
en.InvalidDir=Please use the default Program Files installation folder.
zhcn.Newer=已安装较新版本，无法降级。
en.Newer=A newer version is already installed.
zhcn.RemoveWarning=部分自启动项无法检查或清理，请检查 Glance 登录任务和启动项。
en.RemoveWarning=Some startup entries could not be checked or removed. Please check Glance logon tasks and startup entries.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\bin\Glance.Taskbar.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\avifdec.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\third-party\avif\*.txt"; DestDir: "{app}\licenses\avif"; Flags: ignoreversion
Source: "..\bin\{#ExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Product}"; Filename: "{app}\{#ExeName}"
Name: "{autodesktop}\{#Product}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; Description: "{cm:LaunchProgram,Glance}"; Flags: postinstall nowait skipifsilent runasoriginaluser

[Code]
function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then SuppressibleMsgBox(CustomMessage('Framework'), mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Previous, Current: Int64;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\{#Product}')) <> 0 then
    Result := CustomMessage('InvalidDir')
  else if GetPackedVersion(ExpandConstant('{app}\{#ExeName}'), Previous) then
    if StrToVersion('{#AppVer}', Current) and (ComparePackedVersion(Previous, Current) > 0) then
      Result := CustomMessage('Newer');
end;

// Never remove another copy's tasks or preferences.
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Scheduler, Folder, Tasks, Task, Def, Action: Variant;
  I: Integer;
  ExePath, Key, Value, Expected, TaskName: String;
  Names: TArrayOfString;
  Failed: Boolean;
begin
  if Step <> usUninstall then Exit;
  Failed := False;
  ExePath := ExpandConstant('{app}\{#ExeName}');
  Expected := '"' + ExePath + '" --background --standard';
  if RegGetSubkeyNames(HKU, '', Names) then begin
    for I := 0 to GetArrayLength(Names)-1 do begin
      if Pos('S-1-', Names[I]) <> 1 then Continue;
      Key := Names[I] + '\Software\Microsoft\Windows\CurrentVersion\Run';
      if RegQueryStringValue(HKU, Key, 'Glance.Overview', Value) and
         (CompareText(Value, Expected) = 0) then
        if not RegDeleteValue(HKU, Key, 'Glance.Overview') then Failed := True;
    end;
  end else Failed := True;
  try
    Scheduler := CreateOleObject('Schedule.Service');
    Scheduler.Connect;
    Folder := Scheduler.GetFolder('\');
    Tasks := Folder.GetTasks(1);
    for I := Tasks.Count downto 1 do begin
      Task := Tasks.Item(I);
      TaskName := Task.Name;
      if Pos('Glance-S-1-', TaskName) <> 1 then Continue;
      Def := Task.Definition;
      if Def.RegistrationInfo.Description <> 'Glance / Task View / user logon v1' then Continue;
      if Def.Actions.Count <> 1 then Continue;
      Action := Def.Actions.Item(1);
      if VarIsNull(Action) then Continue;
      if (CompareText(Action.Path, ExePath) = 0) and (Action.Arguments = '--background') then
        Folder.DeleteTask(TaskName, 0);
    end;
  except
    Failed := True;
    Log(GetExceptionMessage);
  end;
  if Failed then SuppressibleMsgBox(CustomMessage('RemoveWarning'), mbInformation, MB_OK, IDOK);
end;




