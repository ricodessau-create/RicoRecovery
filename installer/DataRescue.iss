#ifndef AppVersion
  #error Die Version muss mit /DAppVersion=x.y.z übergeben werden.
#endif

[Setup]
AppId={{6F4B7D1E-3A52-4C8E-9B1D-5E2A7C9D4F10}
AppName=DataRescue by RicoDessau
AppVersion={#AppVersion}
AppVerName=DataRescue {#AppVersion}
AppPublisher=RicoDessau
AppPublisherURL=https://ricodessau.de
AppSupportURL=https://ricodessau.de
AppCopyright=RicoDessau
DefaultDirName={autopf}\DataRescue
DefaultGroupName=DataRescue
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\installer-out
OutputBaseFilename=DataRescue-Setup-{#AppVersion}
SetupIconFile=..\src\RicoRecovery.App\Assets\DataRescue.ico
UninstallDisplayIcon={app}\DataRescue.exe
UninstallDisplayName=DataRescue by RicoDessau
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
LanguageDetectionMethod=none
CloseApplications=yes

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\DataRescue"; Filename: "{app}\DataRescue.exe"
Name: "{autodesktop}\DataRescue"; Filename: "{app}\DataRescue.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\DataRescue.exe"; Description: "DataRescue jetzt starten"; Flags: nowait postinstall skipifsilent runascurrentuser
