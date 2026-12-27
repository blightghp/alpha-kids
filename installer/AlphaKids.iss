; =============================================================================
; Alpha Kids — Instalador e Desinstalador Oficial para Windows (x64)
; Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47)
;
; Recursos implementados (Etapa 6 — v2.0.0):
;  1. Instala arquivos do programa em "Arquivos de Programas\Alpha Kids" ({autopf}\Alpha Kids)
;  2. Gera o desinstalador oficial ao lado do executavel + entrada em Aplicativos do Windows
;  3. Cria icone no Menu Iniciar (Alpha Kids + Desinstalar Alpha Kids)
;  4. Pergunta na TELA DE CONCLUSAO com caixa de checagem se deseja criar icone na Area de Trabalho
;  5. Detecta instalacao existente:
;     - Mesma versao: oferece "Reparar instalacao atual" ou "Instalar novamente"
;     - Versao anterior instalada: oferece "Atualizar e substituir a versao atual" (preservando perfis!)
;     - Versao mais nova instalada: so volta a anterior com a caixa marcada (silencioso: /ALLOWDOWNGRADE=1)
;  6. Na desinstalacao, pergunta com caixas de selecao claras:
;     - "Desinstalar apenas o software (manter perfis e progresso)"
;     - "Desinstalar tudo (remover software, pasta oculta .alphakids, registros e temporarios)"
; =============================================================================

#ifndef PublishDir
  #define PublishDir "..\publish\win-x64"
#endif

#ifndef OutputDirPath
  #define OutputDirPath "..\publish\installer"
#endif

#define MyAppExeName "AlphaKids.exe"

; Fonte unica de versao (ADR-0015): injetada por build-installer.ps1 a partir de Directory.Build.props
; (ex.: 0.4.0-alpha.1) ou lida dos metadados do AlphaKids.exe publicado: ProductVersion sem o "+commit"
; e, se faltar, os tres primeiros numeros do FileVersion.
#ifndef MyAppVersion
  #define RawProductVersion GetStringFileInfo(PublishDir + "\" + MyAppExeName, "ProductVersion")
  ; sem #elif: o ISPP avalia a expressao do #elif mesmo quando o bloco externo e ignorado
  #if RawProductVersion == ""
    #define RawExeVersion GetVersionNumbersString(PublishDir + "\" + MyAppExeName)
    #define MyAppVersion Copy(RawExeVersion, 1, RPos(".", RawExeVersion) - 1)
  #else
    #if Pos("+", RawProductVersion) > 0
      #define MyAppVersion Copy(RawProductVersion, 1, Pos("+", RawProductVersion) - 1)
    #else
      #define MyAppVersion RawProductVersion
    #endif
  #endif
#endif

; Nucleo numerico (sem -alpha.N) para os campos de versao do PE, que so aceitam numeros
#if Pos("-", MyAppVersion) > 0
  #define MyAppVersionCore Copy(MyAppVersion, 1, Pos("-", MyAppVersion) - 1)
#else
  #define MyAppVersionCore MyAppVersion
#endif

; Esquema 2 = numeracao reiniciada em 0.4.0-alpha.1. Instalacoes sem este valor sao da linha antiga (1.x-3.x)
#define MyVersionScheme "2"

#define MyAppName "Alpha Kids"
#define MyAppPublisher "Lexikognos Apoio A Educacao LTDA"
#define MyAppURL "https://github.com/blightghp/alpha-kids"
#define MyAppId "{{68352391-A1FA-4B20-9C01-A1FA00000001}"
#define MyRegKey "SOFTWARE\Lexikognos\AlphaKids"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
VersionInfoVersion={#MyAppVersionCore}
VersionInfoProductTextVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases/latest
AppCopyright=Copyright (c) 2026 {#MyAppPublisher} (CNPJ 68.352.391/0001-47)
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir={#OutputDirPath}
OutputBaseFilename=AlphaKids-Setup-v{#MyAppVersion}-win-x64
SetupIconFile=..\src\AlphaKids.Game\Assets\AlphaKids.ico
UninstallDisplayIcon={app}\AlphaKids.ico
UninstallDisplayName={#MyAppName}
UninstallFilesDir={app}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
CloseApplications=yes
RestartApplications=no
MinVersion=10.0.17763
DisableWelcomePage=no
UsePreviousAppDir=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "{#PublishDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\Assets\Packs\pindorama_meshes.akpak"; DestDir: "{app}\Assets\Packs"; Flags: ignoreversion skipifsourcedoesntexist
; Arte ilustrada (atlas + rig) e manifesto de audio ficam fora do exe single-file.
; Os itens privados (lala.rig.json e Assets\Audio) sao opcionais em checkouts publicos sem o acervo local.
Source: "{#PublishDir}\Assets\Toon\*"; DestDir: "{app}\Assets\Toon"; Excludes: "*island_map_isl06*"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\Assets\Toon\rig\lala.rig.json"; DestDir: "{app}\Assets\Toon\rig"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#PublishDir}\Assets\Audio\*"; DestDir: "{app}\Assets\Audio"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "..\THIRD_PARTY_ASSETS.md"; DestDir: "{app}"; DestName: "THIRD_PARTY_ASSETS.txt"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\src\AlphaKids.Game\Assets\AlphaKids.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\src\AlphaKids.Game\Assets\Fonts\OFL.txt"; DestDir: "{app}"; DestName: "OFL-Lexend.txt"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\AlphaKids.ico"; Comment: "Alpha Kids — Aprender a ler brincando (Lexikognos)"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"; IconFilename: "{app}\AlphaKids.ico"; Comment: "Remover o Alpha Kids deste computador"

[Registry]
; Metadados oficiais de instalacao da maquina (HKLM) — sem nenhum dado pessoal infantil
Root: HKLM; Subkey: "{#MyRegKey}"; ValueType: string; ValueName: "DisplayName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "{#MyRegKey}"; ValueType: string; ValueName: "Version"; ValueData: "{#MyAppVersion}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "{#MyRegKey}"; ValueType: string; ValueName: "VersionScheme"; ValueData: "{#MyVersionScheme}:{#MyAppVersion}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "{#MyRegKey}"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "{#MyRegKey}"; ValueType: string; ValueName: "Publisher"; ValueData: "{#MyAppPublisher}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Iniciar o {#MyAppName} agora"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{autodesktop}\{#MyAppName}.lnk"

[Code]
var
  ExistingInstallFound: Boolean;
  ExistingVersion: String;
  ExistingInstallDir: String;
  IsUpgradeInstall: Boolean;
  IsDowngradeInstall: Boolean;
  MaintenancePage: TInputOptionWizardPage;
  DesktopIconCheck: TNewCheckBox;
  DesktopShortcutCreated: Boolean;
  PurgeAllUserDataOnUninstall: Boolean;

{ Takes the next dot-separated token of S }
function TakeVersionToken(var S: String): String;
var
  DotPos: Integer;
begin
  DotPos := Pos('.', S);
  if DotPos > 0 then
  begin
    Result := Copy(S, 1, DotPos - 1);
    Delete(S, 1, DotPos);
  end
  else
  begin
    Result := S;
    S := '';
  end;
end;

function ParseVersionPart(var S: String): Integer;
begin
  Result := StrToIntDef(Trim(TakeVersionToken(S)), 0);
end;

{ Removes the leading "v" and "+build"; returns the core in V and the pre-release tag in Pre }
procedure SplitSemVer(var V, Pre: String);
var
  P: Integer;
begin
  V := Trim(V);
  if (Length(V) > 0) and ((V[1] = 'v') or (V[1] = 'V')) then
    Delete(V, 1, 1);
  P := Pos('+', V);
  if P > 0 then
    V := Copy(V, 1, P - 1);
  Pre := '';
  P := Pos('-', V);
  if P > 0 then
  begin
    Pre := Copy(V, P + 1, Length(V));
    V := Copy(V, 1, P - 1);
  end;
end;

function CompareNumbers(A, B: Integer): Integer;
begin
  if A < B then
    Result := -1
  else if A > B then
    Result := 1
  else
    Result := 0;
end;

{ SemVer 2.0 §11: stable > pre-release; numeric identifiers compare as numbers and rank below text ones }
function ComparePrerelease(P1, P2: String): Integer;
var
  T1, T2: String;
  N1, N2: Integer;
begin
  if P1 = P2 then
    Result := 0
  else if P1 = '' then
    Result := 1
  else if P2 = '' then
    Result := -1
  else
  begin
    Result := 0;
    while (Result = 0) and ((P1 <> '') or (P2 <> '')) do
    begin
      if P1 = '' then
        Result := -1
      else if P2 = '' then
        Result := 1
      else
      begin
        T1 := TakeVersionToken(P1);
        T2 := TakeVersionToken(P2);
        N1 := StrToIntDef(T1, -1);
        N2 := StrToIntDef(T2, -1);
        if (N1 >= 0) and (N2 >= 0) then
          Result := CompareNumbers(N1, N2)
        else if N1 >= 0 then
          Result := -1
        else if N2 >= 0 then
          Result := 1
        else
          Result := CompareNumbers(CompareStr(T1, T2), 0);
      end;
    end;
  end;
end;

{ Returns -1 if V1 < V2, 0 if equal, +1 if V1 > V2 }
function CompareSemVer(V1, V2: String): Integer;
var
  Pre1, Pre2: String;
  I: Integer;
begin
  SplitSemVer(V1, Pre1);
  SplitSemVer(V2, Pre2);
  Result := 0;
  for I := 1 to 3 do
    if Result = 0 then
      Result := CompareNumbers(ParseVersionPart(V1), ParseVersionPart(V2));
  if Result = 0 then
    Result := ComparePrerelease(Pre1, Pre2);
end;

{ True when the registered installation belongs to the retired 1.x-3.x numbering. VersionScheme carries the version
  it was written with: an old setup run on top of the new line rewrites Version and leaves this value behind }
function IsLegacyNumbering(): Boolean;
var
  Scheme, Version: String;
begin
  if not RegQueryStringValue(HKLM, '{#MyRegKey}', 'VersionScheme', Scheme) then
    Result := True
  else if RegQueryStringValue(HKLM, '{#MyRegKey}', 'Version', Version) then
    Result := Scheme <> '{#MyVersionScheme}:' + Version
  else
    Result := False;
end;

procedure DetectExistingInstallation();
var
  UninstKey: String;
begin
  ExistingInstallFound := False;
  ExistingVersion := '';
  ExistingInstallDir := '';
  IsUpgradeInstall := False;
  IsDowngradeInstall := False;

  if RegQueryStringValue(HKLM, '{#MyRegKey}', 'Version', ExistingVersion) then
  begin
    RegQueryStringValue(HKLM, '{#MyRegKey}', 'InstallDir', ExistingInstallDir);
    ExistingInstallFound := True;
  end
  else
  begin
    { MyAppId carries the [Setup] escape "{{"; ExpandConstant turns it back into the real key name }
    UninstKey := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + ExpandConstant('{#MyAppId}') + '_is1';
    if RegQueryStringValue(HKLM, UninstKey, 'DisplayVersion', ExistingVersion) then
    begin
      RegQueryStringValue(HKLM, UninstKey, 'InstallLocation', ExistingInstallDir);
      ExistingInstallFound := True;
    end;
  end;

  if not ExistingInstallFound then
  begin
    if FileExists(ExpandConstant('{autopf}\{#MyAppName}\{#MyAppExeName}')) then
    begin
      ExistingInstallFound := True;
      ExistingVersion := 'anterior';
      ExistingInstallDir := ExpandConstant('{autopf}\{#MyAppName}');
    end;
  end;

  if ExistingInstallFound then
  begin
    { The retired numbering (e.g. 3.0.0) is always older than the current line, whatever its digits say }
    if (ExistingVersion = 'anterior') or IsLegacyNumbering() or (CompareSemVer(ExistingVersion, '{#MyAppVersion}') < 0) then
      IsUpgradeInstall := True
    else if CompareSemVer(ExistingVersion, '{#MyAppVersion}') > 0 then
      IsDowngradeInstall := True;

    if IsUpgradeInstall then
      Log('Instalação existente v' + ExistingVersion + ': atualização.')
    else if IsDowngradeInstall then
      Log('Instalação existente v' + ExistingVersion + ': mais nova que este instalador.')
    else
      Log('Instalação existente v' + ExistingVersion + ': mesma versão.');
  end;
end;

{ Explains why "3.0.0" counts as older than "0.4.0-alpha.1" }
function LegacyNumberingNote(): String;
begin
  if IsLegacyNumbering() and (ExistingVersion <> 'anterior') then
    Result := ', da numeração antiga'
  else
    Result := '';
end;

procedure InitializeWizard();
begin
  DesktopShortcutCreated := False;
  DetectExistingInstallation();

  { Pagina de deteccao de instalacao existente: Atualizar/Substituir ou Reparar/Instalar novamente }
  if ExistingInstallFound then
  begin
    if IsUpgradeInstall then
    begin
      MaintenancePage := CreateInputOptionPage(
        wpWelcome,
        'Atualização do Alpha Kids Detectada',
        'Uma versão anterior (' + ExistingVersion + LegacyNumberingNote() + ') já está instalada neste computador.',
        'Este instalador atualizará o Alpha Kids para a versão v{#MyAppVersion} em Arquivos de Programas, preservando todos os perfis e o progresso salvos na pasta oculta do usuário.',
        True,
        False
      );
      MaintenancePage.Add('Atualizar e substituir a versão atual pela v{#MyAppVersion} (Recomendado)');
      MaintenancePage.Add('Instalar novamente do zero (substituir todos os arquivos do programa)');
      MaintenancePage.SelectedValueIndex := 0;
    end
    else if IsDowngradeInstall then
    begin
      { Caixa desmarcada: voltar a uma versao anterior precisa de uma escolha explicita (/ALLOWDOWNGRADE=1) }
      MaintenancePage := CreateInputOptionPage(
        wpWelcome,
        'Há uma versão mais nova instalada',
        'Este computador tem o Alpha Kids v' + ExistingVersion + ', mais novo que este instalador (v{#MyAppVersion}).',
        'Para manter a versão atual, clique em Cancelar. Para voltar à versão anterior, marque a caixa abaixo; os perfis e o progresso das crianças são preservados.',
        False,
        False
      );
      MaintenancePage.Add('Voltar para a v{#MyAppVersion} e substituir a versão mais nova');
      MaintenancePage.Values[0] := ExpandConstant('{param:ALLOWDOWNGRADE|0}') = '1';
    end
    else
    begin
      MaintenancePage := CreateInputOptionPage(
        wpWelcome,
        'O Alpha Kids já está instalado',
        'A versão v' + ExistingVersion + ' do Alpha Kids já foi encontrada neste computador.',
        'Escolha abaixo se deseja reparar a instalação atual ou reinstalar o programa do zero (os perfis e o progresso das crianças serão preservados):',
        True,
        False
      );
      MaintenancePage.Add('Reparar a instalação atual (restaura executável, atalhos e registros)');
      MaintenancePage.Add('Instalar novamente (reinstalação limpa dos arquivos do programa)');
      MaintenancePage.SelectedValueIndex := 0;
    end;
  end;

  { Caixa de checagem na TELA DE CONCLUSAO perguntando se deseja criar icone na Area de Trabalho }
  DesktopIconCheck := TNewCheckBox.Create(WizardForm);
  DesktopIconCheck.Parent := WizardForm.FinishedPage;
  DesktopIconCheck.Caption := 'Criar ícone do Alpha Kids na Área de Trabalho';
  DesktopIconCheck.Checked := True;
  DesktopIconCheck.Left := WizardForm.RunList.Left;
  DesktopIconCheck.Top := WizardForm.FinishedLabel.Top + WizardForm.FinishedLabel.Height + ScaleY(20);
  DesktopIconCheck.Width := WizardForm.RunList.Width;
  DesktopIconCheck.Height := ScaleY(22);

  { Desloca levemente a caixa "Iniciar o Alpha Kids agora" logo abaixo da caixa de Area de Trabalho }
  WizardForm.RunList.Top := DesktopIconCheck.Top + DesktopIconCheck.Height + ScaleY(8);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  OldExePath: String;
begin
  { Se o usuario escolheu "Instalar novamente", limpa o executavel antigo antes da copia limpa }
  if (CurStep = ssInstall) and ExistingInstallFound and (MaintenancePage <> nil) and (MaintenancePage.SelectedValueIndex = 1) then
  begin
    OldExePath := ExpandConstant('{app}\{#MyAppExeName}');
    if FileExists(OldExePath) then
      DeleteFile(OldExePath);
  end;

  { Em modo silencioso (/VERYSILENT), cria atalho na area de trabalho automaticamente }
  if (CurStep = ssPostInstall) and WizardSilent() then
  begin
    CreateShellLink(
      ExpandConstant('{autodesktop}\{#MyAppName}.lnk'),
      'Alpha Kids — Aprender a ler brincando (Lexikognos)',
      ExpandConstant('{app}\{#MyAppExeName}'),
      '',
      ExpandConstant('{app}'),
      ExpandConstant('{app}\AlphaKids.ico'),
      0,
      SW_SHOWNORMAL
    );
    DesktopShortcutCreated := True;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (DesktopIconCheck <> nil) then
  begin
    DesktopIconCheck.Visible := True;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  { Em modo silencioso o Setup simula o clique e, com False, encerra sem alterar nada }
  if IsDowngradeInstall and (MaintenancePage <> nil) and (CurPageID = MaintenancePage.ID) and (not MaintenancePage.Values[0]) then
  begin
    Log('Rebaixamento recusado: v' + ExistingVersion + ' instalada. Use /ALLOWDOWNGRADE=1 para voltar a v{#MyAppVersion}.');
    if not WizardSilent() then
      MsgBox('Para voltar a uma versão anterior, marque a caixa. Para manter a versão atual, clique em Cancelar.', mbInformation, MB_OK);
    Result := False;
    Exit;
  end;

  if (CurPageID = wpFinished) and (DesktopIconCheck <> nil) and DesktopIconCheck.Checked and (not DesktopShortcutCreated) then
  begin
    CreateShellLink(
      ExpandConstant('{autodesktop}\{#MyAppName}.lnk'),
      'Alpha Kids — Aprender a ler brincando (Lexikognos)',
      ExpandConstant('{app}\{#MyAppExeName}'),
      '',
      ExpandConstant('{app}'),
      ExpandConstant('{app}\AlphaKids.ico'),
      0,
      SW_SHOWNORMAL
    );
    DesktopShortcutCreated := True;
  end;
end;

{ ===========================================================================
  DESINSTALADOR: Dialogo claro escolhendo "Apenas Software" vs "Desinstalar Tudo"
  =========================================================================== }
function AskUninstallModeDialog(): Boolean;
var
  Form: TSetupForm;
  TitleLbl, DescLbl: TNewStaticText;
  RadioSoftwareOnly, RadioEverything: TNewRadioButton;
  OkBtn, CancelBtn: TNewButton;
begin
  Result := False;
  PurgeAllUserDataOnUninstall := False;

  Form := CreateCustomForm(ScaleX(470), ScaleY(240), False, True);
  try
    Form.Caption := 'Desinstalar Alpha Kids';
    Form.Position := poScreenCenter;

    TitleLbl := TNewStaticText.Create(Form);
    TitleLbl.Parent := Form;
    TitleLbl.Caption := 'Como você deseja desinstalar o Alpha Kids?';
    TitleLbl.Font.Style := [fsBold];
    TitleLbl.Font.Size := 10;
    TitleLbl.Left := ScaleX(20);
    TitleLbl.Top := ScaleY(18);
    TitleLbl.Width := ScaleX(430);

    DescLbl := TNewStaticText.Create(Form);
    DescLbl.Parent := Form;
    DescLbl.Caption := 'Escolha se deseja manter os perfis e o progresso salvos ou remover completamente todos os dados do computador:';
    DescLbl.WordWrap := True;
    DescLbl.AutoSize := False;
    DescLbl.Left := ScaleX(20);
    DescLbl.Top := ScaleY(44);
    DescLbl.Width := ScaleX(430);
    DescLbl.Height := ScaleY(36);

    RadioSoftwareOnly := TNewRadioButton.Create(Form);
    RadioSoftwareOnly.Parent := Form;
    RadioSoftwareOnly.Caption := 'Desinstalar apenas o software (manter perfis, progresso e configurações)';
    RadioSoftwareOnly.Left := ScaleX(24);
    RadioSoftwareOnly.Top := ScaleY(92);
    RadioSoftwareOnly.Width := ScaleX(426);
    RadioSoftwareOnly.Height := ScaleY(24);
    RadioSoftwareOnly.Checked := True;

    RadioEverything := TNewRadioButton.Create(Form);
    RadioEverything.Parent := Form;
    RadioEverything.Caption := 'Desinstalar tudo (remover software, pasta oculta de perfis, registros e temporários)';
    RadioEverything.Left := ScaleX(24);
    RadioEverything.Top := ScaleY(124);
    RadioEverything.Width := ScaleX(426);
    RadioEverything.Height := ScaleY(34);
    RadioEverything.Checked := False;

    OkBtn := TNewButton.Create(Form);
    OkBtn.Parent := Form;
    OkBtn.Caption := 'Continuar';
    OkBtn.ModalResult := mrOk;
    OkBtn.Default := True;
    OkBtn.Left := ScaleX(262);
    OkBtn.Top := ScaleY(186);
    OkBtn.Width := ScaleX(92);
    OkBtn.Height := ScaleY(28);

    CancelBtn := TNewButton.Create(Form);
    CancelBtn.Parent := Form;
    CancelBtn.Caption := 'Cancelar';
    CancelBtn.ModalResult := mrCancel;
    CancelBtn.Cancel := True;
    CancelBtn.Left := ScaleX(362);
    CancelBtn.Top := ScaleY(186);
    CancelBtn.Width := ScaleX(88);
    CancelBtn.Height := ScaleY(28);

    if Form.ShowModal() = mrOk then
    begin
      PurgeAllUserDataOnUninstall := RadioEverything.Checked;
      Result := True;
    end;
  finally
    Form.Free();
  end;
end;

function HasUninstallSwitch(SwitchName: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), SwitchName) = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function InitializeUninstall(): Boolean;
begin
  PurgeAllUserDataOnUninstall := HasUninstallSwitch('/PURGEDATA');
  if UninstallSilent() then
  begin
    Result := True;
    Exit;
  end;
  Result := AskUninstallModeDialog();
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserProfileDir, HiddenDataDir, LegacyDataDir, TempDataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and PurgeAllUserDataOnUninstall then
  begin
    UserProfileDir := GetEnv('USERPROFILE');
    if UserProfileDir <> '' then
    begin
      HiddenDataDir := AddBackslash(UserProfileDir) + '.alphakids';
      if DirExists(HiddenDataDir) then
        DelTree(HiddenDataDir, True, True, True);
    end;

    LegacyDataDir := GetEnv('LOCALAPPDATA');
    if LegacyDataDir <> '' then
    begin
      LegacyDataDir := AddBackslash(LegacyDataDir) + 'AlphaKids';
      if DirExists(LegacyDataDir) then
        DelTree(LegacyDataDir, True, True, True);
    end;

    TempDataDir := AddBackslash(GetTempDir()) + 'AlphaKids';
    if DirExists(TempDataDir) then
      DelTree(TempDataDir, True, True, True);

    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Lexikognos\AlphaKids');
    RegDeleteKeyIfEmpty(HKCU, 'Software\Lexikognos');
  end;
end;
