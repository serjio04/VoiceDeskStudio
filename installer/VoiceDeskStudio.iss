#define AppName "VoiceDesk Studio"
#define AppVersion "1.1.0"
#define AppPublisher "VoiceDesk"
#define AppExeName "VoiceDeskStudio.exe"
#ifndef PublishDir
#define PublishDir "..\publish\win-x64"
#endif
#ifndef InstallerOutputDir
#define InstallerOutputDir "..\artifacts\installer"
#endif

[Setup]
AppId={{64D72D7E-9E8D-4F5C-B9D4-2D679C5F1942}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\VoiceDesk Studio
DefaultGroupName=VoiceDesk Studio
UninstallDisplayIcon={app}\{#AppExeName}
SetupIconFile={#SourcePath}..\Assets\voicedesk.ico
OutputDir={#InstallerOutputDir}
OutputBaseFilename=VoiceDeskStudio-Setup-{#AppVersion}-x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
DisableProgramGroupPage=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
UninstallDisplayName=VoiceDesk Studio 1.1
UsedUserAreasWarning=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные ярлыки:"; Flags: unchecked
Name: "startup"; Description: "Запускать VoiceDesk вместе с Windows"; GroupDescription: "Дополнительные параметры:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\VoiceDesk Studio"; Filename: "{app}\{#AppExeName}"
Name: "{group}\Удалить VoiceDesk Studio"; Filename: "{uninstallexe}"
Name: "{autodesktop}\VoiceDesk Studio"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[InstallDelete]
Type: filesandordirs; Name: "{app}\Assets"
Type: filesandordirs; Name: "{app}\Models"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    if MsgBox('Удалить записи, аудио и настройки VoiceDesk? Нажмите Нет, чтобы сохранить пользовательские данные.', mbConfirmation, MB_YESNO) = IDYES then
      DelTree(ExpandConstant('{localappdata}\VoiceDesk\Studio'), True, True, True);
  end;
end;

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "VoiceDeskStudio"; ValueData: """{app}\{#AppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Запустить VoiceDesk Studio"; Flags: postinstall nowait skipifsilent

