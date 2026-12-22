param([switch]$Rollback,[string]$InstallRoot,[switch]$ChooseLocation,[switch]$TestMode)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$root = Join-Path $env:LOCALAPPDATA 'ArabicGamesLauncher'
$versions = Join-Path $root 'versions'
$currentFile = Join-Path $root 'current.json'
$previousFile = Join-Path $root 'previous.json'
function Close-Translator {
    $apps = @(Get-Process -Name GameTranslator -ErrorAction SilentlyContinue | Where-Object {
        ($_.MainWindowTitle -like '*مترجم الألعاب بالعربية*' -or $_.MainWindowTitle -like '*Dex — Xbox / PS5*' -or $_.MainWindowTitle -like '*Dex Translator*') -or ($_.Path -and $_.Path.StartsWith($versions,[StringComparison]::OrdinalIgnoreCase))
    })
    foreach ($app in $apps) {
        [void]$app.CloseMainWindow()
        if (-not $app.WaitForExit(8000)) { throw 'أغلق نافذة المترجم ثم أعد تشغيل التثبيت. لن يتم إغلاق المتصفح أو أي برنامج آخر.' }
    }
}
function Write-Shortcut([string]$exe) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Launch-Current.ps1') -Destination (Join-Path $root 'Launch-Current.ps1') -Force
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Dex.lnk'))
    $shortcut.TargetPath = Join-Path ([Environment]::GetFolderPath('System')) 'WindowsPowerShell/v1.0/powershell.exe'
    $shortcut.Arguments = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "'+(Join-Path $root 'Launch-Current.ps1')+'"'
    $shortcut.WorkingDirectory = Split-Path $exe
    $shortcut.IconLocation = $exe
    $shortcut.Save()
}
function Write-Current($record) {
    $temporary = "$currentFile.tmp"
    $record | ConvertTo-Json | Set-Content -LiteralPath $temporary -Encoding UTF8
    Move-Item -LiteralPath $temporary -Destination $currentFile -Force
}
try {
    [void](New-Item -ItemType Directory -Path $versions -Force)
    if ($Rollback) {
        Close-Translator
        if (-not (Test-Path -LiteralPath $previousFile)) { throw 'لا توجد نسخة سابقة مثبتة بهذه الأداة للرجوع إليها.' }
        $previous = Get-Content -LiteralPath $previousFile -Raw | ConvertFrom-Json
        $oldPath = [IO.Path]::GetFullPath([string]$previous.path)
        if (-not $oldPath.StartsWith(([IO.Path]::GetFullPath($(if($previous.root){Join-Path ([string]$previous.root) 'versions'}else{$versions}))+[IO.Path]::DirectorySeparatorChar),[StringComparison]::OrdinalIgnoreCase)) { throw 'مسار النسخة السابقة غير صالح.' }
        $exe = Join-Path $oldPath 'GameTranslator.exe'
        if (-not (Test-Path -LiteralPath $exe)) { throw 'ملفات النسخة السابقة غير موجودة.' }
        Write-Shortcut $exe
        Write-Current $previous
        Start-Process -FilePath $exe -WorkingDirectory $oldPath
        exit 0
    }
    $source = Join-Path $PSScriptRoot 'ArabicGames-Windows'
    if (-not (Test-Path -LiteralPath (Join-Path $source 'GameTranslator.exe'))) { throw 'فك ضغط الحزمة كاملة أولًا. لا تشغّل المثبت من داخل ZIP.' }
    $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
    if ([string]$manifest.version -notmatch '^\d+\.\d+\.\d+$') { throw 'رقم الإصدار غير صالح.' }
    $old=if(Test-Path -LiteralPath $currentFile){Get-Content -LiteralPath $currentFile -Raw|ConvertFrom-Json}else{$null}
    if($old -and $old.version -match '^\d+\.\d+\.\d+$' -and [version]$old.version -gt [version]$manifest.version){throw 'A newer version is installed. Open Dex Translator from the desktop shortcut; an old installer cannot replace it.'}
    if(-not $InstallRoot){$InstallRoot=if($old -and $old.root){[string]$old.root}else{$root}}
    if($ChooseLocation -and -not $TestMode){
        $picker=New-Object System.Windows.Forms.FolderBrowserDialog
        $picker.Description='اختر مكان ملفات البرنامج. يمكنك اختيار مجلد على D إذا C ممتلئ؛ الإعدادات والمفاتيح تبقى محفوظة.'
        $picker.SelectedPath=$InstallRoot
        if($picker.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK){return}
        $InstallRoot=$picker.SelectedPath
    }
    $InstallRoot=[IO.Path]::GetFullPath($InstallRoot)
    if($InstallRoot -eq [IO.Path]::GetPathRoot($InstallRoot)){$InstallRoot=Join-Path $InstallRoot 'ArabicGames'}else{$InstallRoot=$InstallRoot.TrimEnd([IO.Path]::DirectorySeparatorChar)}
    if($InstallRoot.StartsWith(([IO.Path]::GetFullPath($source)+[IO.Path]::DirectorySeparatorChar),[StringComparison]::OrdinalIgnoreCase)-or $InstallRoot -eq [IO.Path]::GetFullPath($source)){throw 'Choose an install folder outside the extracted package.'}
    $versions=Join-Path $InstallRoot 'versions';[void](New-Item -ItemType Directory -Path $versions -Force)
    if(-not $TestMode){$needed=32MB;foreach($item in Get-ChildItem -LiteralPath $source -File -Recurse){$needed+=$item.Length};$drive=New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($InstallRoot));if($drive.AvailableFreeSpace -lt $needed){throw 'Not enough free space on the selected drive. Run Install.cmd and choose another drive such as D.'}}
    Write-Host 'Checking package integrity...'
    $base = [IO.Path]::GetFullPath($source)+[IO.Path]::DirectorySeparatorChar
    foreach ($entry in $manifest.files) {
        $file = [IO.Path]::GetFullPath((Join-Path $source ([string]$entry.path)))
        if (-not $file.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) { throw 'مسار داخل الحزمة غير صالح.' }
        if (-not (Test-Path -LiteralPath $file)) { throw ('ملف ناقص: '+$entry.path) }
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.sha256) { throw ('فشل تحقق الملف: '+$entry.path+'. أعد فك ضغط الحزمة.') }
    }
    $target = Join-Path $versions ([string]$manifest.version)
    if (Test-Path -LiteralPath $target) { $target += '-'+[Guid]::NewGuid().ToString('N').Substring(0,8) }
    Close-Translator
    Write-Host 'Installing a new version; previous app folders are kept...'
    [void](New-Item -ItemType Directory -Path $target)
    Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $target -Recurse -Force
    foreach($entry in $manifest.files){if((Get-FileHash -LiteralPath (Join-Path $target ([string]$entry.path)) -Algorithm SHA256).Hash -ne $entry.sha256){throw 'Installed file checksum mismatch; current version was not changed.'}}
    $exe = Join-Path $target 'GameTranslator.exe'
    Write-Shortcut $exe
    if (Test-Path -LiteralPath $currentFile) { Copy-Item -LiteralPath $currentFile -Destination $previousFile -Force }
    Write-Current @{ version=[string]$manifest.version; path=$target; root=$InstallRoot }
    [void][System.Windows.Forms.MessageBox]::Show('اكتمل التثبيت. افتح المترجم من اختصار Dex على سطح المكتب. الإعدادات والمفاتيح والنماذج المحفوظة لم تُحذف.','Dex للترجمة')
    Start-Process -FilePath $exe -WorkingDirectory $target
} catch {
    [void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message,'لم يكتمل التثبيت')
    exit 1
}
