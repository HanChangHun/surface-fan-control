#ifndef AppVersion
  #define AppVersion "0.7.1"
#endif
#ifndef AppSource
  #define AppSource "..\dist\app"
#endif
#ifndef OutputRoot
  #define OutputRoot "..\dist"
#endif
#ifndef RepositoryUrl
  #define RepositoryUrl "https://github.com/HanChangHun/surface-fan-control"
#endif

[Setup]
AppId={{8D499747-B8D2-47C3-AE47-43BD2639A36D}
AppName=Surface Fan
AppVersion={#AppVersion}
AppVerName=Surface Fan {#AppVersion}
AppPublisher=HanChangHun
AppPublisherURL={#RepositoryUrl}
AppSupportURL={#RepositoryUrl}
AppUpdatesURL={#RepositoryUrl}/releases
DefaultDirName={localappdata}\Programs\Surface Fan
DefaultGroupName=Surface Fan
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputRoot}
OutputBaseFilename=SurfaceFan-{#AppVersion}-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Surface Fan
UninstallDisplayIcon={app}\surface-fan.ico
SetupIconFile=..\assets\surface-fan.ico
AppMutex=Local\SurfaceFanControl-Session
CloseApplications=no
RestartApplications=no
SetupLogging=yes
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany=HanChangHun
VersionInfoDescription=Surface Fan installer

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"

[CustomMessages]
english.LaunchSurfaceFan=Launch Surface Fan (Windows administrator approval required)
korean.LaunchSurfaceFan=Surface Fan 실행 (Windows 관리자 승인 필요)
english.CloseBeforeUninstall=Close Surface Fan first so it can restore automatic fan control, then run Uninstall again.
korean.CloseBeforeUninstall=팬 자동 제어로 복귀하도록 Surface Fan을 먼저 닫은 뒤 제거를 다시 실행하세요.

[Files]
Source: "{#AppSource}\SurfaceFanControl.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\surface-fan.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Surface Fan"; Filename: "{app}\SurfaceFanControl.exe"; WorkingDir: "{app}"; IconFilename: "{app}\surface-fan.ico"; AppUserModelID: "HanChangHun.SurfaceFan"

[Run]
Filename: "{app}\SurfaceFanControl.exe"; Description: "{cm:LaunchSurfaceFan}"; WorkingDir: "{app}"; Flags: postinstall shellexec skipifsilent unchecked

[Code]
function InitializeUninstall(): Boolean;
begin
  Result := not CheckForMutexes('Local\SurfaceFanControl-Session');
  if not Result then
    MsgBox(CustomMessage('CloseBeforeUninstall'), mbInformation, MB_OK);
end;
