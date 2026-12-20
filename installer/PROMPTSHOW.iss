; PROMPTSHOW installer (Inno Setup 6)
; Built by the GitHub Actions workflow:  iscc /DAppVersion=0.1.0 installer\PROMPTSHOW.iss

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{781DE8B5-E430-446F-9C5C-503C7F7E8DA5}
AppName=PROMPTSHOW
AppVersion={#AppVersion}
AppVerName=PROMPTSHOW {#AppVersion}
AppPublisher=Daniel Nunes
AppPublisherURL=https://github.com/NunesDanielPT/PROMPTSHOW
AppSupportURL=https://github.com/NunesDanielPT/PROMPTSHOW/issues
AppUpdatesURL=https://github.com/NunesDanielPT/PROMPTSHOW/releases
DefaultDirName={autopf}\PROMPTSHOW
DefaultGroupName=PROMPTSHOW
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=PROMPTSHOW-Setup-{#AppVersion}
SetupIconFile=..\src\PromptShow\Assets\promptshow.ico
UninstallDisplayIcon={app}\PromptShow.exe
UninstallDisplayName=PROMPTSHOW
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
RestartApplications=yes
WizardStyle=modern
ChangesAssociations=yes

[Languages]
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "assocscript"; Description: "Abrir guiões .promptshow com o PROMPTSHOW"; GroupDescription: "Associações:"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\PROMPTSHOW"; Filename: "{app}\PromptShow.exe"
Name: "{autodesktop}\PROMPTSHOW"; Filename: "{app}\PromptShow.exe"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.promptshow"; ValueType: string; ValueName: ""; ValueData: "PROMPTSHOW.Script"; Flags: uninsdeletevalue; Tasks: assocscript
Root: HKA; Subkey: "Software\Classes\PROMPTSHOW.Script"; ValueType: string; ValueName: ""; ValueData: "Guião PROMPTSHOW"; Flags: uninsdeletekey; Tasks: assocscript
Root: HKA; Subkey: "Software\Classes\PROMPTSHOW.Script\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\PromptShow.exe,0"; Tasks: assocscript
Root: HKA; Subkey: "Software\Classes\PROMPTSHOW.Script\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\PromptShow.exe"" ""%1"""; Tasks: assocscript

[Run]
Filename: "{app}\PromptShow.exe"; Description: "{cm:LaunchProgram,PROMPTSHOW}"; Flags: nowait postinstall skipifsilent
