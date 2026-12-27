# Installs or updates the plugin in Aronium. Asks for admin rights.
# The spreadsheet and user colours are chosen in Aronium: Settings > Sold devices.
param([switch]$Elevated)
$ErrorActionPreference = "Stop"
$dest = "C:\Program Files\Aronium\Modules\SoldDeviceMarker"
$dll  = Join-Path $PSScriptRoot "bin\SoldDeviceMarker.dll"

try {
  if (-not (Test-Path -LiteralPath $dll)) { throw "Run build.ps1 first." }
  if (Get-Process Aronium.Pos -ErrorAction SilentlyContinue) { throw "Close Aronium, then run this again." }

  if (-not $Elevated) {
    $a = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Elevated"
    $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $a -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Installation failed." }
    "Installed. Start Aronium and choose your spreadsheet in Settings > Sold devices."
    return
  }

  New-Item -ItemType Directory -Force $dest | Out-Null
  Copy-Item -LiteralPath $dll $dest -Force
  Unblock-File -LiteralPath "$dest\SoldDeviceMarker.dll" # .NET refuses DLLs marked as downloaded
} catch {
  if (-not $Elevated) { throw }
  Write-Host $_ -ForegroundColor Red
  Start-Sleep 8
  exit 1
}
