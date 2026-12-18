# SPDX-License-Identifier: AGPL-3.0-only
param([string]$LocalData=$env:LOCALAPPDATA,[switch]$TestMode)
$ErrorActionPreference='Stop'
$work=$null
try {
    if(-not $LocalData -or -not [IO.Path]::IsPathRooted($LocalData)){throw 'No Windows local data folder.'}
    $launcher=Join-Path $LocalData 'ArabicGamesLauncher'
    $registry=Join-Path $launcher 'current.json'
    if(-not (Test-Path -LiteralPath $registry -PathType Leaf)){throw 'No registered Dex installation was found. No files were changed.'}
    $current=Get-Content -LiteralPath $registry -Raw|ConvertFrom-Json
    $base=[IO.Path]::GetFullPath([string]$current.path)
    $root=if($current.root){[string]$current.root}else{$launcher}
    $versions=[IO.Path]::GetFullPath((Join-Path $root 'versions'))
    if(-not [string]::Equals([IO.Path]::GetDirectoryName($base),$versions,[StringComparison]::OrdinalIgnoreCase) -or -not(Test-Path -LiteralPath (Join-Path $base 'GameTranslator.exe') -PathType Leaf)){throw 'The registered Dex installation location is not valid.'}
    foreach($folder in @($versions,$base)){if((Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected installation folder is not supported.'}}
    $manifest=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'review.json') -Raw|ConvertFrom-Json
    $allowed=@('GameTranslator.exe','GameTranslator.dll','GameTranslator.Core.dll','GameTranslator.Shell.dll','GameTranslator.Translation.dll','GameTranslator.RemotePlay.dll','GameTranslator.TvInstall.dll','GameTranslator.deps.json','GameTranslator.runtimeconfig.json')
    if($manifest.version -ne '0.5.43' -or @($manifest.files).Count -ne $allowed.Count){throw 'Invalid review manifest.'}
    $old=(Get-Content -LiteralPath (Join-Path $base 'GameTranslator.runtimeconfig.json') -Raw|ConvertFrom-Json).runtimeOptions.includedFrameworks
    $new=(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'files/GameTranslator.runtimeconfig.json') -Raw|ConvertFrom-Json).runtimeOptions.includedFrameworks
    if(-not $old -or -not $new -or (Compare-Object -ReferenceObject @($old | ForEach-Object {"$($_.name)/$($_.version)"}|Sort-Object) -DifferenceObject @($new|ForEach-Object {"$($_.name)/$($_.version)"}|Sort-Object))){throw 'The existing Dex runtime differs from this review. No files were changed.'}
    $seen=@{}
    foreach($entry in $manifest.files){
        $name=[string]$entry.path
        if($name -notin $allowed -or $seen.ContainsKey($name)){throw 'Unexpected file in review manifest.'}
        $seen[$name]=$true
        $file=Join-Path (Join-Path $PSScriptRoot 'files') $name
        if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.sha256){throw 'Checksum mismatch. Extract the ZIP again.'}
    }
    $work=Join-Path ([IO.Path]::GetTempPath()) ('Dex-Design-Review-'+[Guid]::NewGuid().ToString('N'))
    [void](New-Item -ItemType Directory -Path $work)
    # Runtime files only. Do not read or copy the profile, stored credentials, or the TV packages.
    Get-ChildItem -LiteralPath $base -File -Filter '*.dll' | ForEach-Object {
        if(-not($_.Attributes -band [IO.FileAttributes]::ReparsePoint)){ Copy-Item -LiteralPath $_.FullName -Destination $work }
    }
    foreach($name in $allowed){Copy-Item -LiteralPath (Join-Path (Join-Path $PSScriptRoot 'files') $name) -Destination $work -Force}
    if($TestMode){Write-Output $work;return}
    $output=Join-Path $PSScriptRoot ('Windows-Review-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $output)
    Write-Host 'Rendering Windows UI review. Your current Dex installation will not be changed.'
    $proc=Start-Process -FilePath (Join-Path $work 'GameTranslator.exe') -WorkingDirectory $work -ArgumentList @('--render-dex-review',('"{0}"' -f $output)) -Wait -PassThru
    Start-Process explorer.exe -ArgumentList @(('"{0}"' -f $output))
    if($proc.ExitCode -ne 0 -or -not(Test-Path -LiteralPath (Join-Path $output '01-quick.png'))){
        $details=Join-Path $output 'errors.txt'
        if(Test-Path -LiteralPath $details){Get-Content -LiteralPath $details -TotalCount 3 | Write-Host}
        throw "One or more review screens could not be generated. Successful images remain in: $output"
    }
} catch {
    if($TestMode){throw}
    Write-Error $_
    exit 1
} finally {
    if($work -and -not $TestMode -and (Test-Path -LiteralPath $work)){Remove-Item -LiteralPath $work -Recurse -Force}
}
