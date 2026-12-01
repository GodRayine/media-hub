; Payload/Version/FilesList are generated and validated by build_installer.py.
#ifndef Payload
  #error Payload is required
#endif
[Setup]
AppId={{B97DA40A-10DA-4B6D-BE79-14F44E97A80B}
AppName=Media Hub
AppVersion={#Version}
AppVerName=Media Hub alpha {#Version}
AppPublisher=Media Hub
DefaultDirName={localappdata}\Programs\MediaHub
DefaultGroupName=Media Hub
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#Output}
OutputBaseFilename=MediaHub-{#Version}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile={#Payload}\LICENSE
UninstallDisplayIcon={app}\MediaHub.Desktop.exe
SetupIconFile={#SourceRoot}\src\MediaHub.Desktop\Assets\tray.ico
AppMutex=Local\MediaHub.Desktop.Runtime
CloseApplications=no
RestartApplications=no
DisableProgramGroupPage=yes
SetupLogging=yes
Uninstallable=yes
VersionInfoVersion={#Version}
[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; Flags: unchecked
[Dirs]
Name: "{app}\Media"; Flags: uninsneveruninstall
[Files]
#include FilesList
[Icons]
Name: "{autoprograms}\Media Hub"; Filename: "{app}\MediaHub.Desktop.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Media Hub"; Filename: "{app}\MediaHub.Desktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\MediaHub.Desktop.exe"; Description: "Открыть Media Hub"; Flags: nowait postinstall skipifsilent
[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
end;
