; Kestrel installer (Inno Setup 6). Build: tools\build-setup.ps1
; All users (Program Files) by default, one admin prompt; "Only for me" is offered in the dialog.

#ifndef AppVersion
  #define AppVersion "1.5.3"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{6C1E2B8A-4F7D-4E52-9B4C-2A8F0E6D7C31}
AppName=Kestrel
AppVersion={#AppVersion}
AppVerName=Kestrel {#AppVersion}
AppPublisher=Malthen
AppPublisherURL=https://github.com/mustafamelihcetin/kestrel-app
AppSupportURL=https://github.com/mustafamelihcetin/kestrel-app/issues
AppUpdatesURL=https://github.com/mustafamelihcetin/kestrel-app/releases
DefaultDirName={autopf}\Kestrel
DefaultGroupName=Kestrel
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=Kestrel-Setup-{#AppVersion}
SetupIconFile=..\src\Kestrel\Assets\kestrel.ico
UninstallDisplayIcon={app}\Kestrel.exe
UninstallDisplayName=Kestrel
WizardStyle=modern dynamic
WizardSmallImageFile=small-light-55.bmp,small-light-110.bmp
WizardSmallImageFileDynamicDark=small-dark-55.bmp,small-dark-110.bmp
DisableWelcomePage=yes
DisableReadyPage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=auto
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
en.ReadyLabel2b=Click Install to continue.
tr.ReadyLabel2b=Kurmak için Kur'a tıkla.

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Kestrel"; Filename: "{app}\Kestrel.exe"
Name: "{autodesktop}\Kestrel"; Filename: "{app}\Kestrel.exe"

[Run]
Filename: "{app}\Kestrel.exe"; Description: "{cm:LaunchProgram,Kestrel}"; Flags: nowait postinstall skipifsilent
; After an in-app update (/SILENT), start Kestrel again.
Filename: "{app}\Kestrel.exe"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Put back programs Kestrel delayed, and remove Kestrel's own scheduled tasks.
Filename: "{app}\Kestrel.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "KestrelCleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
