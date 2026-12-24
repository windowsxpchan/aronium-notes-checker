# Builds bin\SoldDeviceMarker.dll with the compiler that ships with Windows.
# -Test also builds and runs the tests, using temporary files only. Add
# -TestFolder \\server\share\folder to run them on a server as well.
param([switch]$Test, [string]$TestFolder)
$ErrorActionPreference = "Stop"
$fw  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$ar  = "C:\Program Files\Aronium"
$out = Join-Path $PSScriptRoot "bin"
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @("/r:$ar\Aronium.Modularity.dll", "/r:$ar\System.Data.SQLite.dll",
  "/r:System.Xml.dll", "/r:System.Xml.Linq.dll", "/r:System.Data.dll", "/r:System.Transactions.dll",
  "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll")

& "$fw\csc.exe" /nologo /target:library /optimize "/out:$out\SoldDeviceMarker.dll" $refs `
  "/r:$ar\Aronium.Pos.Core.dll" "/r:$ar\Aronium.Pos.Common.dll" "/r:$ar\Aronium.Common.dll" "/r:$ar\Aronium.Sdk.dll" `
  "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" `
  (Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out\SoldDeviceMarker.dll"

if ($Test) {
  $t = Join-Path $PSScriptRoot "tests\bin"
  New-Item -ItemType Directory -Force $t | Out-Null
  Copy-Item "$out\SoldDeviceMarker.dll" $t -Force
  & "$fw\csc.exe" /nologo /target:exe "/out:$t\Tests.exe" "/r:$t\SoldDeviceMarker.dll" $refs "/r:$ar\Aronium.Sdk.dll" `
    "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\System.Xaml.dll" (Join-Path $PSScriptRoot "tests\Tests.cs")
  if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
  & "$t\Tests.exe"
  if ($LASTEXITCODE -ne 0) { throw "Tests failed" }
  if ($TestFolder) {
    "--- in $TestFolder"
    & "$t\Tests.exe" $TestFolder
    if ($LASTEXITCODE -ne 0) { throw "Tests failed in $TestFolder" }
  }
}
