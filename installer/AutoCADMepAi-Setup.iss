; Script đóng gói file cài đặt chuyên nghiệp (.exe) bằng Inno Setup (https://jrsoftware.org/isinfo.php)
; Cài đặt trực tiếp vào %APPDATA%\Autodesk\ApplicationPlugins\AutoCADMepAi.bundle (không cần quyền Admin)

#define MyAppName "PolaMEP Tool"
#define MyAppVersion "3.7.2"
#define MyAppPublisher "Polaris Consultants"
#define BundleSource "..\dist\v3.7.2\AutoCADMepAi.bundle"

[Setup]
AppId={{7E4A6D21-9A2B-4E11-8B84-9E5C1D2A2023}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
SetupIconFile=assets\pola-logo.ico
DefaultDirName={userappdata}\Autodesk\ApplicationPlugins\AutoCADMepAi.bundle
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\releases\v{#MyAppVersion}
OutputBaseFilename=PolaMEP Tool Setup v{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#BundleSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
  MsgBox('Lưu ý: Hãy đảm bảo đã đóng AutoCAD 2023 trước khi bấm OK để cài đặt ' + '{#MyAppName} v{#MyAppVersion}.', mbInformation, MB_OK);
end;
