#ifndef DexVersion
  #error DexVersion is required
#endif
#ifndef PayloadDir
  #error PayloadDir is required
#endif

[Setup]
AppId=DexArabicGamesInstaller
AppName=Dex Translator
AppVersion={#DexVersion}
DefaultDirName={localappdata}\ArabicGamesLauncher
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
OutputDir=..\out
OutputBaseFilename=Dex-Setup
SetupIconFile=..\windows\src\GameTranslator.App\Assets\GameTranslator.ico
Compression=lzma2/fast
SolidCompression=yes
DisableProgramGroupPage=yes

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{tmp}\dex-payload"; Excludes: "ArabicGames-Source-*.zip,START-HERE-ar.txt"; Flags: recursesubdirs createallsubdirs deleteafterinstall

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  ExitCode: Integer;
  Params: String;
begin
  if CurStep <> ssPostInstall then
    exit;
  Params := '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' +
    ExpandConstant('{tmp}\dex-payload\Install.ps1') + '"';
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      Params, '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    RaiseException('Could not start the Dex Translator installer.');
  if ExitCode <> 0 then
    RaiseException('Dex Translator installation did not finish. The previous installed version remains available.');
end;
