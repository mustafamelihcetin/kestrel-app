; Kestrel installer (Inno Setup 6). Build: tools\build-setup.ps1
; All users (Program Files), one admin prompt, no questions. /CURRENTUSER on the command line still works (in-app updates).

#ifndef AppVersion
  #define AppVersion "1.6.0"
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
PrivilegesRequiredOverridesAllowed=commandline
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
DisableFinishedPage=yes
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
en.ReadyLabel2b=Click Install. It takes a few seconds, then Kestrel opens by itself.
tr.ReadyLabel2b=Kur'a tıkla. Birkaç saniye sürer, sonra Kestrel kendiliğinden açılır.

[CustomMessages]
en.DeleteData=Also delete Kestrel's settings, History and registry backups?%n%nChoose No to keep them, so a reinstall picks up where you left off.
tr.DeleteData=Kestrel'in ayarları, geçmişi ve kayıt defteri yedekleri de silinsin mi?%n%nHayır dersen saklanır; yeniden kurunca kaldığın yerden devam edersin.

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Kestrel"; Filename: "{app}\Kestrel.exe"
Name: "{autodesktop}\Kestrel"; Filename: "{app}\Kestrel.exe"

[Run]
; All-users install is already elevated: let Kestrel open as admin without a prompt from now on (unless the user turned that off before).
Filename: "{app}\Kestrel.exe"; Parameters: "--enable-admin-task"; Flags: runhidden waituntilterminated; Check: IsAdminInstallMode
Filename: "{app}\Kestrel.exe"; Flags: nowait skipifsilent
; After an in-app update (/SILENT), start Kestrel again.
Filename: "{app}\Kestrel.exe"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Put back programs Kestrel delayed, and remove Kestrel's own scheduled tasks.
Filename: "{app}\Kestrel.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "KestrelCleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  UserUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6C1E2B8A-4F7D-4E52-9B4C-2A8F0E6D7C31}_is1';

{ Moving from a just-for-me install to all users: remove the old copy by hand. Its own uninstaller is
  not run on purpose, because it would put back the programs Kestrel delayed. Settings and history live
  in %LocalAppData%\Kestrel and are kept; Kestrel re-points its scheduled tasks on first start. }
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
      DelTree(ExpandConstant('{localappdata}\Kestrel'), True, True, True);
      DelTree(ExpandConstant('{commonappdata}\Kestrel'), True, True, True);
    end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and IsAdminInstallMode then RemoveUserCopy();
end;
