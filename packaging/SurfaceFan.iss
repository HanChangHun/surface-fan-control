#ifndef AppVersion
  #define AppVersion "0.12.1"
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
english.LaunchSurfaceFan=Launch Surface Fan
korean.LaunchSurfaceFan=Surface Fan 실행
english.CloseBeforeUninstall=Choose Exit in the Surface Fan tray menu to restore automatic fan control, then run Uninstall again. Closing the window only hides it.
korean.CloseBeforeUninstall=Surface Fan 트레이 메뉴에서 '종료'를 선택한 뒤 제거를 다시 실행하세요. 창의 X 버튼은 트레이로 숨깁니다.
english.StartupCleanupFailed=The startup registration could not be removed. Open Surface Fan, turn off Start with Windows, exit from the tray, then try uninstalling again.
korean.StartupCleanupFailed=자동 시작 등록을 제거하지 못했습니다. 앱에서 자동 시작을 끄고 트레이의 '종료'를 선택한 뒤 제거를 다시 시도해 주세요.

[Messages]
english.SetupAppRunningError=%1 is running. Choose Exit in its tray menu, then click OK to continue. Closing the window only hides it.
korean.SetupAppRunningError=%1이 실행 중입니다. 트레이 메뉴에서 '종료'를 선택한 뒤 확인을 누르세요. 창의 X 버튼은 트레이로 숨깁니다.

[Files]
Source: "{#AppSource}\SurfaceFan.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\SurfaceFanControl.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\SurfaceFanStartupCleanup.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\SurfaceFanUpdater.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\surface-fan.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppSource}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Surface Fan"; Filename: "{app}\SurfaceFan.exe"; WorkingDir: "{app}"; IconFilename: "{app}\surface-fan.ico"; AppUserModelID: "HanChangHun.SurfaceFan"

[Run]
Filename: "{app}\SurfaceFan.exe"; Description: "{cm:LaunchSurfaceFan}"; WorkingDir: "{app}"; Flags: postinstall shellexec skipifsilent unchecked

[Code]
function InitializeUninstall(): Boolean;
var
  CleanupResult: Integer;
begin
  Result := not CheckForMutexes('Local\SurfaceFanControl-Session');
  if not Result then
  begin
    MsgBox(CustomMessage('CloseBeforeUninstall'), mbInformation, MB_OK);
    Exit;
  end;
  Result := Exec(ExpandConstant('{app}\SurfaceFanStartupCleanup.exe'), '', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, CleanupResult);
  if Result then
    Result := CleanupResult = 0;
  if not Result then
    MsgBox(CustomMessage('StartupCleanupFailed'), mbError, MB_OK);
end;
