param(
    [Parameter(Mandatory)][string]$StateRoot,
    [Parameter(Mandatory)][string]$ExpectedCurrent,
    [int]$AppPid,
    [switch]$TestMode
)
$ErrorActionPreference = 'Stop'
$currentFile = Join-Path $StateRoot 'current.json'
$previousFile = Join-Path $StateRoot 'previous.json'
$temporary = $currentFile + '.rollback-' + [Guid]::NewGuid().ToString('N')
function Read-Version([string]$File) {
    $record = Get-Content -LiteralPath $File -Raw | ConvertFrom-Json
    if ([string]$record.version -notmatch '^\d+\.\d+\.\d+$' -or -not [IO.Path]::IsPathRooted([string]$record.path)) {
        throw 'Invalid registered version.'
    }
    $installRoot = if ($record.root) { [string]$record.root } else { $StateRoot }
    if (-not [IO.Path]::IsPathRooted($installRoot)) { throw 'Invalid install root.' }
    $versions = [IO.Path]::GetFullPath((Join-Path $installRoot 'versions'))
    $directory = [IO.Path]::GetFullPath([string]$record.path).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if (-not [string]::Equals([IO.Path]::GetDirectoryName($directory), $versions, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Version is outside the registered install folder.'
    }
    $exe = Join-Path $directory 'GameTranslator.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'The saved app is missing.' }
    foreach ($path in @($versions, $directory, $exe)) {
        if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Unexpected redirected install path.'
        }
    }
    [pscustomobject]@{ Version = [version]$record.version; Directory = $directory; Exe = $exe }
}
try {
    if (-not $TestMode -and $AppPid -gt 0) {
        Wait-Process -Id $AppPid -Timeout 15 -ErrorAction SilentlyContinue
        if (Get-Process -Id $AppPid -ErrorAction SilentlyContinue) { throw 'Dex is still running.' }
    }
    $current = Read-Version $currentFile
    $previous = Read-Version $previousFile
    $expected = [IO.Path]::GetFullPath($ExpectedCurrent).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if (-not [string]::Equals($current.Directory, $expected, [StringComparison]::OrdinalIgnoreCase) -or
        $previous.Version -ge $current.Version) { throw 'No older installed version is available for this app.' }
    Copy-Item -LiteralPath $previousFile -Destination $temporary
    [IO.File]::Replace($temporary, $currentFile, [NullString]::Value)
    if ($TestMode) { return }
    try { Start-Process -FilePath $previous.Exe -WorkingDirectory $previous.Directory -ErrorAction Stop }
    catch {
        $currentRecord = @{ version = $current.Version.ToString(); path = $current.Directory; root = (Split-Path (Split-Path $current.Directory -Parent) -Parent) }
        $currentRecord | ConvertTo-Json | Set-Content -LiteralPath $temporary -Encoding UTF8
        [IO.File]::Replace($temporary, $currentFile, [NullString]::Value)
        throw
    }
} catch {
    if ($TestMode) { throw }
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'Dex')
    exit 1
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
}
