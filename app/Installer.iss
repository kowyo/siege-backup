#ifndef PublishDir
  #define PublishDir "artifacts\publish"
#endif
#ifndef OutputPath
  #define OutputPath "artifacts"
#endif

[Setup]
AppId=SiegeBackup.WinUI
AppName=Siege Backup
AppVersion=1.0.5
VersionInfoVersion=1.0.5
DefaultDirName={localappdata}\Programs\Siege Backup
DefaultGroupName=Siege Backup
UninstallDisplayIcon={app}\Assets\Siege2026.ico
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=Assets\Siege2026.ico
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputPath}
OutputBaseFilename=SiegeBackupSetup-x64

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{userprograms}\Siege Backup"; Filename: "{app}\SiegeBackup.exe"; IconFilename: "{app}\Assets\Siege2026.ico"

[Run]
Filename: "{app}\SiegeBackup.exe"; Description: "Open Siege Backup"; Flags: nowait postinstall skipifsilent
