#define MyAppName "FRiPendant"
#define MyAppVersion "2026.12.09"
#define MyAppPublisher "Zhao,Mengkang"
#define MyAppExeName "FRiPendant.exe"

[Setup]
AppId={{267B176E-6D8C-431C-B4FF-D1D9BDF12ADD}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}

; Install the application for all users.
DefaultDirName={autopf}\FRiPendant
PrivilegesRequired=admin

DisableDirPage=yes
DisableProgramGroupPage=yes
DefaultGroupName=FRiPendant

UninstallDisplayIcon={app}\bin\{#MyAppExeName}

OutputDir=Release
OutputBaseFilename=FRiPendantInstallV{#MyAppVersion}

SolidCompression=yes
WizardStyle=classic
SetupIconFile=icon\FRiPendant.ico

; Only English is available; do not show a language selection dialog.
ShowLanguageDialog=no

; Try to close the running application before replacing files.
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

; Custom messages used by the wizard pages and scripted dialogs.
[CustomMessages]
english.UifRestoredInstall=Previous selection restored. UIF will be installed and registered again.
english.UifRestoredSkip=Previous selection restored. UIF will be skipped; controls installed by ROBOGUIDE will be used.
english.UifNoRoboguide=ROBOGUIDE was not detected. Keep this option selected to install and register UIF.
english.UifRoboguideDetected=ROBOGUIDE was detected. Keep UIF unchecked to use the controls installed by ROBOGUIDE.
english.UifTitle=FANUC UIF Controls
english.UifSubTitle=UIF controls are used by the IE CGTP ECHO page.
english.UifOption=Install and register FANUC UIF controls
english.OcxTitle=OCX Component Registration
english.OcxSubTitle=Some registered OCX components have older versions.
english.OcxDesc=Select the components that should be registered again.
english.ForceRegPrefix=Force register
english.CurrentVersion=(current version:
english.VersionSuffix=.x)
english.Vc2008NotFound=The VC++ 2008 Redistributable installer was not found:
english.Vc2008StartFail=Failed to start the VC++ 2008 Redistributable installer.
english.Vc2008Failed=VC++ 2008 Redistributable installation failed. Error code:
english.InstallingVc2008=Installing Microsoft Visual C++ 2008 Redistributable...
english.Vc2013NotFound=The VC++ 2013 Redistributable installer was not found:
english.Vc2013StartFail=Failed to start the VC++ 2013 Redistributable installer.
english.Vc2013Failed=VC++ 2013 Redistributable installation failed. Error code:
english.InstallingVc2013=Installing Microsoft Visual C++ 2013 Redistributable...
english.Vc2022NotFound=The VC++ 2015-2022 Redistributable installer was not found:
english.Vc2022StartFail=Failed to start the VC++ 2015-2022 Redistributable installer.
english.Vc2022Failed=VC++ 2015-2022 Redistributable installation failed. Error code:
english.InstallingVc2022=Installing Microsoft Visual C++ 2015-2022 Redistributable...
english.InstallingWebView2=Installing Microsoft Edge WebView2 Runtime...
english.RegisteringUif=Registering FANUC UIF controls...
english.OcxNotFound=The OCX file was not found:
english.RegsvrStartFail=Failed to start regsvr32.exe for:
english.OcxRegFailed=OCX registration failed. Error code:
english.DotNetRequired=Microsoft .NET Framework 4.7.2 or later is required.
english.DotNetInstall=Install it and run this setup again.
english.CleaningUp=Cleaning up runtime installer files...
english.InstallCompleted=Installation completed.
english.UifRegFailed1=Some FANUC UIF components could not be registered.
english.UifRegFailed2=Installation completed, but the teach pendant screen may not display correctly.
english.UifRegFailed3=Please run the installer again and choose Repair.
english.WebView2Warn1=Microsoft Edge WebView2 Runtime was not installed or repaired.
english.WebView2Warn2=Installation completed. R-50iA screens may not display until WebView2 Runtime is available.

[Files]
; Main application files.
Source: "FRTeachPendant\bin\Release\*"; \
  DestDir: "{app}\bin"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; FANUC UIF files. Installed only when the user keeps the UIF option selected.
; Runtime dependencies are intentionally kept outside Support\UIF; each runtime
; family has its own directory under Support.
Source: "Support\UIF\*"; \
  DestDir: "{app}\Support\UIF"; \
  Flags: ignoreversion recursesubdirs createallsubdirs; \
  Check: ShouldInstallUif

; Visual Basic 6 runtime.
Source: "Support\VB6\*"; \
  DestDir: "{app}\Support\VB6"; \
  Flags: ignoreversion; \
  Check: ShouldInstallUif

; MFC42 runtime.
Source: "Support\MFC42\*"; \
  DestDir: "{app}\Support\MFC42"; \
  Flags: ignoreversion; \
  Check: ShouldInstallUif

; FANUC UserAppSettings dependency used by frtpdevice.dll.
Source: "Support\FANUCUserAppSettings\*"; \
  DestDir: "{app}\Support\FANUCUserAppSettings"; \
  Flags: ignoreversion; \
  Check: ShouldInstallUif

; KAREL project files.
Source: "KarelProject\release\*"; \
  DestDir: "{app}\bin\KAREL"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; VC++ 2008 Redistributable installer.
Source: "Support\VC2008\*"; \
  DestDir: "{app}\Support\VC2008"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; VC++ 2013 Redistributable installer.
Source: "Support\VC2013\*"; \
  DestDir: "{app}\Support\VC2013"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; VC++ 2015-2022 Redistributable installer. Required by mfc140u.dll,
; MSVCP140.dll and VCRUNTIME140.dll used by the current UIF controls.
Source: "Support\VC2022\*"; \
  DestDir: "{app}\Support\VC2022"; \
  Flags: ignoreversion recursesubdirs createallsubdirs; \
  Check: ShouldInstallUif

; Microsoft Edge WebView2 Runtime installer.
Source: "Support\WebView2\MicrosoftEdgeWebview2Setup.exe"; \
  DestDir: "{app}\Support\WebView2"; \
  Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; \
  Filename: "{app}\bin\{#MyAppExeName}"

Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; \
  Filename: "{uninstallexe}"

Name: "{autodesktop}\{#MyAppName}"; \
  Filename: "{app}\bin\{#MyAppExeName}"

[Code]

const
  { OCX type library registry keys. }
  TypeLibKey1 = 'TypeLib\{34F4C4DB-A64B-4D87-99DA-042F7FB7DEBA}';
  TypeLibKey2 = 'TypeLib\{71060659-0E45-11D3-81B6-0000E206D650}';
  TypeLibKey3 = 'TypeLib\{F8A2CDB9-DC5A-49D2-90D1-559CAB110FFA}';

  { Minimum required major version for OCX components. }
  OcxVersionRequired = 10;

  { Microsoft Edge WebView2 Runtime client ID. }
  WebView2ClientId = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

  { Persisted UIF choice so Repair/重修沿用之前的选择。 }
  UifChoiceUserKey = 'Software\FRTeachPendant';
  UifChoiceMachineKey = 'SOFTWARE\FRTeachPendant';
  UifChoiceValueName = 'InstallUIF';

  { Firewall rule names. Keeping them fixed lets us remove stale rules,
    including old inbound rules created by earlier installs, before adding
    exactly one outbound rule of each. }
  FirewallAppRule = 'FRiPendant';
  FirewallPort80Rule = 'FRiPendant TCP 80';
  FirewallPort21Rule = 'FRiPendant TCP 21';

var
  OcxForceRegPage: TInputOptionWizardPage;

  { Indexes of the OCX checkboxes. }
  OcxCheckIndex1: Integer;
  OcxCheckIndex2: Integer;
  OcxCheckIndex3: Integer;

  { Indicates whether a fatal installation error occurred. }
  InstallationFailed: Boolean;

  { UIF installation option page and checkbox index. }
  UifPage: TInputOptionWizardPage;
  UifCheckIndex: Integer;

  { Default UIF selection when ROBOGUIDE is not installed. }
  InstallUifByDefault: Boolean;

  { Non-fatal UIF registration failures during install or repair. }
  UifRegistrationFailures: Integer;

  { Non-fatal WebView2 installation/repair warning. }
  WebView2InstallWarning: Boolean;


{ Returns the registered path of an OCX component. }
function GetRegisteredOcxPath(const TypeLibKey: String): String;
begin
  Result := '';

  if RegQueryStringValue(
       HKCR,
       TypeLibKey + '\1.0\0\win32',
       '',
       Result) then
  begin
    { Ignore registry entries that point to a missing file. }
    if not FileExists(Result) then
      Result := '';
  end;
end;


{ Returns True when the OCX is registered and the registered file exists. }
function IsOcxRegistered(const TypeLibKey: String): Boolean;
begin
  Result := GetRegisteredOcxPath(TypeLibKey) <> '';
end;


{ Reads the major version from a file version resource. }
function GetFileMajorVersion(
  const FilePath: String;
  var MajorVersion: Cardinal): Boolean;
var
  VersionString: String;
  MajorString: String;
  DotPosition: Integer;
  VersionNumber: Integer;
begin
  Result := False;
  MajorVersion := 0;

  if not FileExists(FilePath) then
    Exit;

  if not GetVersionNumbersString(FilePath, VersionString) then
    Exit;

  if VersionString = '' then
    Exit;

  DotPosition := Pos('.', VersionString);

  if DotPosition > 1 then
    MajorString := Copy(VersionString, 1, DotPosition - 1)
  else
    MajorString := VersionString;

  VersionNumber := StrToIntDef(MajorString, -1);

  if VersionNumber < 0 then
    Exit;

  MajorVersion := Cardinal(VersionNumber);
  Result := True;
end;


{ ROBOGUIDE registers several FANUC keys. Any of these indicates that the UIF
  controls are already provided by ROBOGUIDE, so UIF installation is optional. }
function IsRoboguideInstalled(): Boolean;
begin
  Result :=
    RegKeyExists(HKLM32, 'SOFTWARE\FANUC\ROBOGUIDE') or
    RegKeyExists(HKLM64, 'SOFTWARE\FANUC\ROBOGUIDE') or
    RegKeyExists(HKLM32, 'SOFTWARE\FANUC\FANUC ROBOGUIDE') or
    RegKeyExists(HKLM64, 'SOFTWARE\FANUC\FANUC ROBOGUIDE') or
    RegKeyExists(HKCU, 'SOFTWARE\FANUC\ROBOGUIDE');
end;


{ Returns the current selection of the UIF checkbox. }
function ShouldInstallUif(): Boolean;
begin
  if (UifPage <> nil) and (UifCheckIndex >= 0) then
    Result := UifPage.Values[UifCheckIndex]
  else
    Result := InstallUifByDefault;
end;


{ Reads the UIF choice saved by a previous installation. Repair mode uses it
  so the previous decision is not silently changed. }
function ReadStoredInstallUifChoice(var Value: Boolean): Boolean;
var
  DwordValue: Cardinal;
begin
  Result := False;

  if RegQueryDWordValue(
       HKCU,
       UifChoiceUserKey,
       UifChoiceValueName,
       DwordValue) then
  begin
    Value := DwordValue <> 0;
    Result := True;
    Exit;
  end;

  if RegQueryDWordValue(
       HKLM32,
       UifChoiceMachineKey,
       UifChoiceValueName,
       DwordValue) then
  begin
    Value := DwordValue <> 0;
    Result := True;
  end;
end;


{ Stores the UIF choice for later Repair/修复 runs. }
procedure StoreInstallUifChoice(Value: Boolean);
var
  DwordValue: Cardinal;
begin
  if Value then
    DwordValue := 1
  else
    DwordValue := 0;

  RegWriteDWordValue(
    HKCU,
    UifChoiceUserKey,
    UifChoiceValueName,
    DwordValue);

  RegWriteDWordValue(
    HKLM32,
    UifChoiceMachineKey,
    UifChoiceValueName,
    DwordValue);
end;


{ .NET Framework 4.7.2 is required by FRiPendant and the WebView2 assembly. }
function IsDotNet472OrLater(): Boolean;
var
  Release: Cardinal;
begin
  Result := False;

  if RegQueryDWordValue(
       HKLM32,
       'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full',
       'Release',
       Release) and (Release >= 379893) then
  begin
    Result := True;
    Exit;
  end;

  if RegQueryDWordValue(
       HKLM64,
       'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full',
       'Release',
       Release) then
    Result := Release >= 379893;
end;


{ Creates the UIF option page and the optional OCX re-registration page. }
procedure InitializeWizard();
var
  MajorVersion: Cardinal;
  RegisteredPath: String;
  NeedOcxPage: Boolean;
  UifDescription: String;
  StoredChoice: Boolean;
  ChoiceStored: Boolean;
begin
  InstallationFailed := False;
  UifRegistrationFailures := 0;
  WebView2InstallWarning := False;

  UifPage := nil;
  UifCheckIndex := -1;

  ChoiceStored := ReadStoredInstallUifChoice(StoredChoice);
  if ChoiceStored then
    InstallUifByDefault := StoredChoice
  else
    InstallUifByDefault := not IsRoboguideInstalled();

  if ChoiceStored then
  begin
    if InstallUifByDefault then
      UifDescription := CustomMessage('UifRestoredInstall')
    else
      UifDescription := CustomMessage('UifRestoredSkip');
  end
  else if InstallUifByDefault then
    UifDescription := CustomMessage('UifNoRoboguide')
  else
    UifDescription := CustomMessage('UifRoboguideDetected');

  UifPage := CreateInputOptionPage(
    wpSelectComponents,
    CustomMessage('UifTitle'),
    CustomMessage('UifSubTitle'),
    UifDescription,
    False,
    False);

  UifCheckIndex := UifPage.Add(
    CustomMessage('UifOption'));

  UifPage.Values[UifCheckIndex] := InstallUifByDefault;

  { When ROBOGUIDE is present, skip the old-version force-registration page. }
  if not InstallUifByDefault then
    Exit;

  OcxCheckIndex1 := -1;
  OcxCheckIndex2 := -1;
  OcxCheckIndex3 := -1;
  NeedOcxPage := False;

  { Check the first OCX component. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey1);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
    NeedOcxPage := True;

  { Check the second OCX component. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey2);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
    NeedOcxPage := True;

  { Check the third OCX component. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey3);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
    NeedOcxPage := True;

  { Do not create the page when no old OCX version was found. }
  if not NeedOcxPage then
    Exit;

  OcxForceRegPage := CreateInputOptionPage(
    wpSelectComponents,
    CustomMessage('OcxTitle'),
    CustomMessage('OcxSubTitle'),
    CustomMessage('OcxDesc'),
    False,
    False);

  { Add the first OCX option. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey1);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
  begin
    OcxCheckIndex1 := OcxForceRegPage.Add(
      CustomMessage('ForceRegPrefix') + ' fripendant.ocx ' +
      CustomMessage('CurrentVersion') + ' ' +
      IntToStr(MajorVersion) + CustomMessage('VersionSuffix'));

    OcxForceRegPage.Values[OcxCheckIndex1] := True;
  end;

  { Add the second OCX option. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey2);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
  begin
    OcxCheckIndex2 := OcxForceRegPage.Add(
      CustomMessage('ForceRegPrefix') + ' fripcontrols.ocx ' +
      CustomMessage('CurrentVersion') + ' ' +
      IntToStr(MajorVersion) + CustomMessage('VersionSuffix'));

    OcxForceRegPage.Values[OcxCheckIndex2] := True;
  end;

  { Add the third OCX option. }
  RegisteredPath := GetRegisteredOcxPath(TypeLibKey3);

  if (RegisteredPath <> '') and
     GetFileMajorVersion(RegisteredPath, MajorVersion) and
     (MajorVersion < OcxVersionRequired) then
  begin
    OcxCheckIndex3 := OcxForceRegPage.Add(
      CustomMessage('ForceRegPrefix') + ' frtreeview.ocx ' +
      CustomMessage('CurrentVersion') + ' ' +
      IntToStr(MajorVersion) + CustomMessage('VersionSuffix'));

    OcxForceRegPage.Values[OcxCheckIndex3] := True;
  end;
end;


{ Marks the installation as failed. }
procedure MarkInstallationAsFailed();
begin
  InstallationFailed := True;
end;


{ Returns True only when no fatal installation error occurred. }
function IsInstallationSuccessful(): Boolean;
begin
  Result := not InstallationFailed;
end;


{ Hides the Finished page after a fatal installation error. }
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;

  if (PageID = wpFinished) and InstallationFailed then
    Result := True;
end;


{ Returns True when the specified OCX option is selected. }
function IsForceChecked(CheckIndex: Integer): Boolean;
begin
  Result :=
    (OcxForceRegPage <> nil) and
    (CheckIndex >= 0) and
    OcxForceRegPage.Values[CheckIndex];
end;


{ Removes every FRiPendant firewall rule, including stale duplicates left
  behind by earlier installs or repairs. netsh deletes all rules matching
  the given name, so this is also the cleanup path for old rule variants. }
procedure RemoveFirewallRules();
var
  ResultCode: Integer;
begin
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallAppRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort80Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort21Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;


{ Creates exactly one firewall rule for the application and one per remote
  port. FRiPendant is the client and connects out to the robot controller,
  so these must be outbound (dir=out) rules. Called on every install/repair:
  deleting first guarantees no duplicates and removes old inbound rules. }
procedure EnsureFirewallRules();
var
  ResultCode: Integer;
  AppExe: String;
begin
  RemoveFirewallRules();

  AppExe := ExpandConstant('{app}\bin\{#MyAppExeName}');

  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallAppRule +
    '" dir=out action=allow program="' + AppExe +
    '" enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { TCP 80 - ECHO pages on the robot controller (remote port). }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort80Rule +
    '" dir=out action=allow protocol=TCP remoteport=80 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { TCP 21 - FTP Utilities on the robot controller (remote port). }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort21Rule +
    '" dir=out action=allow protocol=TCP remoteport=21 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;


{ Removes files, shortcuts, and firewall rules after a failed installation. }
procedure CleanupFailedInstallation();
var
  AppPath: String;
  DesktopShortcut: String;
  StartMenuShortcut: String;
  UninstallShortcut: String;
begin
  AppPath := ExpandConstant('{app}');

  { Remove every firewall rule created by the installer. }
  RemoveFirewallRules();

  { Remove the desktop shortcut. }
  DesktopShortcut := ExpandConstant(
    '{autodesktop}\{#MyAppName}.lnk');

  if FileExists(DesktopShortcut) then
    DeleteFile(DesktopShortcut);

  { Remove the Start Menu shortcut. }
  StartMenuShortcut := ExpandConstant(
    '{group}\{#MyAppName}.lnk');

  if FileExists(StartMenuShortcut) then
    DeleteFile(StartMenuShortcut);

  { Remove the uninstaller shortcut. }
  UninstallShortcut := ExpandConstant(
    '{group}\{cm:UninstallProgram,{#MyAppName}}.lnk');

  if FileExists(UninstallShortcut) then
    DeleteFile(UninstallShortcut);

  { Remove the complete application directory. }
  if DirExists(AppPath) then
    DelTree(AppPath, True, True, True);
end;


{ Returns True for successful or acceptable runtime installer results. }
function IsSuccessfulRuntimeResult(ResultCode: Integer): Boolean;
begin
  Result :=
    (ResultCode = 0) or
    (ResultCode = 3010) or
    (ResultCode = 1638) or
    (ResultCode = 5100);
end;


{ Installs VC++ 2008 every time without checking the registry. }
procedure InstallVC2008();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  InstallerPath := ExpandConstant(
    '{app}\Support\VC2008\vcredist_x86.exe');

  if not FileExists(InstallerPath) then
  begin
    MsgBox(
      CustomMessage('Vc2008NotFound') + #13#10 + InstallerPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallingVc2008');
  WizardForm.Refresh;

  if not Exec(
       InstallerPath,
       '/q /norestart',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2008StartFail'),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  if not IsSuccessfulRuntimeResult(ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2008Failed') + ' ' +
      IntToStr(ResultCode),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;
end;


{ Installs VC++ 2013 every time without checking the registry. }
procedure InstallVC2013();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  InstallerPath := ExpandConstant(
    '{app}\Support\VC2013\vcredist_x86.exe');

  if not FileExists(InstallerPath) then
  begin
    MsgBox(
      CustomMessage('Vc2013NotFound') + #13#10 + InstallerPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallingVc2013');
  WizardForm.Refresh;

  if not Exec(
       InstallerPath,
       '/install /quiet /norestart',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2013StartFail'),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  if not IsSuccessfulRuntimeResult(ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2013Failed') + ' ' +
      IntToStr(ResultCode),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;
end;


{ Installs VC++ 2015-2022 Redistributable when UIF controls are installed. }
procedure InstallVC2022();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  InstallerPath := ExpandConstant(
    '{app}\Support\VC2022\vcredist.x86.exe');

  if not FileExists(InstallerPath) then
  begin
    MsgBox(
      CustomMessage('Vc2022NotFound') + #13#10 + InstallerPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallingVc2022');
  WizardForm.Refresh;

  if not Exec(
       InstallerPath,
       '/install /quiet /norestart',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2022StartFail'),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  if not IsSuccessfulRuntimeResult(ResultCode) then
  begin
    MsgBox(
      CustomMessage('Vc2022Failed') + ' ' +
      IntToStr(ResultCode),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;
end;


{ Checks whether Microsoft Edge WebView2 Runtime is installed. }
function IsWebView2RuntimeInstalled(): Boolean;
var
  Version: String;
begin
  Result := False;

  { Check the 64-bit machine registry. }
  if RegQueryStringValue(
       HKLM64,
       'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2ClientId,
       'pv',
       Version) then
  begin
    Result := (Version <> '') and (Version <> '0.0.0.0');

    if Result then
      Exit;
  end;

  { Check the 32-bit machine registry. }
  if RegQueryStringValue(
       HKLM32,
       'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2ClientId,
       'pv',
       Version) then
  begin
    Result := (Version <> '') and (Version <> '0.0.0.0');

    if Result then
      Exit;
  end;

  { Check the current-user registry. }
  if RegQueryStringValue(
       HKCU,
       'Software\Microsoft\EdgeUpdate\Clients\' + WebView2ClientId,
       'pv',
       Version) then
    Result := (Version <> '') and (Version <> '0.0.0.0');
end;


{ Installs WebView2 only when it is not already installed.

  Running the Evergreen bootstrapper over an existing or phantom WebView2
  registration may fail with 0x80040C01. We therefore do not force it on
  every setup/repair run. WebView2 startup problems are handled by the
  application's own recovery logic. }
procedure InstallWebView2IfNeeded();
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  if IsWebView2RuntimeInstalled() then
  begin
    Log('WebView2 Runtime is already installed; skipping bootstrapper.');
    Exit;
  end;

  InstallerPath := ExpandConstant(
    '{app}\Support\WebView2\MicrosoftEdgeWebview2Setup.exe');

  if not FileExists(InstallerPath) then
  begin
    Log('WebView2 Runtime installer not found: ' + InstallerPath);
    WebView2InstallWarning := True;
    Exit;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallingWebView2');
  WizardForm.Refresh;

  if not Exec(
       InstallerPath,
       '/silent /install /norestart',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    Log('Failed to start WebView2 Runtime installer.');
    WebView2InstallWarning := True;
    Exit;
  end;

  { 0 means success; 3010 means success with reboot required. }
  if (ResultCode <> 0) and (ResultCode <> 3010) then
  begin
    Log('WebView2 Runtime installation failed. Error code: ' + IntToStr(ResultCode));
    WebView2InstallWarning := True;
    Exit;
  end;

  if not IsWebView2RuntimeInstalled() then
  begin
    Log('WebView2 Runtime installation completed but could not be verified.');
    WebView2InstallWarning := True;
  end;
end;


{ Tries to register one self-registering UIF component. Registration failures
  are non-fatal: setup completes and records the failure so Repair/修复 can be
  run later. This mirrors how normal software repair works instead of forcing
  a rollback for an optional COM component. }
function TryRegisterUifComponent(const ComponentPath: String): Boolean;
var
  ResultCode: Integer;
begin
  Result := False;

  if not FileExists(ComponentPath) then
  begin
    Log('UIF registration skipped, file not found: ' + ComponentPath);
    Exit;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('RegisteringUif');
  WizardForm.Refresh;

  if not Exec(
       'regsvr32.exe',
       '/s "' + ComponentPath + '"',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    Log('Failed to start regsvr32.exe for: ' + ComponentPath);
    Exit;
  end;

  Result := ResultCode = 0;
  if not Result then
    Log('UIF registration failed, code ' + IntToStr(ResultCode) + ': ' + ComponentPath);
end;


{ Registers an additional self-registering UIF component when present. }
procedure RegisterOptionalUifFile(const FileName: String);
var
  ComponentPath: String;
begin
  ComponentPath := ExpandConstant('{app}\Support\UIF\' + FileName);

  if not FileExists(ComponentPath) then
  begin
    Log('Optional UIF component not found: ' + FileName);
    Exit;
  end;

  if not TryRegisterUifComponent(ComponentPath) then
    Inc(UifRegistrationFailures);
end;


{ VB6 and MFC42 runtime DLLs are self-registering in the iPendantControls
  installer. They are installed under their own Support directories. }
procedure RegisterUifRuntimeFiles();
begin
  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\VB6\msvbvm60.dll')) then
    Inc(UifRegistrationFailures);

  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\VB6\COMCAT.DLL')) then
    Inc(UifRegistrationFailures);

  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\MFC42\MFC42.DLL')) then
    Inc(UifRegistrationFailures);

  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\MFC42\MFC42U.DLL')) then
    Inc(UifRegistrationFailures);
end;


{ iPendantControls "Shared UIF Self Reg" file group is registered first.
  The "Shared UIF No Self Reg" files are only copied by the [Files] section. }
procedure RegisterUifSelfRegisteredFiles();
begin
  { iPendantControls V9.30_B Shared UIF Self Reg group. }
  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\UIF\fripendant.ocx')) then
    Inc(UifRegistrationFailures);

  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\UIF\fripcontrols.ocx')) then
    Inc(UifRegistrationFailures);

  if not TryRegisterUifComponent(
       ExpandConstant('{app}\Support\UIF\frtreeview.ocx')) then
    Inc(UifRegistrationFailures);

  { Optional screen/device components. }
  RegisterOptionalUifFile('frtpdevice.dll');
  RegisterOptionalUifFile('frrnselect.ocx');
  RegisterOptionalUifFile('FRVirtualCGTP.ocx');
  RegisterOptionalUifFile('frvirtualtp.ocx');
  RegisterOptionalUifFile('visionwebcontrols.ocx');
  RegisterOptionalUifFile('FRImageDisplayW32.ocx');
end;


{ Registers an OCX when registration is missing or force registration is selected. }
procedure RegisterOcxIfNeeded(
  const OcxPath: String;
  const TypeLibKey: String;
  ForceRegister: Boolean);
var
  ResultCode: Integer;
  ShouldRegister: Boolean;
begin
  if not FileExists(OcxPath) then
  begin
    MsgBox(
      CustomMessage('OcxNotFound') + #13#10 + OcxPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  { Register when forced or when the OCX is not currently registered. }
  ShouldRegister :=
    ForceRegister or
    (not IsOcxRegistered(TypeLibKey));

  if not ShouldRegister then
    Exit;

  if not Exec(
       'regsvr32.exe',
       '/s "' + OcxPath + '"',
       '',
       SW_HIDE,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    MsgBox(
      CustomMessage('RegsvrStartFail') + #13#10 +
      OcxPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  if ResultCode <> 0 then
  begin
    MsgBox(
      CustomMessage('OcxRegFailed') + ' ' +
      IntToStr(ResultCode) + #13#10 +
      OcxPath,
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;
end;


{ Executes runtime installation, OCX registration, and cleanup. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  CleanupPath: String;
begin
  if CurStep <> ssPostInstall then
    Exit;

  if not IsDotNet472OrLater() then
  begin
    MsgBox(
      CustomMessage('DotNetRequired') + #13#10 +
      CustomMessage('DotNetInstall'),
      mbError,
      MB_OK);

    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  { Always install VC++ 2008 and VC++ 2013. }
  InstallVC2008();
  InstallVC2013();

  { Register only the UIF files selected by the user. The file groups and
    registration behavior are taken from iPendantControls_V9.30_B and from
    the self-registration exports of the additional UIF components. }
  if ShouldInstallUif then
  begin
    InstallVC2022();
    RegisterUifRuntimeFiles();
    RegisterUifSelfRegisteredFiles();
  end;

  { Install or repair WebView2 Runtime. Re-running the bootstrapper also
    repairs a damaged WebView2 COM registration (HRESULT 0x80080005). }
  InstallWebView2IfNeeded();

  { Remember the choice so Repair/修复 keeps the same UIF state. }
  StoreInstallUifChoice(ShouldInstallUif);

  { Refresh firewall rules. Deleting first guarantees one rule per target
    even after repeated installs or repairs. }
  EnsureFirewallRules();

  WizardForm.StatusLabel.Caption :=
    CustomMessage('CleaningUp');
  WizardForm.Refresh;

  { Remove VC++ 2008 installer files after installation. }
  CleanupPath := ExpandConstant('{app}\Support\VC2008');

  if DirExists(CleanupPath) then
    DelTree(CleanupPath, True, True, True);

  { Remove VC++ 2013 installer files after installation. }
  CleanupPath := ExpandConstant('{app}\Support\VC2013');

  if DirExists(CleanupPath) then
    DelTree(CleanupPath, True, True, True);

  { Remove VC++ 2015-2022 installer files after installation. }
  CleanupPath := ExpandConstant('{app}\Support\VC2022');

  if DirExists(CleanupPath) then
    DelTree(CleanupPath, True, True, True);

  { Remove WebView2 installer files after installation. }
  CleanupPath := ExpandConstant('{app}\Support\WebView2');

  if DirExists(CleanupPath) then
    DelTree(CleanupPath, True, True, True);

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallCompleted');
  WizardForm.Refresh;

  if ShouldInstallUif and (UifRegistrationFailures > 0) then
    MsgBox(
      CustomMessage('UifRegFailed1') + #13#10 +
      CustomMessage('UifRegFailed2') + #13#10 +
      CustomMessage('UifRegFailed3'),
      mbError,
      MB_OK);

  if WebView2InstallWarning then
    MsgBox(
      CustomMessage('WebView2Warn1') + #13#10 +
      CustomMessage('WebView2Warn2'),
      mbError,
      MB_OK);
end;


{ Removes the firewall rules when the application is uninstalled. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RemoveFirewallRules();
end;


[Run]
; Firewall rules are created in CurStepChanged (ssPostInstall) so every
; install/repair removes stale rules first and leaves exactly one of each.

; Launch the application only after a successful installation.
Filename: "{app}\bin\{#MyAppExeName}"; \
  Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; \
  Flags: nowait postinstall skipifsilent; \
  Check: IsInstallationSuccessful


[UninstallRun]
; Firewall rules are removed in CurUninstallStepChanged (usPostUninstall).


[UninstallDelete]
; Remove the complete application directory during uninstallation.
Type: filesandordirs; Name: "{app}"