; Compilado por gerar-instalador.ps1, que informa Versao, Origem e Icone.
#define App "Vitrola"
#define Porta "47322"
#define Regra "Vitrola (celular)"
#define Id "7C0B5D0E-5B0A-4E0B-9C55-3E1C6B0A7F42"

[Setup]
AppId={{{#Id}}
AppName={#App}
AppVersion={#Versao}
AppVerName={#App} {#Versao}
VersionInfoVersion={#Versao}
DefaultDirName={autopf}\{#App}
DisableProgramGroupPage=yes
; So para o usuario, sem administrador. /ALLUSERS e como as versoes ate a 0.2.2 chamam a atualizacao (MigrateToUser).
PrivilegesRequired=lowest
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
Name: "celular"; Description: "Permitir o controle pelo celular (libera o Vitrola no firewall, só para a rede local; o Windows pede permissão de administrador)"; GroupDescription: "Celular:"

[InstallDelete]
; Ao atualizar, evita sobras de arquivos da versao anterior.
Type: filesandordirs; Name: "{app}\programa"; Check: not IsBackgroundUpdate
Type: filesandordirs; Name: "{app}\novo"

[UninstallDelete]
; As atualizacoes trocam a pasta inteira, e nem todos os arquivos dela constam no registro do desinstalador.
Type: filesandordirs; Name: "{app}\programa"
Type: filesandordirs; Name: "{app}\novo"
Type: filesandordirs; Name: "{app}\antigo"

[Files]
Source: "{#Origem}\*"; DestDir: "{code:FilesDir}"; Excludes: "*.pdb,Microsoft.Web.WebView2*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#App}"; Filename: "{app}\programa\Vitrola.exe"
Name: "{autodesktop}\{#App}"; Filename: "{app}\programa\Vitrola.exe"; Tasks: desktopicon

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=all program=""{app}\programa\{#App}.exe"""; Flags: runhidden; Check: IsAdminInstallMode and not IsUpdate
Filename: "{sys}\netsh.exe"; Parameters: "{code:PhoneRule|{app}}"; Flags: runhidden; Check: IsAdminInstallMode and not IsUpdate; Tasks: celular
Filename: "{app}\programa\{#App}.exe"; Description: "{cm:LaunchProgram,{#App}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; Atualizacao iniciada pela 0.2.x que nao pode ser migrada: reabre ao terminar.
Filename: "{app}\programa\{#App}.exe"; Parameters: "{param:REABRIR}"; Flags: nowait runasoriginaluser; Check: IsSelfUpdate

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=all program=""{app}\programa\{#App}.exe"""; Flags: runhidden; RunOnceId: "firewall"; Check: IsAdminInstallMode

[Code]
const
  WebView2Key = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  WebView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#Id}}_is1';
  FirewallKey = 'SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules';

var
  LastPercent: Integer;
  TasksShown: Boolean;

{ O app mostra o progresso e so fecha para a troca das pastas. }
function IsBackgroundUpdate: Boolean;
begin
  Result := ExpandConstant('{param:ATUALIZAR|0}') = '2';
end;

{ 0.2.x: o app so passa o que usar para ser reaberto, e fecha quando ve o mutex Setup. }
function IsSelfUpdate: Boolean;
begin
  Result := (ExpandConstant('{param:REABRIR}') <> '') and not IsBackgroundUpdate;
end;

function IsUpdate: Boolean;
begin
  Result := IsSelfUpdate or IsBackgroundUpdate;
end;

{ A pasta da copia para todos os usuarios, quando esta instalacao a substitui (MigrateToUser). }
function MigratedDir: String;
begin
  Result := ExpandConstant('{param:MIGRAR}');
end;

function FilesDir(Param: String): String;
begin
  if IsBackgroundUpdate then Result := ExpandConstant('{app}\novo')
  else Result := ExpandConstant('{app}\programa');
end;

function PhoneRule(Dir: String): String;
begin
  Result := 'advfirewall firewall add rule name="{#Regra}" dir=in action=allow program="' + Dir +
    '\programa\{#App}.exe" protocol=TCP localport={#Porta} remoteip=LocalSubnet profile=any';
end;

{ Avisa ao app que a instalacao ja pode continuar e espera ele fechar. Nomes em Instance.cs. }
function WaitAppClosed: Boolean;
var
  I: Integer;
begin
  Result := True;
  CreateMutex('Local\{#App}.Setup');
  for I := 1 to 100 do
  begin
    if not CheckForMutexes('Local\{#App}.Process') then Exit;
    Sleep(200);
  end;
  Result := False;
end;

{ Sem privilegios de administrador apenas: elevado, nao gravar num caminho que o usuario controla. }
procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
var
  Percent: Integer;
begin
  if not IsBackgroundUpdate or IsAdminInstallMode or (MaxProgress < 100) or (ExpandConstant('{param:PROGRESSO}') = '') then Exit;
  Percent := CurProgress div (MaxProgress div 100);
  if Percent = LastPercent then Exit;
  LastPercent := Percent;
  SaveStringToFile(ExpandConstant('{param:PROGRESSO}'), IntToStr(Percent), False);
end;

{ Move tudo o que ha numa pasta. Se algo falhar, desfaz e devolve False. }
function MoveContents(const Source, Dest: String): Boolean;
var
  Names: TStringList;
  Item: TFindRec;
  I, J: Integer;
begin
  Result := True;
  Names := TStringList.Create;
  try
    if FindFirst(Source + '\*', Item) then
    try
      repeat
        if (Item.Name <> '.') and (Item.Name <> '..') then Names.Add(Item.Name);
      until not FindNext(Item);
    finally
      FindClose(Item);
    end;
    ForceDirectories(Dest);
    for I := 0 to Names.Count - 1 do
      if not RenameFile(Source + '\' + Names[I], Dest + '\' + Names[I]) then
      begin
        Result := False;
        for J := I - 1 downto 0 do RenameFile(Dest + '\' + Names[J], Source + '\' + Names[J]);
        Exit;
      end;
  finally
    Names.Free;
  end;
end;

{ Os atalhos que o usuario criou ou fixou na barra de tarefas apontam para a copia antiga, que vai ser apagada. }
procedure RetargetShortcuts(const Folder, OldExe, NewExe: String);
var
  Item: TFindRec;
  Shell, Link: Variant;
begin
  if not FindFirst(Folder + '\*.lnk', Item) then Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    repeat
      try
        Link := Shell.CreateShortcut(Folder + '\' + Item.Name);
        if CompareText(Link.TargetPath, OldExe) = 0 then
        begin
          Link.TargetPath := NewExe;
          Link.WorkingDirectory := ExtractFileDir(NewExe);
          Link.Save;
        end;
      except
        Log(GetExceptionMessage);
      end;
    until not FindNext(Item);
  finally
    FindClose(Item);
  end;
end;

procedure RetargetFrom(const OldDir: String);
var
  OldExe, NewExe: String;
begin
  OldExe := OldDir + '\programa\{#App}.exe';
  NewExe := ExpandConstant('{app}\programa\{#App}.exe');
  RetargetShortcuts(ExpandConstant('{userdesktop}'), OldExe, NewExe);
  RetargetShortcuts(ExpandConstant('{userprograms}'), OldExe, NewExe);
  RetargetShortcuts(ExpandConstant('{userstartup}'), OldExe, NewExe);
  RetargetShortcuts(ExpandConstant('{userappdata}\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar'), OldExe, NewExe);
end;

{ Avisa o app para fechar, troca as pastas e o reabre. Se a troca falhar, a versao atual continua no lugar. }
procedure SwapAndReopen;
var
  I, Code: Integer;
  Current, New, Old: String;
begin
  Current := ExpandConstant('{app}\programa');
  New := ExpandConstant('{app}\novo');
  Old := ExpandConstant('{app}\antigo');
  if not WaitAppClosed then
  begin
    DelTree(New, True, True, True);
    Exit;
  end;
  DelTree(Old, True, True, True);
  { Troca o conteudo, e nao a pasta: aberto pelo atalho, o app a usa como pasta de trabalho, este instalador
    a herda, e o Windows nao deixa renomea-la. As tentativas esperam os processos do app terminarem. }
  for I := 1 to 15 do
  begin
    if MoveContents(Current, Old) then
    begin
      if not MoveContents(New, Current) then MoveContents(Old, Current);
      Break;
    end;
    Sleep(400);
  end;
  DelTree(New, True, True, True);
  if MigratedDir <> '' then
    RetargetFrom(MigratedDir) { quem reabre e o MigrateToUser, depois de apagar a copia antiga }
  else
    ExecAsOriginalUser(Current + '\{#App}.exe', ExpandConstant('{param:REABRIR|--atualizado}'), ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, Code);
  DelTree(Old, True, True, True);
end;

function HasFirewallRule(const Exe: String): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  Rule: String;
begin
  Result := False;
  if not RegGetValueNames(HKLM64, FirewallKey, Names) then Exit;
  for I := 0 to GetArrayLength(Names) - 1 do
    if RegQueryStringValue(HKLM64, FirewallKey, Names[I], Rule) and (Pos('|app=' + Lowercase(Exe) + '|', Lowercase(Rule)) > 0) then
    begin
      Result := True;
      Exit;
    end;
end;

{ Ate a 0.2.2 a instalacao era para todos os usuarios. }
function FindAllUsersCopy(var Dir, Uninstaller: String): Boolean;
begin
  Result := RegQueryStringValue(HKLM64, UninstallKey, 'UninstallString', Uninstaller) and
    RegQueryStringValue(HKLM64, UninstallKey, 'InstallLocation', Dir);
  Uninstaller := RemoveQuotes(Uninstaller);
  Dir := RemoveBackslashUnlessRoot(Dir);
  if not FileExists(Uninstaller) then Result := False;
end;

procedure WaitRemoved(const Dir: String);
var
  I: Integer;
begin
  for I := 1 to 60 do
  begin
    if not FileExists(Dir + '\programa\{#App}.exe') and not FileExists(Dir + '\unins000.exe') then Exit;
    Sleep(250);
  end;
end;

{ Uma copia instalada para todos pediu a atualizacao, e a permissao de administrador ja foi dada. Aproveita-a para
  passar o app para a pasta do usuario: instala la sem privilegios, libera o celular e apaga a copia antiga. Dali em
  diante, atualizar nao pede permissao. False: nada mudou, e a atualizacao segue na pasta atual. }
function MigrateToUser: Boolean;
var
  OldDir, Uninstaller, NewDir, Tasks: String;
  Code: Integer;
begin
  Result := False;
  if not IsUpdate or not IsAdminInstallMode or not FindAllUsersCopy(OldDir, Uninstaller) then Exit;
  { O app baixa o instalador em AppData\Local\<app>\atualizacao. A pasta sai dai, e nao de localappdata, porque a
    permissao pode ter sido dada com a conta de outra pessoa. }
  NewDir := ExtractFileDir(ExtractFileDir(ExtractFileDir(ExpandConstant('{srcexe}')))) + '\Programs\{#App}';
  if FileExists(ExpandConstant('{commondesktop}\{#App}.lnk')) then Tasks := 'desktopicon';
  Code := -1;
  { Pelo cmd: o Inno nega acesso ao proprio arquivo quando o instalador tenta abri-lo de novo. }
  ExecAsOriginalUser(ExpandConstant('{cmd}'), ExpandConstant('/d /s /c ""{srcexe}" ') + '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /ATUALIZAR=2' +
    ' /MIGRAR="' + OldDir + '" /DIR="' + NewDir + '" /TASKS="' + Tasks + '" /PROGRESSO="' + ExpandConstant('{param:PROGRESSO}') + '""',
    '', SW_HIDE, ewWaitUntilTerminated, Code);
  Log('Instalacao em ' + NewDir + ': codigo ' + IntToStr(Code));
  if (Code <> 0) or not FileExists(NewDir + '\programa\{#App}.exe') then Exit;
  Result := True;
  if HasFirewallRule(OldDir + '\programa\{#App}.exe') and not HasFirewallRule(NewDir + '\programa\{#App}.exe') then
    Exec(ExpandConstant('{sys}\netsh.exe'), PhoneRule(NewDir), '', SW_HIDE, ewWaitUntilTerminated, Code);
  if Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code) then WaitRemoved(OldDir);
  ExecAsOriginalUser(NewDir + '\programa\{#App}.exe', ExpandConstant('{param:REABRIR|--atualizado}'), NewDir, SW_SHOWNORMAL, ewNoWait, Code);
end;

function InitializeSetup: Boolean;
begin
  Result := not MigrateToUser;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not IsBackgroundUpdate and not WaitAppClosed then
    Result := 'O {#App} ainda está aberto. Feche-o e tente de novo.';
end;

{ Instalador aberto a mao: apaga a copia para todos e libera o celular, com um unico pedido de permissao. }
procedure FinishAsAdmin;
var
  OldDir, Uninstaller, Commands, Exe: String;
  HasOld: Boolean;
  Code: Integer;
begin
  if IsAdminInstallMode then Exit;
  Exe := ExpandConstant('{app}\programa\{#App}.exe');
  { Um bloqueio antigo do Windows para este executavel venceria a liberacao. }
  if WizardIsTaskSelected('celular') and (Pos('%', Exe) = 0) then
    Commands := ExpandConstant('"{sys}\netsh.exe"') + ' advfirewall firewall delete rule name=all program="' + Exe + '" & ' +
      ExpandConstant('"{sys}\netsh.exe" ') + PhoneRule(ExpandConstant('{app}'));
  HasOld := FindAllUsersCopy(OldDir, Uninstaller);
  if HasOld then
  begin
    RetargetFrom(OldDir);
    if Commands <> '' then Commands := Commands + ' & ';
    Commands := Commands + '"' + Uninstaller + '" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART';
  end;
  if Commands = '' then Exit;
  if not ShellExec('runas', ExpandConstant('{cmd}'), '/d /s /c "' + Commands + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    SuppressibleMsgBox('O Windows não deu a permissão de administrador. O {#App} foi instalado, mas a versão anterior ou o bloqueio do celular podem ter ficado.' + #13#10 +
      'Para resolver, abra este instalador de novo.', mbInformation, MB_OK, IDOK)
  else if HasOld then WaitRemoved(OldDir);
end;

{ Ja liberado, o celular nao precisa de outra permissao; a nao ser que a liberacao seja a da copia antiga. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID <> wpSelectTasks) or TasksShown or WizardSilent then Exit;
  TasksShown := True;
  if HasFirewallRule(ExpandConstant('{app}\programa\{#App}.exe')) then WizardSelectTasks('!celular');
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
  if CurStep <> ssPostInstall then Exit;
  if IsBackgroundUpdate then
  begin
    SwapAndReopen;
    Exit;
  end;
  if not IsUpdate then FinishAsAdmin;
  if HasWebView2 then Exit;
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
  Data, Exe: String;
  Code: Integer;
begin
  Exe := ExpandConstant('{app}\programa\{#App}.exe');
  { As regras do firewall so saem com permissao de administrador: pedir apenas se elas existirem. }
  if (CurUninstallStep = usUninstall) and not IsAdminInstallMode and not UninstallSilent and HasFirewallRule(Exe) then
    ShellExec('runas', ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name=all program="' + Exe + '"',
      '', SW_HIDE, ewWaitUntilTerminated, Code);
  if CurUninstallStep <> usPostUninstall then Exit;
  Data := ExpandConstant('{localappdata}\{#App}');
  if DirExists(Data) and (SuppressibleMsgBox('Apagar também o login e as preferências do Vitrola?' + #13#10 +
    'Escolha Não se pretende reinstalar.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(Data, True, True, True);
end;
