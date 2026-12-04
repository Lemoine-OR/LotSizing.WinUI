[Setup]
AppId={{39D868A7-F882-43DD-AFC7-7445C85546DF}
AppName=LotSizing
AppVersion=1.0.0
DefaultDirName={autopf}\LotSizing
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\LotSizing.Desktop.exe
OutputBaseFilename=LotSizing-Setup-x64
SetupIconFile={#Payload}\Assets\LotSizing.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
PrivilegesRequired=admin
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#Redist}\vc-redist.exe"; Flags: dontcopy nocompression solidbreak
Source: "{#Redist}\webview2.exe"; Flags: dontcopy nocompression solidbreak

[Icons]
Name: "{autoprograms}\LotSizing"; Filename: "{app}\LotSizing.Desktop.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\LotSizing.Desktop.exe"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,LotSizing}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  WebViewKey = 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasWebView2(): Boolean;
var
  Version: String;
begin
  Result := (RegQueryStringValue(HKLM32, WebViewKey, 'pv', Version) and
    (Version <> '') and (Version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU, WebViewKey, 'pv', Version) and
    (Version <> '') and (Version <> '0.0.0.0'));
end;

function HasCompatibleVisualC(): Boolean;
var
  Installed, Major, Minor, Build: Cardinal;
  Key: String;
begin
  Key := 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64';
  Result := RegQueryDWordValue(HKLM64, Key, 'Installed', Installed) and (Installed = 1) and
    RegQueryDWordValue(HKLM64, Key, 'Major', Major) and
    RegQueryDWordValue(HKLM64, Key, 'Minor', Minor) and
    RegQueryDWordValue(HKLM64, Key, 'Bld', Build) and
    ((Major > 14) or ((Major = 14) and ((Minor > 51) or ((Minor = 51) and (Build >= 36231)))));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  if not HasCompatibleVisualC() then
  begin
    ExtractTemporaryFile('vc-redist.exe');
    ExitCode := -1;
    if not Exec(ExpandConstant('{tmp}\vc-redist.exe'), '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) or
      ((ExitCode <> 0) and (ExitCode <> 1638) and (ExitCode <> 3010)) then
    begin
      Result := Format('Microsoft Visual C++ Runtime (code %d)', [ExitCode]);
      Exit;
    end;
    if ExitCode = 3010 then
      NeedsRestart := True;
  end;

  if not HasWebView2() then
  begin
    ExtractTemporaryFile('webview2.exe');
    ExitCode := -1;
    if not Exec(ExpandConstant('{tmp}\webview2.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) or
      ((ExitCode <> 0) and (ExitCode <> 3010)) or
      ((ExitCode = 0) and not HasWebView2()) then
    begin
      Result := Format('Microsoft Edge WebView2 Runtime (code %d)', [ExitCode]);
      Exit;
    end;
    if ExitCode = 3010 then
      NeedsRestart := True;
  end;
end;

