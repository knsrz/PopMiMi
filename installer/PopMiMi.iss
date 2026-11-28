#ifndef AppVersion
  #error AppVersion is required
#endif
#ifndef RuntimeId
  #error RuntimeId is required
#endif

#if RuntimeId == "win-arm64"
  #define TargetArchitecture "arm64"
#elif RuntimeId == "win-x64"
  #define TargetArchitecture "x64os"
#else
  #error Unsupported RuntimeId
#endif

[Setup]
AppId={{18085A44-35B5-43F6-B94A-406520ABB09C}
AppName=PopMiMi
AppVersion={#AppVersion}
AppPublisher=PopMiMi
AppPublisherURL=https://github.com/knsrz/PopMiMi
AppUpdatesURL=https://github.com/knsrz/PopMiMi/releases/latest
DefaultDirName={localappdata}\Programs\PopMiMi
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\PopMiMi.exe
SetupIconFile=..\PopMiMi.ico
VersionInfoVersion={#AppVersion}
AppMutex=Local\PopMiMi.Desktop
PrivilegesRequired=lowest
MinVersion=10.0.17763
ArchitecturesAllowed={#TargetArchitecture}
ArchitecturesInstallIn64BitMode={#TargetArchitecture}
OutputDir=..\dist\release
OutputBaseFilename=PopMiMi-v{#AppVersion}-{#RuntimeId}-Setup
Compression=lzma2/fast
SolidCompression=yes

[Files]
Source: "..\dist\publish\{#RuntimeId}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\PopMiMi"; Filename: "{app}\PopMiMi.exe"; Parameters: "--settings"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "PopMiMi"; ValueData: """{app}\PopMiMi.exe"" --startup"; Check: StartupWasEnabled

[Run]
Filename: "{app}\PopMiMi.exe"; Parameters: "--settings"; Description: "Open PopMiMi"; Flags: postinstall nowait skipifsilent

[Code]
const
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function StartupWasEnabled: Boolean;
begin
  Result := RegValueExists(HKCU, StartupKey, 'PopMiMi');
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
begin
  if (Step = usPostUninstall) and RegQueryStringValue(HKCU, StartupKey, 'PopMiMi', Command) then
    if CompareText(Command, '"' + ExpandConstant('{app}\PopMiMi.exe') + '" --startup') = 0 then
      RegDeleteValue(HKCU, StartupKey, 'PopMiMi');
end;
