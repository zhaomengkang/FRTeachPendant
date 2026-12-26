#define MyAppName "FRiPendant"
#define MyAppVersion "2026.12.25"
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

; Custom messages used by the scripted dialogs.
[CustomMessages]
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
english.UifRegFailed2=Installation failed and all copied files have been removed. Please check the UIF components and run the installer again.
english.WebView2NotFound=The WebView2 Runtime installer was not found:
english.WebView2StartFail=Failed to start the WebView2 Runtime installer.
english.WebView2Failed=WebView2 Runtime installation failed. Error code:
english.WebView2VerifyFail=WebView2 Runtime installation completed but could not be verified.

[Dirs]
; The merged configuration (config.xml: language + device library) is stored
; next to the executable in {app}\bin. Grant write access so a standard user
; can persist configuration at runtime.
Name: "{app}"; Permissions: users-modify

[Files]
; Main application files. The generated config.xml is excluded here and
; installed from the default template below on every run.
Source: "FRTeachPendant\bin\Release\*"; \
  Excludes: "config.xml,devices.xml,robot_ip.txt,diagnostic.log"; \
  DestDir: "{app}\bin"; \
  Flags: ignoreversion recursesubdirs createallsubdirs

; Default configuration (language + empty device library). Installed only when
; no config.xml exists so upgrades and repairs preserve the user's settings.
Source: "Config\config.xml"; \
  DestDir: "{app}\bin"; \
  Flags: onlyifdoesntexist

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

procedure ConfigureIeFirewallExceptions(); forward;

const
  { OCX type library registry keys. }
  TypeLibKey1 = 'TypeLib\{34F4C4DB-A64B-4D87-99DA-042F7FB7DEBA}';
  TypeLibKey2 = 'TypeLib\{71060659-0E45-11D3-81B6-0000E206D650}';
  TypeLibKey3 = 'TypeLib\{F8A2CDB9-DC5A-49D2-90D1-559CAB110FFA}';

  { Microsoft Edge WebView2 Runtime client ID. }
  WebView2ClientId = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

  { Firewall rule names. Keeping them fixed lets us remove stale rules,
    including old inbound rules created by earlier installs, before adding
    exactly one outbound rule of each. }
  FirewallAppRule = 'FRiPendant';
  FirewallWebView2Rule = 'FRiPendant WebView2';
  FirewallPort80Rule = 'FRiPendant TCP 80';
  FirewallPort21Rule = 'FRiPendant TCP 21';
  FirewallPort3080Rule = 'FRiPendant TCP 3080';
  FirewallPort60005Rule = 'FRiPendant TCP 60005';
  FirewallPort60005InRule = 'FRiPendant TCP 60005 In';
  FirewallPort60005OutRule = 'FRiPendant TCP 60005 Out';
  FirewallPort60006InRule = 'FRiPendant TCP 60006 In';
  FirewallPort60006OutRule = 'FRiPendant TCP 60006 Out';
  FirewallIeInRule = 'FRiPendant IE iPendant 60005/60006 In';
  FirewallIe64InRule = 'FRiPendant IE iPendant 60005/60006 In (64-bit)';
  FirewallIeOutRule = 'FRiPendant IE Out';
  FirewallIe64OutRule = 'FRiPendant IE Out (64-bit)';
  FirewallFtpPasvRule = 'FRiPendant FTP PASV';
  IePublicBlockRule = 'Internet Explorer';

  { Minimal IE Trusted Sites mapping so the FANUC ECHO ActiveX control is
    allowed on private controller networks without changing global zone flags. }
  IeZoneMapRangesKey = 'Software\Microsoft\Windows\CurrentVersion\Internet Settings\ZoneMap\Ranges';

var
  { Indicates whether a fatal installation error occurred. }
  InstallationFailed: Boolean;

  { True when no UIF registration was found; UIF is installed automatically. }
  InstallUifByDefault: Boolean;

  { Fatal UIF registration failures during install or repair. }
  UifRegistrationFailures: Integer;

  { Detailed list of components that failed to register. }
  UifFailureDetails: String;

  { Original process PATH, restored after UIF registration. }
  OriginalProcessPath: String;



{ WinAPI used to extend PATH only for the lifetime of the setup process.
  regsvr32 resolves a component's dependencies with the standard DLL search
  order, which does not include sibling Support directories. }
procedure SetEnvVar(const Name, Value: String);
external 'SetEnvironmentVariableW@kernel32.dll stdcall';

{ Pauses the setup process for the given number of milliseconds. Used to
  wait for WebView2's asynchronous background installer to finish. }
procedure Sleep(Milliseconds: Cardinal);
external 'Sleep@kernel32.dll stdcall';


{ Returns the current process PATH. }
function GetEnvVar(const Name: String): String;
begin
  Result := ExpandConstant('{%' + Name + '}');
end;


{ Prepends every UIF dependency directory to the process PATH so regsvr32
  can load each OCX/DLL and its imports. Returns the previous PATH so the
  caller can restore it after registration. }
function AddUifDirsToPath(): String;
var
  AppPath: String;
  AdditionalDirs: String;
begin
  Result := GetEnvVar('PATH');
  AppPath := ExpandConstant('{app}');

  AdditionalDirs :=
    AppPath + '\Support\UIF;' +
    AppPath + '\Support\VB6;' +
    AppPath + '\Support\MFC42;';

  SetEnvVar('PATH', AdditionalDirs + Result);
end;


{ Restores the process PATH saved by AddUifDirsToPath. }
procedure RestoreUifPath(const PreviousPath: String);
begin
  SetEnvVar('PATH', PreviousPath);
end;


{ Extracts the file name from a full path for readable error messages. }
function FileNameOnly(const Path: String): String;
var
  I: Integer;
begin
  Result := Path;
  for I := Length(Path) downto 1 do
    if (Path[I] = '\') or (Path[I] = '/') then
    begin
      Result := Copy(Path, I + 1, Length(Path) - I);
      Exit;
    end;
end;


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


{ Returns True when all three UIF controls are already registered.
  A partial registration counts as missing so that a repair can restore it. }
function AreUifControlsRegistered(): Boolean;
begin
  Result :=
    IsOcxRegistered(TypeLibKey1) and
    IsOcxRegistered(TypeLibKey2) and
    IsOcxRegistered(TypeLibKey3);
end;


{ UIF is installed automatically when no control registration was found. }
function ShouldInstallUif(): Boolean;
begin
  Result := InstallUifByDefault;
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


{ Detects UIF registration automatically; no selection page is shown. }
procedure InitializeWizard();
begin
  InstallationFailed := False;
  UifRegistrationFailures := 0;
  UifFailureDetails := '';
  OriginalProcessPath := '';

  { Auto-install UIF only when its controls are not registered yet.
    An existing registration means UIF is skipped. }
  InstallUifByDefault := not AreUifControlsRegistered();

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


{ Returns the installed WebView2 msedgewebview2.exe path. WebView2 renders
  the ECHO page in its own process, so an application-scoped rule for
  FRiPendant.exe alone does not cover that traffic. }
function GetWebView2Exe(): String;
var
  Root: String;
  FindRec: TFindRec;
  Candidate: String;
begin
  Result := '';

  if not RegQueryStringValue(
       HKLM32,
       'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2ClientId,
       'location',
       Root) then
  begin
    if not RegQueryStringValue(
         HKLM64,
         'SOFTWARE\Microsoft\EdgeUpdate\Clients\' + WebView2ClientId,
         'location',
         Root) then
      Exit;
  end;

  if Root = '' then
    Exit;

  if FindFirst(AddBackslash(Root) + '*', FindRec) then
  begin
    try
      repeat
        Candidate := AddBackslash(AddBackslash(Root) + FindRec.Name) + 'msedgewebview2.exe';
        if FileExists(Candidate) then
        begin
          Result := Candidate;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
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
    'advfirewall firewall delete rule name="' + FirewallWebView2Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort80Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort21Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort3080Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort60005Rule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort60005InRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort60005OutRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort60006InRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallPort60006OutRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallIeInRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallIe64InRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallIeOutRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallIe64OutRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall delete rule name="' + FirewallFtpPasvRule + '"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;


{ Creates the firewall rules required by FRiPendant. Most traffic is
  outbound to the controller, but FANUC ECHO calls back into the PC on
  TCP 60005/60006, so those ports also need inbound rules. FTP uses PASV,
  whose data port is negotiated dynamically; the application-scoped PASV
  rule covers those high ports. WebView2 renders the ECHO page in a
  separate process and therefore gets its own outbound rule. }
procedure EnsureFirewallRules();
var
  ResultCode: Integer;
  AppExe: String;
  WebView2Exe: String;
  Ie32Exe: String;
  Ie64Exe: String;
begin
  RemoveFirewallRules();

  AppExe := ExpandConstant('{app}\bin\{#MyAppExeName}');
  WebView2Exe := GetWebView2Exe();

  { Main executable: all outbound traffic, including FTP PASV data ports. }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallAppRule +
    '" dir=out action=allow program="' + AppExe +
    '" enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { WebView2 process: ECHO page and its subresources. }
  if WebView2Exe <> '' then
    Exec(
      'netsh.exe',
      'advfirewall firewall add rule name="' + FirewallWebView2Rule +
      '" dir=out action=allow program="' + WebView2Exe +
      '" enable=yes profile=domain,private,public',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { Explicit FTP PASV data range, scoped to FRiPendant.exe. }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallFtpPasvRule +
    '" dir=out action=allow program="' + AppExe +
    '" protocol=TCP remoteport=1024-65535 enable=yes profile=domain,private,public',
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

  { TCP 3080 - CGTP service on the robot controller (remote port). }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort3080Rule +
    '" dir=out action=allow protocol=TCP remoteport=3080 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { Keep the old outbound-only 60005 rule name for compatibility, then add
    the complete bidirectional 60005/60006 rule set. }
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort60005Rule +
    '" dir=out action=allow protocol=TCP remoteport=60005 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  if Exec(
       'netsh.exe',
       'advfirewall firewall add rule name="' + FirewallPort60005InRule +
       '" dir=in action=allow protocol=TCP localport=60005 enable=yes profile=domain,private,public',
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Log('Firewall rule ' + FirewallPort60005InRule +
      ' created (exit code ' + IntToStr(ResultCode) + ')')
  else
    Log('Failed to run netsh for ' + FirewallPort60005InRule);
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort60005OutRule +
    '" dir=out action=allow protocol=TCP remoteport=60005 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort60006InRule +
    '" dir=in action=allow protocol=TCP localport=60006 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(
    'netsh.exe',
    'advfirewall firewall add rule name="' + FirewallPort60006OutRule +
    '" dir=out action=allow protocol=TCP remoteport=60006 enable=yes profile=domain,private,public',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { FANUC ECHO ActiveX listens on TCP 60005/60006 inside iexplore.exe and
    accepts the controller's inbound iPendant login. Explicit program-scoped
    allow rules keep IE unblocked even on machines where a policy overrides
    the port-wide rules above. }
  Ie32Exe := ExpandConstant('{pf32}\Internet Explorer\iexplore.exe');
  if FileExists(Ie32Exe) then
    Exec(
      'netsh.exe',
      'advfirewall firewall add rule name="' + FirewallIeInRule +
      '" dir=in action=allow program="' + Ie32Exe +
      '" protocol=TCP localport=60005,60006 enable=yes profile=domain,private,public',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  Ie64Exe := ExpandConstant('{pf64}\Internet Explorer\iexplore.exe');
  if FileExists(Ie64Exe) then
    Exec(
      'netsh.exe',
      'advfirewall firewall add rule name="' + FirewallIe64InRule +
      '" dir=in action=allow program="' + Ie64Exe +
      '" protocol=TCP localport=60005,60006 enable=yes profile=domain,private,public',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  ConfigureIeFirewallExceptions();
end;


{ Windows ships two built-in inbound Block rules named "Internet Explorer"
  for the 32-bit iexplore.exe on the Public profile (TCP and UDP, all ports).
  Windows Firewall gives Block precedence over Allow, so those rules silently
  override the port-scoped 60005/60006 allow rules above whenever the PC-to-
  controller adapter is classified as a Public network (Hyper-V/VMware default
  switches are). The FANUC ECHO ActiveX lives in the 32-bit IE tab process and
  receives the controller's TCP 60005/60006 callback there, so the ECHO panel
  stays blank while ordinary browsers (which use Edge) still work.
  Disable only those two Public-profile block rules; our own allow rules still
  restrict inbound traffic to TCP 60005/60006. Also allow IE outbound so no
  default-outbound-block policy can stop it from loading echo.htm. }
procedure ConfigureIeFirewallExceptions();
var
  ResultCode: Integer;
  Ie32Exe, Ie64Exe: String;
begin
  Exec(
    'netsh.exe',
    'advfirewall firewall set rule name="' + IePublicBlockRule +
    '" dir=in profile=public new enable=no',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  Ie32Exe := ExpandConstant('{pf32}\Internet Explorer\iexplore.exe');
  if FileExists(Ie32Exe) then
    Exec(
      'netsh.exe',
      'advfirewall firewall add rule name="' + FirewallIeOutRule +
      '" dir=out action=allow program="' + Ie32Exe +
      '" enable=yes profile=domain,private,public',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  Ie64Exe := ExpandConstant('{pf64}\Internet Explorer\iexplore.exe');
  if FileExists(Ie64Exe) then
    Exec(
      'netsh.exe',
      'advfirewall firewall add rule name="' + FirewallIe64OutRule +
      '" dir=out action=allow program="' + Ie64Exe +
      '" enable=yes profile=domain,private,public',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;


{ Re-enable the built-in IE Public block rules on uninstall so the machine's
  original firewall posture is restored. }
procedure RestoreIeFirewallExceptions();
var
  ResultCode: Integer;
begin
  Exec(
    'netsh.exe',
    'advfirewall firewall set rule name="' + IePublicBlockRule +
    '" dir=in profile=public new enable=yes',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;


{ Maps RFC1918 controller subnets and loopback to IE Trusted Sites (Zone 2).
  Matches the known-good FANUC reference machine: only ZoneMap\Ranges\RangeN
  entries with ":Range" and http=2 are written; no global zone policies and
  no HKLM keys are touched. Existing user ranges are preserved; an existing
  entry for the same prefix is reused and its http value normalized to 2. }
procedure ConfigureIeTrustedRanges();
var
  Prefixes: TStringList;
  SubKey, Existing, IeMainKey: String;
  i, n, Applied: Integer;
  TpgValue: Cardinal;
  Found: Boolean;
begin
  Applied := 0;
  Prefixes := TStringList.Create();
  try
    Prefixes.Add('127.0.0.1');
    Prefixes.Add('10.');
    for i := 16 to 31 do
      Prefixes.Add('172.' + IntToStr(i) + '.');
    Prefixes.Add('192.168.');

    for i := 0 to Prefixes.Count - 1 do
    begin
      Found := False;

      { Reuse a RangeN already mapped to this prefix. }
      for n := 1 to 99 do
      begin
        SubKey := IeZoneMapRangesKey + '\Range' + IntToStr(n);
        if not RegKeyExists(HKCU, SubKey) then
          Continue;
        Existing := '';
        RegQueryStringValue(HKCU, SubKey, ':Range', Existing);
        if Existing = Prefixes[i] then
        begin
          Found := RegWriteDWordValue(HKCU, SubKey, 'http', 2);
          if Found then
            Inc(Applied)
          else
            Log('Failed to set IE Zone 2 for ' + Prefixes[i] + ' at ' + SubKey);
          Break;
        end;
      end;

      { Otherwise allocate the first unused RangeN slot. }
      if not Found then
      begin
        for n := 1 to 99 do
        begin
          SubKey := IeZoneMapRangesKey + '\Range' + IntToStr(n);
          if RegKeyExists(HKCU, SubKey) then
          begin
            Existing := '';
            RegQueryStringValue(HKCU, SubKey, ':Range', Existing);
            if Existing <> '' then
              Continue;
          end;
          if RegWriteStringValue(HKCU, SubKey, ':Range', Prefixes[i]) and
             RegWriteDWordValue(HKCU, SubKey, 'http', 2) then
          begin
            Log('Added IE Trusted Sites range: ' + Prefixes[i] + ' -> ' + SubKey);
            Found := True;
            Inc(Applied);
          end
          else
            Log('Failed to add IE Trusted Sites range: ' + Prefixes[i]);
          Break;
        end;
        if not Found then
          Log('No free ZoneMap Range slot for ' + Prefixes[i]);
      end;
    end;
  finally
    Prefixes.Free();
  end;
  Log('Configured ' + IntToStr(Applied) + '/' + IntToStr(19) +
    ' IE Trusted Sites (Zone 2) ranges');

  { IE10+ manager is always 64-bit; the 32-bit FANUC UIF ActiveX controls
    run in a 32-bit tab process. TabProcGrowth=0 forces tabs into the 64-bit
    manager and breaks those controls (KB 2716529). Only normalize an
    explicit 0; leave unset or larger values untouched. }
  IeMainKey := 'Software\Microsoft\Internet Explorer\Main';
  if RegQueryDWordValue(HKCU, IeMainKey, 'TabProcGrowth', TpgValue) then
  begin
    if TpgValue = 0 then
    begin
      if RegWriteDWordValue(HKCU, IeMainKey, 'TabProcGrowth', 1) then
        Log('Reset IE TabProcGrowth from 0 to 1 for 32-bit ActiveX tabs')
      else
        Log('Failed to reset IE TabProcGrowth');
    end;
  end;
end;


{ Removes files, shortcuts, and firewall rules after a failed installation. }
{ Unregisters any COM component that was registered from the install
  directory. Without this a rollback would leave registry entries pointing
  at DLLs that no longer exist. Failures are ignored: the files are removed
  regardless. }
procedure UnregisterInstalledComponents();
var
  AppPath: String;
  ResultCode: Integer;
  FileName: String;
  FilePath: String;
  FileList: TStringList;
  I: Integer;
begin
  AppPath := ExpandConstant('{app}');
  FileList := TStringList.Create();
  try
    FileList.Add('Support\UIF\fripendant.ocx');
    FileList.Add('Support\UIF\fripcontrols.ocx');
    FileList.Add('Support\UIF\frtreeview.ocx');
    FileList.Add('Support\UIF\frvirtualtp.ocx');
    FileList.Add('Support\UIF\FRVirtualCGTP.ocx');
    FileList.Add('Support\UIF\frrnselect.ocx');
    FileList.Add('Support\UIF\FRImageDisplayW32.ocx');
    FileList.Add('Support\VB6\msvbvm60.dll');
    FileList.Add('Support\VB6\COMCAT.DLL');
    FileList.Add('Support\MFC42\MFC42.DLL');
    FileList.Add('Support\MFC42\MFC42U.DLL');

    for I := 0 to FileList.Count - 1 do
    begin
      FileName := FileList.Strings[I];
      FilePath := AppPath + '\' + FileName;

      if FileExists(FilePath) then
        Exec(
          'regsvr32.exe',
          '/s /u "' + FilePath + '"',
          '',
          SW_HIDE,
          ewWaitUntilTerminated,
          ResultCode);
    end;
  finally
    FileList.Free();
  end;
end;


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

  { Unregister components registered from this install directory. }
  UnregisterInstalledComponents();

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


{ Scans Add/Remove Programs in one registry view for a 32-bit VC++ runtime
  matching the given version token (e.g. '2008', '2013', 'V14'). }
function ScanUninstallForVC(const VersionToken: String; RootKey: Integer): Boolean;
var
  SubKeys: TArrayOfString;
  DisplayName, UpperName: String;
  I: Integer;
begin
  Result := False;

  if not RegGetSubkeyNames(
       RootKey,
       'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
       SubKeys) then
    Exit;

  for I := 0 to GetArrayLength(SubKeys) - 1 do
  begin
    if RegQueryStringValue(
         RootKey,
         'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + SubKeys[I],
         'DisplayName',
         DisplayName) then
    begin
      UpperName := Uppercase(DisplayName);
      if (Pos('VISUAL C++', UpperName) > 0) and
         (Pos(VersionToken, UpperName) > 0) and
         (Pos('X86', UpperName) > 0) and
         (Pos('X64', UpperName) = 0) then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;


function IsVCInUninstall(const VersionToken: String): Boolean;
begin
  Result :=
    ScanUninstallForVC(VersionToken, HKLM32) or
    ScanUninstallForVC(VersionToken, HKLM64);
end;


{ Checks whether a VC++ x86 runtime is installed. The redistributable writes
  an Installed value under VisualStudio\<version>\VC\Runtimes\X86; when that
  is absent the presence of both runtime DLLs in the 32-bit system directory
  is used as a fallback. }
function IsVCRuntimeInstalled(
  const VersionKey: String;
  const DllName1: String;
  const DllName2: String): Boolean;
var
  SystemDir: String;
  Installed: Cardinal;
begin
  if RegQueryDWordValue(
       HKLM32,
       'SOFTWARE\Microsoft\VisualStudio\' + VersionKey + '\VC\Runtimes\X86',
       'Installed',
       Installed) and (Installed = 1) then
  begin
    Result := True;
    Exit;
  end;

  SystemDir := ExpandConstant('{syswow64}');
  if not DirExists(SystemDir) then
    SystemDir := ExpandConstant('{sys}');

  Result :=
    FileExists(SystemDir + '\' + DllName1) and
    FileExists(SystemDir + '\' + DllName2);
end;


{ VC++ 2008 CRT is SxS-deployed: msvcr90.dll / msvcp90.dll live under WinSxS
  (not System32/SysWOW64) and VC++ 2008 does not write a
  VisualStudio\9.0\VC\Runtimes\X86 key. The reliable indicator is the
  "Microsoft Visual C++ 2008 Redistributable - x86" Add/Remove Programs entry. }
function IsVC2008Installed(): Boolean;
begin
  Result :=
    IsVCInUninstall('2008') or
    IsVCRuntimeInstalled('9.0', 'msvcr90.dll', 'msvcp90.dll');
end;


function IsVC2013Installed(): Boolean;
begin
  Result :=
    IsVCRuntimeInstalled('12.0', 'msvcr120.dll', 'msvcp120.dll') or
    IsVCInUninstall('2013');
end;


{ Installs VC++ 2008 only when it is not already installed. }
procedure InstallVC2008();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  if IsVC2008Installed() then
  begin
    Log('VC++ 2008 Redistributable already installed; skipping.');
    Exit;
  end;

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

  { Interactive installation: show the redistributable's own UI so the user
    sees its real progress and can accept/cancel it. }
  if not Exec(
       InstallerPath,
       '',
       '',
       SW_SHOW,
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
    Log('VC++ 2008 installer returned ' + IntToStr(ResultCode) +
      '; setup continues (the user may have cancelled).');
end;


{ Installs VC++ 2013 only when it is not already installed. }
procedure InstallVC2013();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  if IsVC2013Installed() then
  begin
    Log('VC++ 2013 Redistributable already installed; skipping.');
    Exit;
  end;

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

  { Interactive installation: show the redistributable's own UI so the user
    sees its real progress and can accept/cancel it. }
  if not Exec(
       InstallerPath,
       '',
       '',
       SW_SHOW,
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
    Log('VC++ 2013 installer returned ' + IntToStr(ResultCode) +
      '; setup continues (the user may have cancelled).');
end;


{ Checks whether the VC++ 2015-2022 x86 runtime is already installed.
  UIF modules import VCRUNTIME140.dll/MSVCP140.dll, so this runtime is only
  required when UIF controls are installed. Registry and system DLL checks
  are both used because the redistributable can leave either behind. }
function IsVC2022Installed(): Boolean;
var
  SystemDir: String;
  Installed: Cardinal;
begin
  if RegQueryDWordValue(
       HKLM64,
       'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X86',
       'Installed',
       Installed) and (Installed = 1) then
  begin
    Result := True;
    Exit;
  end;

  if RegQueryDWordValue(
       HKLM32,
       'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X86',
       'Installed',
       Installed) and (Installed = 1) then
  begin
    Result := True;
    Exit;
  end;

  SystemDir := ExpandConstant('{syswow64}');
  if not DirExists(SystemDir) then
    SystemDir := ExpandConstant('{sys}');

  Result :=
    (FileExists(SystemDir + '\vcruntime140.dll') and
     FileExists(SystemDir + '\msvcp140.dll')) or
    IsVCInUninstall('V14') or
    IsVCInUninstall('2015-2022');
end;


{ Installs VC++ 2015-2022 Redistributable when UIF controls are installed
  and the runtime is not already present. }
procedure InstallVC2022();
var
  ResultCode: Integer;
  InstallerPath: String;
begin
  if IsVC2022Installed() then
  begin
    Log('VC++ 2015-2022 Redistributable already installed; skipping.');
    Exit;
  end;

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

  { Interactive installation: show the redistributable's own UI so the user
    sees its real progress and can accept/cancel it. }
  if not Exec(
       InstallerPath,
       '',
       '',
       SW_SHOW,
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
    Log('VC++ 2015-2022 installer returned ' + IntToStr(ResultCode) +
      '; setup continues (the user may have cancelled).');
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
  registration may fail with 0x80040C01, so it is not forced on setup/repair.
  When missing, its installer window is launched directly and shows the real
  installation progress (no confirmation prompt, no simulated progress gauge). }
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
    MsgBox(
      CustomMessage('WebView2NotFound') + #13#10 + InstallerPath,
      mbError,
      MB_OK);
    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  WizardForm.StatusLabel.Caption :=
    CustomMessage('InstallingWebView2');
  WizardForm.Refresh;

  { Interactive mode: no /silent /install and no SW_HIDE, so the bootstrapper
    displays its own installation UI and real progress. }
  if not Exec(
       InstallerPath,
       '',
       '',
       SW_SHOW,
       ewWaitUntilTerminated,
       ResultCode) then
  begin
    MsgBox(
      CustomMessage('WebView2StartFail'),
      mbError,
      MB_OK);
    MarkInstallationAsFailed();
    CleanupFailedInstallation();
    Abort;
  end;

  if not IsSuccessfulRuntimeResult(ResultCode) then
    Log('WebView2 bootstrapper returned ' + IntToStr(ResultCode) +
      '; setup continues (the user may have cancelled).')
  else if not IsWebView2RuntimeInstalled() then
    Log('WebView2 Runtime not yet visible in registry; background install may still be finishing.');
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
  begin
    Log('UIF registration failed, code ' + IntToStr(ResultCode) + ': ' + ComponentPath);
    if UifFailureDetails <> '' then
      UifFailureDetails := UifFailureDetails + #13#10;
    UifFailureDetails := UifFailureDetails +
      FileNameOnly(ComponentPath) + ' (exit code ' + IntToStr(ResultCode) + ')';
  end;
end;


{ Registers an additional self-registering screen/device component when
  present. These are NOT part of the core UIF controls: some depend on
  third-party DLLs that are not shipped (visionwebcontrols.ocx needs
  GLUT32.DLL), so a failure here must not roll back an otherwise valid
  installation. The result is recorded in the diagnostic log only. }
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
    Log('Optional UIF component registration failed (non-fatal): ' + FileName);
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


{ Removes obsolete/runtime files before installation. config.xml is
  deliberately preserved: upgrades and repairs must keep the existing language
  setting and device library, and the default file is installed only when it is
  missing. }
procedure CleanupObsoleteAndRuntimeFiles();
var
  LegacyIpPath: String;
  DiagnosticLogPath: String;
  LegacyWebViewLogPath: String;
begin
  { The device manager no longer imports a single IP from this legacy file. }
  LegacyIpPath := ExpandConstant('{app}\bin\robot_ip.txt');
  if FileExists(LegacyIpPath) then
    DeleteFile(LegacyIpPath);

  { The application recreates its single diagnostic log on every launch. }
  DiagnosticLogPath := ExpandConstant('{app}\bin\diagnostic.log');
  if FileExists(DiagnosticLogPath) then
    DeleteFile(DiagnosticLogPath);

  { Older builds wrote a separate WebView2 log; remove that stale file. }
  LegacyWebViewLogPath := ExpandConstant('{localappdata}\FRTeachPendant\webview2.log');
  if FileExists(LegacyWebViewLogPath) then
    DeleteFile(LegacyWebViewLogPath);
end;


{ Executes runtime installation, OCX registration, and cleanup. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  CleanupPath: String;
begin
  if CurStep = ssInstall then
  begin
    CleanupObsoleteAndRuntimeFiles();
    Exit;
  end;

  if CurStep <> ssPostInstall then
    Exit;

  { Configure IE Trusted Sites before any runtime/OCX work so the zone
    mapping is in place before IE can be started by any dependency. }
  ConfigureIeTrustedRanges();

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

  { Register UIF automatically when no registration was detected. The file
    groups and registration behavior are taken from iPendantControls_V9.30_B
    and the self-registration exports of the additional UIF components. }
  if ShouldInstallUif then
  begin
    InstallVC2022();

    { regsvr32 resolves each component's imports through the standard DLL
      search order. Extend PATH so the runtime DLLs in the sibling Support
      directories are found while each OCX/DLL is registered. }
    OriginalProcessPath := AddUifDirsToPath();
    UifFailureDetails := '';

    try
      RegisterUifRuntimeFiles();
      RegisterUifSelfRegisteredFiles();
    finally
      RestoreUifPath(OriginalProcessPath);
    end;

    { A failed core COM registration leaves the tool unable to display the
      pendant screen, so treat it as fatal and roll everything back. }
    if UifRegistrationFailures > 0 then
    begin
      MsgBox(
        CustomMessage('UifRegFailed1') + #13#10 +
        CustomMessage('UifRegFailed2') + #13#10#13#10 +
        UifFailureDetails,
        mbError,
        MB_OK);

      MarkInstallationAsFailed();
      CleanupFailedInstallation();
      Abort;
    end;
  end;

  { Install WebView2 Runtime when missing and approved by the user. }
  InstallWebView2IfNeeded();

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
end;


{ Terminates the running application before uninstall removes any files.
  Without this, the exe and its WebView2 data directory stay locked and the
  install folder cannot be cleaned. Ignore the exit code: taskkill returns
  128 when the process was not running, which is fine. }
procedure TerminateRunningApp();
var
  ResultCode: Integer;
begin
  Exec(
    'taskkill.exe',
    '/F /IM {#MyAppExeName} /T',
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode);
end;


{ Called before the uninstall wizard is shown. This is the earliest point
  at which we can release the running executable's file locks. }
function InitializeUninstall(): Boolean;
begin
  TerminateRunningApp();
  Result := True;
end;


{ Removes the firewall rules when the application is uninstalled, then
  deletes the complete install directory as a final cleanup. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppPath: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RemoveFirewallRules();
    RestoreIeFirewallExceptions();

    { Release any locks that may still exist after the uninstaller returns. }
    TerminateRunningApp();

    AppPath := ExpandConstant('{app}');
    if DirExists(AppPath) then
      DelTree(AppPath, True, True, True);
  end;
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
; Remove the obsolete single-IP file left by older versions.
Type: files; Name: "{app}\bin\robot_ip.txt"

; Remove the runtime diagnostic log and the obsolete WebView2-only log.
Type: files; Name: "{app}\bin\diagnostic.log"
Type: files; Name: "{localappdata}\FRTeachPendant\webview2.log"

; Remove the complete application directory during uninstallation.
Type: filesandordirs; Name: "{app}"