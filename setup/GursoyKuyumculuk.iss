#define MyAppName "Gürsoy Kuyumculuk"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Gürsoy Kuyumculuk - YMH219 Dönem Projesi"
#define MyAppExeName "KuyumcuAI.Desktop.exe"

[Setup]
AppId={{8F9C3A2B-7E4D-4B1C-9A2E-5C6D7E8F9A01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\GursoyKuyumculuk
DefaultGroupName={#MyAppName}
OutputDir=.
OutputBaseFilename=GursoyKuyumculuk_Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\KuyumcuAI.Desktop\Assets\gursoy_logo.png

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstü kısayolu oluştur"; GroupDescription: "Ek görevler:"

[Files]
Source: "payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName} uygulamasını başlat"; Flags: nowait postinstall skipifsilent
