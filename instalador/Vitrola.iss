; Compilado por gerar-instalador.ps1, que informa Versao, Origem e Icone.
#define App "Vitrola"
#define Porta "47322"
#define Regra "Vitrola (celular)"

[Setup]
AppId={{7C0B5D0E-5B0A-4E0B-9C55-3E1C6B0A7F42}
AppName={#App}
AppVersion={#Versao}
AppVerName={#App} {#Versao}
VersionInfoVersion={#Versao}
DefaultDirName={autopf}\{#App}
DisableProgramGroupPage=yes
; Administrador: necessario para a regra de firewall do controle pelo celular.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
AppMutex=Local\Vitrola.Running
OutputDir=saida
OutputBaseFilename=Vitrola-{#Versao}-instalador
SetupIconFile={#Icone}
UninstallDisplayIcon={app}\programa\Vitrola.exe
ChangesAssociations=yes
UninstallDisplayName={#App}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "celular"; Description: "Permitir o controle pelo celular (libera o Vitrola no firewall, só para a rede local)"; GroupDescription: "Celular:"; Check: IsAdminInstallMode

[InstallDelete]
; Ao atualizar, evita sobras de arquivos da versao anterior.
Type: filesandordirs; Name: "{app}\programa"

[Files]
Source: "{#Origem}\*"; DestDir: "{app}\programa"; Excludes: "*.pdb,Microsoft.Web.WebView2*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#App}"; Filename: "{app}\programa\Vitrola.exe"
Name: "{autodesktop}\{#App}"; Filename: "{app}\programa\Vitrola.exe"; Tasks: desktopicon

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=all program=""{app}\programa\Vitrola.exe"""; Flags: runhidden; Check: IsAdminInstallMode
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#Regra}"" dir=in action=allow program=""{app}\programa\Vitrola.exe"" protocol=TCP localport={#Porta} remoteip=LocalSubnet profile=any"; Flags: runhidden; Tasks: celular
Filename: "{app}\programa\Vitrola.exe"; Description: "{cm:LaunchProgram,{#App}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; Atualizacao iniciada pelo proprio app (Updater.cs): reabre ao terminar.
Filename: "{app}\programa\Vitrola.exe"; Parameters: "{param:REABRIR}"; Flags: nowait runasoriginaluser; Check: IsSelfUpdate

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=all program=""{app}\programa\Vitrola.exe"""; Flags: runhidden; RunOnceId: "firewall"; Check: IsAdminInstallMode

[Code]
const
  WebView2Key = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';

function IsSelfUpdate: Boolean;
begin
  Result := ExpandConstant('{param:REABRIR}') <> '';
end;

{ Avisa ao Vitrola que a instalacao foi autorizada e espera ele fechar. Nomes em Instance.cs. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  I: Integer;
begin
  Result := '';
  CreateMutex('Local\Vitrola.Setup');
  for I := 1 to 100 do
  begin
    if not CheckForMutexes('Local\Vitrola.Process') then Exit;
    Sleep(100);
  end;
  Result := 'O Vitrola ainda está aberto. Feche-o e tente de novo.';
end;

function HasVersion(Root: Integer; Key: String): Boolean;
var
  V: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', V) and (V <> '') and (V <> '0.0.0.0');
end;

function HasWebView2: Boolean;
begin
  Result := HasVersion(HKLM32, 'SOFTWARE\' + WebView2Key) or HasVersion(HKCU, 'Software\' + WebView2Key);
end;

{ O Windows 11 ja traz o WebView2; em alguns Windows 10 e preciso baixar da Microsoft. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if (CurStep <> ssPostInstall) or HasWebView2 then Exit;
  WizardForm.StatusLabel.Caption := 'Instalando o Microsoft Edge WebView2...';
  try
    DownloadTemporaryFile(WebView2Url, 'webview2.exe', '', nil);
    Exec(ExpandConstant('{tmp}\webview2.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, Code);
  except
    Log(GetExceptionMessage);
  end;
  if not HasWebView2 then
    SuppressibleMsgBox('Não foi possível instalar o Microsoft Edge WebView2, necessário para o Vitrola.' + #13#10 +
      'Baixe em https://developer.microsoft.com/microsoft-edge/webview2/', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Data := ExpandConstant('{localappdata}\Vitrola');
  if DirExists(Data) and (SuppressibleMsgBox('Apagar também o login e as preferências do Vitrola?' + #13#10 +
    'Escolha Não se pretende reinstalar.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(Data, True, True, True);
end;
