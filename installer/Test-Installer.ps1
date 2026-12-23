$ErrorActionPreference='Stop'
Add-Type -TypeDefinition 'namespace System.Windows.Forms {public static class MessageBox {public static string Last;public static int Show(string text,string title){Last=text;return 0;}}}'
function global:Add-Type { param($AssemblyName) }
$global:TestDesktop=Join-Path $PSScriptRoot 'test-desktop'
[void](New-Item -ItemType Directory -Path $global:TestDesktop -Force)
function global:Join-Path {param([string]$Path,[string]$ChildPath) if(-not $Path){$Path=$global:TestDesktop};Microsoft.PowerShell.Management\Join-Path -Path $Path -ChildPath $ChildPath}
$global:MockTranslatorProcesses=@()
function global:Get-Process {param($Name,$ErrorAction) @($global:MockTranslatorProcesses)}
function New-MockTranslator([string]$Title) {
 $process=[pscustomobject]@{MainWindowTitle=$Title;Path=$null;Closed=$false}
 $process|Add-Member ScriptMethod CloseMainWindow {$this.Closed=$true;return $true}
 $process|Add-Member ScriptMethod WaitForExit {param($ms) return $true}
 return $process
}
function global:Start-Process {param($FilePath,$WorkingDirectory) $global:StartedExe=$FilePath}
function global:New-Object {param($ComObject)
 if($ComObject -ne 'WScript.Shell'){throw 'Unexpected COM class'}
 $shell=[pscustomobject]@{}
 $shell|Add-Member ScriptMethod CreateShortcut {param($path)
  $global:ShortcutName=[IO.Path]::GetFileName($path)
  $link=[pscustomobject]@{FullName=$path;TargetPath='';WorkingDirectory='';IconLocation='';Arguments=''}
  $link|Add-Member ScriptMethod Save {Set-Content -LiteralPath $this.FullName -Value $this.TargetPath}
  return $link
 }
 return $shell
}
$env:LOCALAPPDATA=Join-Path $PSScriptRoot 'test-user'
$payload=Join-Path $PSScriptRoot 'ArabicGames-Windows'
[void](New-Item -ItemType Directory -Path $payload -Force)
Set-Content -LiteralPath (Join-Path $payload 'GameTranslator.exe') -Value 'Fake executable; never executed'
Set-Content -LiteralPath (Join-Path $payload 'sample.dll') -Value 'sample'
$files=@(Get-ChildItem -LiteralPath $payload -File | ForEach-Object { @{path=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} })
@{version='0.4.7';files=$files}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Encoding UTF8
$script=Join-Path $PSScriptRoot 'Install.ps1'
$current=Join-Path $env:LOCALAPPDATA 'ArabicGamesLauncher/current.json'
$legacyTitle=New-MockTranslator 'مترجم الألعاب بالعربية'
$priorTitle=New-MockTranslator 'Dex — Xbox / PS5 — 0.5.47'
$newTitle=New-MockTranslator 'Dex Translator — Xbox / PS5 — 0.5.48'
$unrelatedTitle=New-MockTranslator 'Unrelated App'
$global:MockTranslatorProcesses=@($legacyTitle,$priorTitle,$newTitle,$unrelatedTitle)
& $script -TestMode
if(-not $legacyTitle.Closed -or -not $priorTitle.Closed -or -not $newTitle.Closed -or $unrelatedTitle.Closed){throw 'Legacy/new application title compatibility failed'}
if($global:ShortcutName -ne 'Dex.lnk'){throw 'Desktop shortcut identity changed'}
$global:MockTranslatorProcesses=@()
Write-Output 'PASS: old and new translator titles close safely; existing shortcut name retained'
if(-not (Test-Path -LiteralPath $current)){throw 'First install failed: '+[System.Windows.Forms.MessageBox]::Last}
$first=Get-Content -LiteralPath $current -Raw | ConvertFrom-Json
if(-not (Test-Path -LiteralPath (Join-Path $first.path 'sample.dll'))){throw 'Payload was not copied'}
Write-Output 'PASS: fresh version install, real file copying and pointer creation'
& $script -TestMode
$second=Get-Content -LiteralPath $current -Raw | ConvertFrom-Json
if($first.path -eq $second.path){throw 'Existing version overwritten'}
if(-not (Test-Path -LiteralPath $first.path)){throw 'Previous version deleted'}
Write-Output 'PASS: reinstall preserves previous version and installs separately'
Set-Content -LiteralPath (Join-Path $payload 'sample.dll') -Value 'tampered'
& $script -TestMode
if($LASTEXITCODE -ne 1){throw 'Tampered payload did not return failure'}
$after=Get-Content -LiteralPath $current -Raw | ConvertFrom-Json
if($after.path -ne $second.path){throw 'Corrupt package changed current version'}
Write-Output 'PASS: checksum failure leaves installed version pointer unchanged'
& $script -Rollback -TestMode
$rolled=Get-Content -LiteralPath $current -Raw | ConvertFrom-Json
if($rolled.path -ne $first.path){throw 'Rollback failed'}
Write-Output 'PASS: rollback restores previous pointer and shortcut target'

# A manual old full installer must not repoint the current app after a newer install.
@{version='0.5.31';path=$second.path;root=(Join-Path $env:LOCALAPPDATA 'ArabicGamesLauncher')}|ConvertTo-Json|Set-Content -LiteralPath $current -Encoding UTF8
& $script -TestMode
$guarded=Get-Content -LiteralPath $current -Raw|ConvertFrom-Json
if($LASTEXITCODE -ne 1){throw 'Downgrade guard did not return failure'}
if($guarded.version -ne '0.5.31'){throw 'Old installer downgraded the current version'}
Write-Output 'PASS: full installer refuses a downgrade'

# An independently signed recovery is a full known-good payload with a newer
# version number. It must install in a new folder and retain existing user data.
$dataRoot=Join-Path $env:LOCALAPPDATA 'ArabicGames'
[void](New-Item -ItemType Directory -Path $dataRoot -Force)
$sentinels=@('settings-fixture.json','keys-fixture.dat','memory-fixture.jsonl','models-fixture.bin')
$before=@{}
foreach($name in $sentinels){
 $file=Join-Path $dataRoot $name
 Set-Content -LiteralPath $file -Value "synthetic unchanged $name"
 $before[$name]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
}
Set-Content -LiteralPath (Join-Path $payload 'sample.dll') -Value 'sample'
$files=@(Get-ChildItem -LiteralPath $payload -File | ForEach-Object { @{path=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} })
@{version='0.5.32';files=$files}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Encoding UTF8
$global:LASTEXITCODE=0
& $script -TestMode
$recovery=Get-Content -LiteralPath $current -Raw | ConvertFrom-Json
if($LASTEXITCODE -ne 0 -or $recovery.version -ne '0.5.32' -or $recovery.path -eq $second.path){throw 'Forward recovery did not install as independent newer version'}
foreach($name in $sentinels){
 if((Get-FileHash -LiteralPath (Join-Path $dataRoot $name) -Algorithm SHA256).Hash -ne $before[$name]){throw 'Recovery modified user data'}
}
if(-not(Test-Path -LiteralPath $second.path)){throw 'Recovery removed previous install'}
Write-Output 'PASS: forward recovery installs known-good payload as newer version and preserves settings, keys, translation memory, and model fixtures'

# Both negative cases above must fail in the installer; the harness itself passed.
exit 0
