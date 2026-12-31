; The setup of Vinyl. tools/package.ps1 builds it:  ISCC /DVersion=1.5.0 /DCpu=x64 /DFrom=<folder of the built program> installer\vinyl.iss
; It installs for one user, so it needs no administrator. Vinyl runs it again, silently, to update itself (Core/Updater.cs):
;   /SILENT /DIR=<folder> /UPDATEPID=<process to wait for> /UPDATEARGS=<file with the arguments Vinyl was started with>

#if Cpu != "x64" && Cpu != "x86" && Cpu != "arm64"
  #error Cpu has to be x64, x86 or arm64
#endif

[Setup]
; the same for x64, x86 and arm64: one replaces the other. Never change it, or updates install a second Vinyl.
AppId={{9E0B8C53-6D0F-4C0E-9B57-3B1F6C7D2A41}
AppName=Vinyl
AppVersion={#Version}
AppVerName=Vinyl {#Version}
AppPublisher=curious-grapes
AppPublisherURL=https://github.com/curious-grapes/vinyl
AppSupportURL=https://github.com/curious-grapes/vinyl/issues
AppUpdatesURL=https://github.com/curious-grapes/vinyl/releases
VersionInfoVersion={#Version}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Vinyl
DisableProgramGroupPage=yes
DisableReadyPage=yes
MinVersion=10.0
#if Cpu == "x64"
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#elif Cpu == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#endif
WizardStyle=modern dynamic
SetupIconFile=..\src\Vinyl\vinyl.ico
UninstallDisplayIcon={app}\Vinyl.exe
UninstallDisplayName=Vinyl
Compression=lzma2/max
SolidCompression=yes
OutputBaseFilename=Vinyl-setup-{#Cpu}

[Tasks]
Name: desktop; Description: "Put an icon on the desktop"; Flags: unchecked

[InstallDelete]
; parts of LibVLC that a new version no longer has
Type: filesandordirs; Name: "{app}\libvlc"

[Files]
Source: "{#From}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Vinyl"; Filename: "{app}\Vinyl.exe"
Name: "{autodesktop}\Vinyl"; Filename: "{app}\Vinyl.exe"; Tasks: desktop

[Run]
Filename: "{app}\Vinyl.exe"; Description: "Start Vinyl"; Flags: nowait postinstall skipifsilent; Check: HasDotNet

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  DotNetUrl = 'https://aka.ms/dotnet/8.0/dotnet-runtime-win-{#Cpu}.exe';

function OpenProcess(Access: DWORD; Inherit: BOOL; Pid: DWORD): THandle; external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(H: THandle; Ms: DWORD): DWORD; external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(H: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall';

var
  Installed: Boolean;

function HasRuntime(Dir: String): Boolean;
var
  F: TFindRec;
begin
  Result := FindFirst(AddBackslash(Dir) + 'shared\Microsoft.NETCore.App\8.*', F);
  if Result then FindClose(F);
end;

{ .NET 8 for this kind of processor }
function HasDotNet: Boolean;
var
  Dir: String;
begin
  Result := RegQueryStringValue(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\{#Cpu}', 'InstallLocation', Dir) and HasRuntime(Dir);
#if Cpu == "x64"
  { on ARM the folder "dotnet" is the ARM one }
  if IsArm64 then Dir := '{commonpf64}\dotnet\x64' else Dir := '{commonpf64}\dotnet';
  Result := Result or HasRuntime(ExpandConstant(Dir));
#elif Cpu == "arm64"
  Result := Result or HasRuntime(ExpandConstant('{commonpf64}\dotnet'));
#else
  Result := Result or HasRuntime(ExpandConstant('{commonpf32}\dotnet'));
#endif
end;

function Updating: Boolean;
begin
  Result := ExpandConstant('{param:updatepid}') <> '';
end;

function InitializeSetup: Boolean;
var
  H: THandle;
  Code: Integer;
begin
  Result := True;
  if Updating then begin
    { 100000 = SYNCHRONIZE. No handle: that Vinyl has ended already. }
    H := OpenProcess($100000, False, StrToIntDef(ExpandConstant('{param:updatepid}'), 0));
    if H <> 0 then begin
      Result := WaitForSingleObject(H, 60000) = 0;
      CloseHandle(H);
    end;
  end
  else if not WizardSilent and not HasDotNet then
    if MsgBox('Vinyl needs the .NET 8 Runtime ({#Cpu}) from Microsoft, which is not on this computer yet.' + #13#10#13#10
      + 'Download it now? Your browser gets the file. Open it when it is there, before you start Vinyl.', mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', DotNetUrl, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step = ssPostInstall then Installed := True;
end;

{ after an update Vinyl opens again, also when something went wrong }
procedure DeinitializeSetup;
var
  Lines: TArrayOfString;
  Dir, Args: String;
  Code: Integer;
begin
  if not Updating then exit;
  if LoadStringsFromFile(ExpandConstant('{param:updateargs}'), Lines) and (GetArrayLength(Lines) > 0) then Args := Lines[0] + ' ';
  if Installed then Args := Args + '--updated ok' else Args := Args + '--updated failed';
  Dir := ExpandConstant('{param:dir}');
  Exec(AddBackslash(Dir) + 'Vinyl.exe', Args, Dir, SW_SHOWNORMAL, ewNoWait, Code);
end;

{ ------------------------------------------------------------ removing }

function IsOpen(FileName: String): Boolean;
var
  F: TFileStream;
begin
  Result := False;
  if not FileExists(FileName) then exit;
  try
    F := TFileStream.Create(FileName, fmOpenReadWrite);
    F.Free;
  except
    Result := True;
  end;
end;

function InitializeUninstall: Boolean;
begin
  Result := True;
  while Result and IsOpen(ExpandConstant('{app}\Vinyl.exe')) do
    Result := SuppressibleMsgBox('Vinyl is still open. Quit it (Ctrl+Q, or Quit in the menu of its tray icon) and try again.', mbError, MB_RETRYCANCEL, IDCANCEL) = IDRETRY;
end;

{ "Start with Windows" is switched on in Vinyl. Settings and favourites stay. }
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  V: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU, RunKey, 'Vinyl', V) and (CompareText(RemoveQuotes(V), ExpandConstant('{app}\Vinyl.exe')) = 0) then
    RegDeleteValue(HKCU, RunKey, 'Vinyl');
end;
