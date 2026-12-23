; SPDX-License-Identifier: LicenseRef-MIT-modified
;
; The Windows setup of script2audio, for Inno Setup 6. It installs the GUI and the command line
; app, which installer/build.ps1 publishes into out\app, makes .s2a and .s2b files open in the
; GUI, and can put the command line app on the PATH. A newer setup upgrades an installed copy in
; place; the GUI runs one with /SILENT /RELAUNCH to update itself. A setup never touches the key,
; the settings and the speech that script2audio keeps in the user's folder of application data.
; Uninstalling only deletes them if the user says so, and never when it is silent.
;
; Build it with build.ps1, which passes the version: ISCC /DAppVersion=1.2.3 script2audio.iss

#ifndef AppVersion
  #error Pass the version, as in ISCC /DAppVersion=1.2.3 script2audio.iss
#endif

#define AppExe "script2audio-gui.exe"
#define ProgId "Script2Audio.Script"
#define Repository "https://github.com/Modsoftman/Script2Audio"

[Setup]
; The same in every version, so that each upgrades the one before.
AppId={{D273F7BB-BF5E-4D11-8668-72E982915739}
AppName=script2audio
AppVersion={#AppVersion}
AppVerName=script2audio {#AppVersion}
AppPublisher=David A. Penny
AppPublisherURL={#Repository}
AppSupportURL={#Repository}/issues
AppUpdatesURL={#Repository}/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\script2audio
DisableProgramGroupPage=yes
; Just for the user by default, which needs no administrator, or for everyone. An upgrade does
; the same as the install before it.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
ChangesAssociations=yes
ChangesEnvironment=yes
; A running copy is closed, and the GUI's own update asks for it to be opened again with
; /RELAUNCH, so Windows shouldn't open it as well.
CloseApplications=yes
RestartApplications=no
LicenseFile=..\LICENSE
SetupIconFile=..\gui\logo.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName=script2audio
WizardStyle=modern
OutputDir=out
OutputBaseFilename=Script2Audio-Setup-{#AppVersion}-win-x64
Compression=lzma2/max
SolidCompression=yes

[Tasks]
Name: "addtopath"; Description: "Add the command line app, script2audio, to the PATH"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; \
    GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; The help and licenses of an older version, so that none of them are left over.
Type: filesandordirs; Name: "{app}\docs"
Type: filesandordirs; Name: "{app}\licenses"

[Files]
Source: "out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\script2audio"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\script2audio"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Scripts open in the GUI, with its icon. Nothing else uses .s2a, so it is made the default.
Root: HKA; Subkey: "Software\Classes\.s2a"; ValueType: string; ValueName: ""; \
    ValueData: "{#ProgId}"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.s2a"; ValueType: string; ValueName: "PerceivedType"; \
    ValueData: "text"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.s2a\OpenWithProgids"; ValueType: string; \
    ValueName: "{#ProgId}"; ValueData: ""; Flags: uninsdeletevalue
; So do the files of chapters, which it opens with the script that they are in.
Root: HKA; Subkey: "Software\Classes\.s2b"; ValueType: string; ValueName: ""; \
    ValueData: "{#ProgId}"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.s2b"; ValueType: string; ValueName: "PerceivedType"; \
    ValueData: "text"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.s2b\OpenWithProgids"; ValueType: string; \
    ValueName: "{#ProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\{#ProgId}"; ValueType: string; ValueName: ""; \
    ValueData: "script2audio script"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#ProgId}\DefaultIcon"; ValueType: string; \
    ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\{#ProgId}\shell\open\command"; ValueType: string; \
    ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\Applications\{#AppExe}"; ValueType: string; \
    ValueName: "FriendlyAppName"; ValueData: "script2audio"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; \
    ValueType: string; ValueName: ".s2a"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; \
    ValueType: string; ValueName: ".s2b"; ValueData: ""
; Windows doesn't let a setup override a default app that the user chose before, such as an
; editor that they opened scripts in. This puts script2audio in Settings > Apps > Default apps,
; so that it is easy to choose there.
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; \
    ValueName: "script2audio"; ValueData: "Software\script2audio\Capabilities"; \
    Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\script2audio"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\script2audio\Capabilities"; ValueType: string; \
    ValueName: "ApplicationName"; ValueData: "script2audio"
Root: HKA; Subkey: "Software\script2audio\Capabilities"; ValueType: string; \
    ValueName: "ApplicationDescription"; ValueData: "Edits scripts and turns them into audio."
Root: HKA; Subkey: "Software\script2audio\Capabilities"; ValueType: string; \
    ValueName: "ApplicationIcon"; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\script2audio\Capabilities\FileAssociations"; \
    ValueType: string; ValueName: ".s2a"; ValueData: "{#ProgId}"
Root: HKA; Subkey: "Software\script2audio\Capabilities\FileAssociations"; \
    ValueType: string; ValueName: ".s2b"; ValueData: "{#ProgId}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,script2audio}"; \
    Flags: nowait postinstall skipifsilent runasoriginaluser
; After the GUI's own update, which is silent.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: ShouldRelaunch

[Code]
const
  UserEnvironment = 'Environment';
  MachineEnvironment = 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment';

var
  // Whether the user chose to delete the data too, when uninstalling.
  DeleteData: Boolean;

// Whether the setup was run with /RELAUNCH, to open the GUI again when it is done.
function ShouldRelaunch: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/RELAUNCH') = 0 then Result := True;
end;

// The PATH that is changed is the user's, or everyone's when it is installed for everyone.
function EnvironmentRoot: Integer;
begin
  if IsAdminInstallMode then Result := HKEY_LOCAL_MACHINE else Result := HKEY_CURRENT_USER;
end;

function EnvironmentKey: String;
begin
  if IsAdminInstallMode then Result := MachineEnvironment else Result := UserEnvironment;
end;

// Where Folder is in the list of folders Paths, from 1, or 0 if it isn't there.
function FindInPath(Paths, Folder: String): Integer;
begin
  Result := Pos(';' + Uppercase(Folder) + ';', ';' + Uppercase(Paths) + ';');
end;

procedure AddToPath(Folder: String);
var
  Paths: String;
begin
  if not RegQueryStringValue(EnvironmentRoot, EnvironmentKey, 'Path', Paths) then Paths := '';
  if FindInPath(Paths, Folder) > 0 then Exit;
  if (Paths <> '') and (Paths[Length(Paths)] <> ';') then Paths := Paths + ';';
  RegWriteExpandStringValue(EnvironmentRoot, EnvironmentKey, 'Path', Paths + Folder);
end;

procedure RemoveFromPath(Folder: String);
var
  Paths: String;
  Start: Integer;
begin
  if not RegQueryStringValue(EnvironmentRoot, EnvironmentKey, 'Path', Paths) then Exit;
  Start := FindInPath(Paths, Folder);
  if Start = 0 then Exit;
  // The folder goes with the separator before it, or after it if it is first.
  if Start > 1 then
    Delete(Paths, Start - 1, Length(Folder) + 1)
  else
    Delete(Paths, Start, Length(Folder) + 1);
  RegWriteExpandStringValue(EnvironmentRoot, EnvironmentKey, 'Path', Paths);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then begin
    if WizardIsTaskSelected('addtopath') then
      AddToPath(ExpandConstant('{app}'))
    else
      RemoveFromPath(ExpandConstant('{app}'));
  end;
end;

// Where the app keeps everything that lasts: the key, the settings, the speech, the crash logs and
// the changes to recover. An uninstaller that runs as an administrator sees the administrator's.
function DataFolder: String;
begin
  Result := ExpandConstant('{localappdata}\script2audio');
end;

// The bytes in all the files in Folder and the folders in it.
function SizeOfFolder(Folder: String): Int64;
var
  Found: TFindRec;
  Size: Int64;
begin
  Result := 0;
  if not FindFirst(Folder + '\*', Found) then Exit;
  try
    repeat
      if Found.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0 then begin
        Size := Found.SizeHigh;
        Result := Result + Size * 4294967296 + Found.SizeLow;
      end else if (Found.Name <> '.') and (Found.Name <> '..') then
        Result := Result + SizeOfFolder(Folder + '\' + Found.Name);
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

function DescribeSize(Bytes: Int64): String;
var
  Megabytes: Int64;
begin
  Megabytes := (Bytes + 524288) div 1048576;
  if Megabytes < 1 then
    Result := 'less than 1 MB'
  else
    Result := IntToStr(Megabytes) + ' MB';
end;

// Whether RecoveryStore has kept changes to a script that were never saved.
function HasChangesToRecover: Boolean;
var
  Found: TFindRec;
begin
  Result := FindFirst(DataFolder + '\recovery\*.s2a', Found);
  if Result then FindClose(Found);
end;

// Asks whether to delete the data too. No is the default, as the speech costs minutes to make.
function AskToDeleteData: Boolean;
var
  Question: String;
begin
  Question := 'Do you also want to delete your TaskAGI key, your settings and all the speech ' +
    'you have generated?' + #13#10#13#10;
  if HasChangesToRecover then
    Question := Question + 'There are also unsaved changes to a script, kept after ' +
      'script2audio closed unexpectedly. They would be deleted too.' + #13#10#13#10;
  Question := Question + 'Generating the speech again would use your TaskAGI minutes. This ' +
    'can''t be undone. Your scripts and exported audio are not affected.' + #13#10#13#10 +
    'The application will be uninstalled regardless, but if you choose No (suggested) all ' +
    'those things will still be here if you install script2audio again.' + #13#10#13#10 +
    'That data can be deleted at a later point by deleting the folder ' + DataFolder + ' (' +
    DescribeSize(SizeOfFolder(DataFolder)) + ').';
  Result := MsgBox(Question, mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

// Deletes the data, and what the GUI leaves in the folder of temporary files.
procedure DeleteAllData;
begin
  DelTree(GetTempDir + 'script2audio-update', True, True, True);
  DelTree(GetTempDir + 'script2audio-help', True, True, True);
  DelTree(DataFolder, True, True, True);
  if DirExists(DataFolder) then
    MsgBox('Some of your data couldn''t be deleted. You can delete the folder ' + DataFolder +
      ' yourself.', mbError, MB_OK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // This comes after the user has confirmed that they want to uninstall.
  if (CurUninstallStep = usUninstall) and not UninstallSilent and DirExists(DataFolder) then
    DeleteData := AskToDeleteData;
  if CurUninstallStep = usPostUninstall then begin
    RemoveFromPath(ExpandConstant('{app}'));
    if DeleteData then DeleteAllData;
  end;
end;
