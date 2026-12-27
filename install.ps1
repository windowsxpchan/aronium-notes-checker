# Installs or updates Sold Devices for the current Windows user, and starts it with Windows.
# Needs no admin rights, except to remove the old Aronium plugin if it is there.
# -Uninstall removes the app but keeps its settings, log and backups.
param([switch]$Uninstall, [string]$AroniumFolder = "$env:ProgramFiles\Aronium")
$ErrorActionPreference = "Stop"
$dest = Join-Path ([Environment]::GetFolderPath("LocalApplicationData")) "Programs\Sold Devices"
$exe  = "$dest\SoldDeviceMarker.exe"
$startup = Join-Path ([Environment]::GetFolderPath("Startup")) "Sold Devices.lnk"
$menu    = Join-Path ([Environment]::GetFolderPath("Programs")) "Sold Devices.lnk"

if (-not $Uninstall) {
  $new = Join-Path $PSScriptRoot "bin\SoldDeviceMarker.exe"
  if (-not (Test-Path -LiteralPath $new)) { throw "Run build.ps1 first." }
  foreach ($f in "System.Data.SQLite.dll", "x64\SQLite.Interop.dll") {
    if (-not (Test-Path -LiteralPath "$AroniumFolder\$f")) { throw "Aronium was not found in $AroniumFolder. Add -AroniumFolder `"<its folder>`"." }
  }
}

# Ask a running copy to finish what it is doing and close.
if (Test-Path -LiteralPath $exe) {
  Start-Process -FilePath $exe -ArgumentList "--exit" -Wait
  $wait = [Diagnostics.Stopwatch]::StartNew()
  while (Get-Process SoldDeviceMarker -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq $exe }) {
    if ($wait.Elapsed.TotalSeconds -gt 20) { throw "Sold Devices is still running. Right-click its icon by the clock, choose Exit, then run this again." }
    Start-Sleep -Milliseconds 300
  }
}

if ($Uninstall) {
  foreach ($p in $startup, $menu, $dest) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
  "Uninstalled. Settings, log and backups are kept in $env:LOCALAPPDATA\Aronium\SoldDeviceMarker."
  return
}

New-Item -ItemType Directory -Force "$dest\x64", "$dest\x86" | Out-Null
Copy-Item -LiteralPath $new $dest -Force
Unblock-File -LiteralPath $exe # Windows warns about programs marked as downloaded
# Aronium's own database library, copied so that Aronium can still be updated while this runs.
foreach ($f in "System.Data.SQLite.dll", "x64\SQLite.Interop.dll", "x86\SQLite.Interop.dll") {
  if (Test-Path -LiteralPath "$AroniumFolder\$f") { Copy-Item -LiteralPath "$AroniumFolder\$f" "$dest\$f" -Force }
}
"AroniumFolder=$AroniumFolder" | Out-File "$dest\settings.txt" -Encoding utf8

$shell = New-Object -ComObject WScript.Shell
foreach ($s in @($startup, "--background"), @($menu, "")) {
  $link = $shell.CreateShortcut($s[0])
  $link.TargetPath = $exe; $link.Arguments = $s[1]; $link.WorkingDirectory = $dest
  $link.Description = "Highlights devices sold in Aronium in your spreadsheet"
  $link.Save()
}

# Version 1 was a plugin, which Aronium blocks.
$old = "$AroniumFolder\Modules\SoldDeviceMarker"
if (Test-Path -LiteralPath $old) {
  try { Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList "-NoProfile -Command `"Remove-Item -LiteralPath '$old' -Recurse -Force`"" } catch { }
  if (Test-Path -LiteralPath $old) { Write-Warning "The old plugin is still in $old. Close Aronium and delete that folder." }
}

# Through Explorer, so it runs as a normal program even if this window is an admin one.
Start-Process -FilePath explorer.exe -ArgumentList "`"$exe`""
"Installed. Choose your spreadsheet in the Sold Devices window."
