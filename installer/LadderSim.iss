; Publish into installer\publish first (see spec section 14), then compile this with Inno Setup.
[Setup]
AppName=Lightweight PLC Ladder Sim
AppVersion=0.1
DefaultDirName={autopf}\LadderSim
DefaultGroupName=Ladder Sim
OutputBaseFilename=LadderSim-Setup-0.1
OutputDir=output
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "publish\LadderSim.exe"; DestDir: "{app}"
Source: "publish\Samples\*"; DestDir: "{app}\Samples"; Flags: recursesubdirs
Source: "publish\README.txt"; DestDir: "{app}"; Flags: isreadme

[Icons]
Name: "{group}\Ladder Sim"; Filename: "{app}\LadderSim.exe"
Name: "{autodesktop}\Ladder Sim"; Filename: "{app}\LadderSim.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LadderSim.exe"; Description: "Launch Ladder Sim"; Flags: nowait postinstall skipifsilent
