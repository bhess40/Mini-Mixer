#ifndef MyAppVersion
  #define MyAppVersion "0.1.1"
#endif

#ifndef MyAppRuntime
  #define MyAppRuntime "win-x64"
#endif

#ifndef MyPublishDir
  #define MyPublishDir "..\artifacts\publish\" + MyAppRuntime + "\" + MyAppVersion
#endif

#ifndef MyInstallerOutputDir
  #define MyInstallerOutputDir "..\artifacts\installer\" + MyAppVersion
#endif

#define MyAppName "Mini Mixer"
#define MyAppExeName "MiniMixer.exe"
#define MyAppPublisher "Mini Mixer"
#define MyAppId "{{B1C2A9D9-0E1D-4D7C-8CF0-2AC7D4F685A8}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Mini Mixer
DefaultGroupName=Mini Mixer
DisableProgramGroupPage=yes
SetupIconFile=..\MiniMixerApp\Assets\MiniMixer.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir={#MyInstallerOutputDir}
OutputBaseFilename=MiniMixer-Setup-{#MyAppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesAssociations=no
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "launchafterinstall"; Description: "Launch Mini Mixer after setup completes"; Flags: unchecked

[Files]
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Mini Mixer"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Mini Mixer"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Mini Mixer"; Flags: nowait postinstall skipifsilent; Tasks: launchafterinstall
