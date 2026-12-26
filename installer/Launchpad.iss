; Inno Setup script for Protagonist Labs Launchpad. Build it through build.ps1, which publishes the app first and passes
; the version in. Modelled on Uproot's installer. Installs to Program Files\ProtagonistLabs\Launchpad, the studio's common folder.

#define AppName "Launchpad"
#define AppLongName "Protagonist Labs Launchpad"
#define AppExe "Launchpad.exe"
#define AppPublisher "Protagonist Labs"

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
; Never change AppId: it is what ties an update to the installation it replaces.
AppId={{48F919EA-665D-4FD5-8221-A452E49EC2AC}
AppName={#AppLongName}
AppVersion={#AppVersion}
AppVerName={#AppLongName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://protagonistlabs.app/launchpad/
AppCopyright=Copyright (c) 2026 Protagonist Labs
VersionInfoVersion={#AppVersion}

; Per-machine: Launchpad stages installers in {app}\staging, a folder only admins can write (Installer.cs).
PrivilegesRequired=admin
DefaultDirName={autopf}\ProtagonistLabs\{#AppName}
DefaultGroupName={#AppLongName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppLongName}

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

CloseApplications=force
RestartApplications=no

OutputDir=..\dist
OutputBaseFilename=Launchpad-{#AppVersion}-setup
SetupIconFile=..\Launchpad\app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; the build passes the "certum" sign tool when the certificate is there; Inno signs the installer and the uninstaller
#ifdef Signed
SignTool=certum
SignedUninstaller=yes
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start Launchpad with Windows (in the notification area)"; GroupDescription: "Startup:"

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; what a silent install starts when the app sat in the notification area: explorer.exe passes no arguments, a shortcut does
Name: "{app}\{#AppName} tray"; Filename: "{app}\{#AppExe}"; Parameters: "--tray"
Name: "{group}\{#AppLongName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppLongName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The user who installs gets the logon start; others turn it on in Launchpad (State.StartWithWindows writes the same value).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppLongName}"; ValueData: """{app}\{#AppExe}"" --tray"; Flags: uninsdeletevalue; Tasks: startup

[Run]
; As the signed-in user, not with the installer's admin rights: Launchpad runs as the user and asks for admin per batch.
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; A silent install is an update: Launchpad comes back the way it was, with its window or in the tray. Through explorer.exe, because
; runasoriginaluser alone only works when Setup asked for UAC itself, and Launchpad up to 1.2.20 started it elevated.
Filename: "{win}\explorer.exe"; Parameters: """{app}\{#AppExe}"""; Flags: nowait runasoriginaluser; Check: ComesBackOpen
Filename: "{win}\explorer.exe"; Parameters: """{app}\{#AppName} tray.lnk"""; Flags: nowait runasoriginaluser; Check: ComesBackInTray

[UninstallDelete]
; Its card in the shared folder, so the sister apps stop listing it, and any installer left in staging. Its state and log stay.
Type: files; Name: "{userappdata}\ProtagonistLabs\apps\launchpad.json"
Type: filesandordirs; Name: "{app}\staging"

[Code]
{ How the app was before Setup closed it, so that a silent install (the app's own update, or Launchpad's) leaves it the same
  way: a window comes back as a window, an app that sat in the notification area goes back there, a closed one stays closed. }
function FindWindowExW(Parent, After: HWND; ClassName, Title: Cardinal): HWND; external 'FindWindowExW@user32.dll stdcall';
function IsWindowVisible(Wnd: HWND): BOOL; external 'IsWindowVisible@user32.dll stdcall';
function GetWindowTextLengthW(Wnd: HWND): Integer; external 'GetWindowTextLengthW@user32.dll stdcall';
function GetWindowLongW(Wnd: HWND; Index: Integer): Longint; external 'GetWindowLongW@user32.dll stdcall';
function GetWindowThreadProcessId(Wnd: HWND; var ProcessId: Cardinal): Cardinal; external 'GetWindowThreadProcessId@user32.dll stdcall';
function OpenProcess(Access: Cardinal; Inherit: BOOL; ProcessId: Cardinal): THandle; external 'OpenProcess@kernel32.dll stdcall';
function QueryFullProcessImageNameW(Process: THandle; Flags: Cardinal; Name: String; var Size: Cardinal): BOOL; external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';

var
  WasRunning, WasOpen: Boolean;

procedure NoteWindows(Exe: String);
var
  Wnd: HWND;
  ProcessId, Size: Cardinal;
  Process: THandle;
  Name: String;
begin
  Wnd := FindWindowExW(0, 0, 0, 0);
  while Wnd <> 0 do
  begin
    ProcessId := 0;
    GetWindowThreadProcessId(Wnd, ProcessId);
    Process := OpenProcess($1000, False, ProcessId);  { PROCESS_QUERY_LIMITED_INFORMATION }
    if Process <> 0 then
    begin
      Size := 1024;
      Name := StringOfChar(' ', Size);
      if QueryFullProcessImageNameW(Process, 0, Name, Size) then if CompareText(ExtractFileName(Copy(Name, 1, Size)), Exe) = 0 then
      begin
        WasRunning := True;
        { on the screen or minimized, with a title, and not a tool window (a flyout, a tooltip, a desktop widget) }
        if IsWindowVisible(Wnd) then if (GetWindowTextLengthW(Wnd) > 0) and ((GetWindowLongW(Wnd, -20) and $80) = 0) then WasOpen := True;
      end;
      CloseHandle(Process);
    end;
    Wnd := FindWindowExW(0, Wnd, 0, 0);
  end;
end;

function ComesBackOpen(): Boolean;
begin
  Result := WizardSilent and WasOpen;
end;

function ComesBackInTray(): Boolean;
begin
  Result := WizardSilent and WasRunning and not WasOpen;
end;

procedure StopLaunchpad();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(300);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  NoteWindows('{#AppExe}');
  StopLaunchpad();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopLaunchpad();
  Result := True;
end;

{ A silent Setup (the app's own update) that ends without installing, a file it could not replace say, has already closed
  the app: start the copy that is there again, and it offers the update as before. }
var
  UpdateBegun, UpdateIsIn: Boolean;

<event('InitializeWizard')>
procedure NoteBegun();
begin
  UpdateBegun := WizardSilent;
end;

<event('CurStepChanged')>
procedure NoteInstalled(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then UpdateIsIn := True;
end;

<event('DeinitializeSetup')>
procedure StartAgain();
var
  Again: String;
  ResultCode: Integer;
begin
  if UpdateBegun and WasRunning and not UpdateIsIn and FileExists(ExpandConstant('{app}\{#AppExe}')) then
  begin
    Again := ExpandConstant('{app}\{#AppName} tray.lnk');
    if WasOpen or not FileExists(Again) then Again := ExpandConstant('{app}\{#AppExe}');
    ExecAsOriginalUser(ExpandConstant('{win}\explorer.exe'), '"' + Again + '"', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  end;
end;
