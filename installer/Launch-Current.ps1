# Opens the registered current version; no model, key or settings changes.
$ErrorActionPreference='Stop'
try {
 $record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'current.json') -Raw|ConvertFrom-Json
 $app=Join-Path ([string]$record.path) 'GameTranslator.exe'
 if(-not(Test-Path -LiteralPath $app)){throw 'Current app is missing. Run the full installer again.'}
 Start-Process -FilePath $app -WorkingDirectory ([string]$record.path)
}catch{Add-Type -AssemblyName System.Windows.Forms;[void][System.Windows.Forms.MessageBox]::Show($_.Exception.Message,'Dex Translator')}
