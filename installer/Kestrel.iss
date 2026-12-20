; Kestrel installer (Inno Setup 6). Build: tools\build-setup.ps1
; All users (Program Files), one admin prompt, no questions. /CURRENTUSER on the command line still works (in-app updates).

#ifndef AppVersion
  #define AppVersion "1.6.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

; /DDev: the development copy, a separate app next to the released one.
#ifdef Dev
  #define Name "Kestrel Dev"
  #define Exe "KestrelDev.exe"
  #define Id "{{A05E7C32-F19D-4D68-95BA-2C7F63D81E4B}"
#else
  #define Name "Kestrel"
  #define Exe "Kestrel.exe"
  #define Id "{{6C1E2B8A-4F7D-4E52-9B4C-2A8F0E6D7C31}"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#AppVersion}
AppVerName={#Name} {#AppVersion}
AppPublisher=Malthen
AppPublisherURL=https://github.com/mustafamelihcetin/kestrel-app
AppSupportURL=https://github.com/mustafamelihcetin/kestrel-app/issues
AppUpdatesURL=https://github.com/mustafamelihcetin/kestrel-app/releases
DefaultDirName={autopf}\{#Name}
DefaultGroupName={#Name}
#ifdef Dev
PrivilegesRequired=lowest
#else
PrivilegesRequired=admin
#endif
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
#ifdef Dev
OutputDir=..\artifacts\dev
OutputBaseFilename=Kestrel-Dev-Setup
SetupIconFile=..\src\Kestrel\Assets\dev\kestrel.ico
#else
OutputDir=..\artifacts
OutputBaseFilename=Kestrel-Setup-{#AppVersion}
SetupIconFile=..\src\Kestrel\Assets\kestrel.ico
#endif
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName={#Name}
WizardStyle=modern dynamic
WizardSmallImageFile=small-light-55.bmp,small-light-110.bmp
WizardSmallImageFileDynamicDark=small-dark-55.bmp,small-dark-110.bmp
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=auto
#ifdef Dev
Compression=lzma2/fast
#else
Compression=lzma2/ultra64
#endif
SolidCompression=yes
#ifdef Sign
SignTool=kestrel
SignedUninstaller=yes
#endif
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Messages]
en.ReadyLabel2b=Click Install. It takes a few seconds, then Kestrel opens by itself.
tr.ReadyLabel2b=Kur'a tıkla. Birkaç saniye sürer, sonra Kestrel kendiliğinden açılır.

[CustomMessages]
en.DeleteData=Also delete Kestrel's settings, History and registry backups?%n%nChoose No to keep them, so a reinstall picks up where you left off.
tr.DeleteData=Kestrel'in ayarları, geçmişi ve kayıt defteri yedekleri de silinsin mi?%n%nHayır dersen saklanır; yeniden kurunca kaldığın yerden devam edersin.

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}"

[Run]
; Refreshes the "open as admin without asking" task for users who switched it on in Settings. Never switches it on.
Filename: "{app}\{#Exe}"; Parameters: "--enable-admin-task"; Flags: runhidden waituntilterminated; Check: IsAdminInstallMode
Filename: "{app}\{#Exe}"; Flags: nowait skipifsilent
; After an in-app update (/SILENT), start Kestrel again. The Microsoft Store installs with /STORE: silent and no window afterwards.
Filename: "{app}\{#Exe}"; Flags: nowait; Check: WizardSilent and ReleasedCopy and not StoreInstall

[UninstallRun]
; Put back programs Kestrel delayed, and remove Kestrel's own scheduled tasks.
Filename: "{app}\{#Exe}"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "KestrelCleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  UserUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6C1E2B8A-4F7D-4E52-9B4C-2A8F0E6D7C31}_is1';

{ Moving from a just-for-me install to all users: remove the old copy by hand. Its own uninstaller is
  not run on purpose, because it would put back the programs Kestrel delayed. Settings and history live
  in %LocalAppData%\Kestrel and are kept; Kestrel re-points its scheduled tasks on first start. }
function StoreInstall(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/STORE') = 0 then Result := True;
end;

function ReleasedCopy(): Boolean;
begin
#ifdef Dev
  Result := False;
#else
  Result := True;
#endif
end;

procedure RemoveUserCopy();
var
  Loc, Expected: String;
  ResultCode: Integer;
begin
  if not RegQueryStringValue(HKCU, UserUninstallKey, 'InstallLocation', Loc) then exit;
  Loc := RemoveBackslash(Loc);
  Expected := ExpandConstant('{localappdata}\Programs\Kestrel');
  { Only ever the folder the per-user installer uses, and never the one just installed. }
  if (CompareText(Loc, Expected) = 0) and (CompareText(Loc, RemoveBackslash(ExpandConstant('{app}'))) <> 0) then
  begin
    { An open old copy would keep its files locked: close only that copy. }
    Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -Command "Get-Process Kestrel -ErrorAction SilentlyContinue | Where-Object { $_.Path -like ''' + Loc + '\*'' } | Stop-Process -Force"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    DelTree(Loc, True, True, True);
  end;
  RegDeleteKeyIncludingSubkeys(HKCU, UserUninstallKey);
  DeleteFile(ExpandConstant('{userdesktop}\Kestrel.lnk'));
  DeleteFile(ExpandConstant('{userprograms}\Kestrel.lnk'));
end;

{ Uninstall: settings and History stay unless the user says otherwise (a reinstall picks them up again).
  Asked only in a normal uninstall, never in a silent one. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    if MsgBox(ExpandConstant('{cm:DeleteData}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{localappdata}\{#Name}'), True, True, True);
      DelTree(ExpandConstant('{commonappdata}\{#Name}'), True, True, True);
    end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and IsAdminInstallMode then RemoveUserCopy();
end;
