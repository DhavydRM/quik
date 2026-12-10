; Script Inno Setup do QUIK (QuickTV) — adaptado para atualização limpa sobre instalação existente

#define MyAppName "QUIK"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "Dhavyd Romano"
#define MyAppExeName "QuickTV.exe"

[Setup]
AppId={{5E4B49F7-7CF5-43DA-8A7B-0A2ED42F7BC8}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
UsePreviousAppDir=yes
UsePreviousTasks=yes
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..
OutputBaseFilename=Instalador_QUIK_Setup
SetupIconFile=..\app_icon.ico
UninstallDisplayIcon={app}\app_icon.ico
UninstallDisplayName={#MyAppName}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
CloseApplicationsFilter=*.exe,*.dll
ChangesAssociations=no
ShowLanguageDialog=yes
WizardStyle=modern light
WizardImageFile=WizardImage0.png
WizardSmallImageFile=WizardSmallImage0.png

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startupicon"; Description: "Iniciar automaticamente com o Windows (Recomendado)"; GroupDescription: "Inicialização:"

[InstallDelete]
; Remove binários e atalhos antigos antes de copiar a nova versão
Type: files; Name: "{app}\QuickTV.exe"
Type: files; Name: "{app}\QUIK.exe"
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{app}\*.deps.json"
Type: files; Name: "{app}\*.runtimeconfig.json"
Type: files; Name: "{userstartup}\QUIK.lnk"
Type: files; Name: "{userstartup}\QuickTV.lnk"

[Files]
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\app_icon.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\D3DCompiler_47_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\PenImc_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\PresentationNative_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\vcruntime140_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net8.0-windows10.0.19041.0\win-x64\publish\wpfgfx_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app_icon.ico"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"; IconFilename: "{app}\app_icon.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app_icon.ico"; Tasks: desktopicon
Name: "{userstartup}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app_icon.ico"; Tasks: startupicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure RunHidden(const FileName, Params: string);
var
  ResultCode: Integer;
begin
  Exec(FileName, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure StopAndCleanOldServices();
begin
  // 1. Encerra qualquer instância ativa do QUIK / QuickTV
  RunHidden('taskkill.exe', '/f /t /im QuickTV.exe');
  RunHidden('taskkill.exe', '/f /t /im QUIK.exe');

  // 2. Para e remove serviços antigos do Windows (caso tenham sido registrados anteriormente)
  RunHidden('sc.exe', 'stop QUIK');
  RunHidden('sc.exe', 'delete QUIK');
  RunHidden('sc.exe', 'stop QuickTV');
  RunHidden('sc.exe', 'delete QuickTV');

  // 3. Remove tarefas agendadas antigas (caso existam)
  RunHidden('schtasks.exe', '/delete /tn "QUIK" /f');
  RunHidden('schtasks.exe', '/delete /tn "QuickTV" /f');

  // 4. Remove chaves de inicialização legadas no Registro do usuário
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'QUIK');
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'QuickTV');

  // Aguarda liberação completa de handles de arquivos antes de sobrescrever
  Sleep(600);
end;

function InitializeSetup(): Boolean;
begin
  StopAndCleanOldServices();
  Result := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopAndCleanOldServices();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopAndCleanOldServices();
  Result := True;
end;
