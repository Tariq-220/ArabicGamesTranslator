# SPDX-License-Identifier: AGPL-3.0-only
param([string]$LocalData = $env:LOCALAPPDATA,[switch]$TestMode)
$ErrorActionPreference='Stop'
try {
    if(-not $LocalData -or -not [System.IO.Path]::IsPathRooted($LocalData)){throw 'Dex cannot locate your local Windows data.'}
    $install=Join-Path $LocalData 'ArabicGamesLauncher'
    $currentPath=Join-Path $install 'current.json'
    if(-not (Test-Path -LiteralPath $currentPath -PathType Leaf)){throw 'No registered Dex installation. Do not uninstall it; contact us for the correct preview path.'}
    $current=Get-Content -LiteralPath $currentPath -Raw|ConvertFrom-Json
    $manifest=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'patch.json') -Raw|ConvertFrom-Json
    if($current.version -notmatch '^\d+\.\d+\.\d+$' -or [version]$current.version -ge [version]$manifest.version){throw 'The preview must be newer than the registered version so rollback remains available.'}
    $base=[System.IO.Path]::GetFullPath([string]$current.path)
    $installedRoot=if($current.root){[string]$current.root}else{$install}
    $versions=[System.IO.Path]::GetFullPath((Join-Path $installedRoot 'versions'))
    if(-not [string]::Equals([System.IO.Path]::GetDirectoryName($base),$versions,[StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path (Join-Path $base 'GameTranslator.exe') -PathType Leaf)){throw 'Registered Dex location is invalid. The preview will not change it.'}
    if(-not $TestMode -and (Get-Process -Name GameTranslator -ErrorAction SilentlyContinue)){throw 'Close all Dex windows before taking the local backup, then retry.'}
    # Reuse the installed native/runtime files only when the preview and the installed host match.
    if(-not [string]::Equals([System.IO.Path]::GetFullPath($installedRoot),[System.IO.Path]::GetFullPath($install),[StringComparison]::OrdinalIgnoreCase) -and -not (Test-Path $versions -PathType Container)){throw 'The registered versions directory cannot be verified.'}
    $appExe = Join-Path $base 'GameTranslator.exe'
    foreach($path in @($versions,$base,$appExe)){
        if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected redirected install path; no files were changed.'}
    }
    $oldRuntime=(Get-Content -LiteralPath (Join-Path $base 'GameTranslator.runtimeconfig.json') -Raw|ConvertFrom-Json).runtimeOptions.includedFrameworks
    $newRuntime=(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'files/GameTranslator.runtimeconfig.json') -Raw|ConvertFrom-Json).runtimeOptions.includedFrameworks
    if(-not $oldRuntime -or -not $newRuntime){throw 'Could not verify the installed Windows runtime.'}
    $oldIds=@($oldRuntime | ForEach-Object { "$($_.name)/$($_.version)" } | Sort-Object)
    $newIds=@($newRuntime | ForEach-Object { "$($_.name)/$($_.version)" } | Sort-Object)
    if(Compare-Object -ReferenceObject $oldIds -DifferenceObject $newIds){throw 'The Windows runtime differs from this preview. Installation stopped before any changes.'}
    $bundle = @{}; foreach($item in $manifest.files){$bundle[[IO.Path]::GetFileName([string]$item.path)]=$true}
    $deps=(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'files/GameTranslator.deps.json') -Raw|ConvertFrom-Json)
    foreach($target in $deps.targets.PSObject.Properties){
        foreach($lib in $target.Value.PSObject.Properties){
            if(-not $lib.Value.runtime){continue}
            foreach($file in $lib.Value.runtime.PSObject.Properties){
                $name=[IO.Path]::GetFileName($file.Name)
                if(-not $bundle.ContainsKey($name) -and -not (Test-Path -LiteralPath (Join-Path $base $name) -PathType Leaf)){throw "Existing runtime dependency missing: $name. Installation stopped."}
            }
        }
    }

    $backup=Join-Path $install ('preview-backups/'+ (Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,6))
    [void](New-Item -ItemType Directory -Path $backup -Force)
    Copy-Item -LiteralPath $currentPath -Destination (Join-Path $backup 'current.json')
    $previous=Join-Path $install 'previous.json'
    if(Test-Path -LiteralPath $previous -PathType Leaf){Copy-Item -LiteralPath $previous -Destination (Join-Path $backup 'previous.json')}
    foreach($relative in @('GameTranslatorArabic/settings-ar.json','GameTranslatorArabic/secure.dat','ArabicGames/Comparison','ArabicGames/Quality','ArabicGames/TranslationCache','ArabicGames/shared-dialogue.jsonl')){
        $source=Join-Path $LocalData $relative
        if(Test-Path -LiteralPath $source){
            $destination=Join-Path $backup $relative
            [void](New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force)
            Copy-Item -LiteralPath $source -Destination $destination -Recurse
        }
    }
    Write-Host "Local backup: $backup"
    & (Join-Path $PSScriptRoot 'Reading-Fix.ps1') -BasePath $base -InstallRoot $install -TestMode:$TestMode
} catch {
    if($TestMode){throw}
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message,'Dex private preview')
    exit 1
}
