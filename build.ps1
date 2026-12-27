# Builds the app and its installer, bin\RowlightSetup.exe, with the compiler that ships with Windows.
# -Test also builds and runs the tests, using temporary files only. Add
# -TestFolder \\server\share\folder to run them on a server as well.
param([switch]$Test, [string]$TestFolder, [string]$AroniumFolder = "$env:ProgramFiles\Aronium")
$ErrorActionPreference = "Stop"
$fw  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot "src"
$out = Join-Path $PSScriptRoot "bin"
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @("/r:$AroniumFolder\System.Data.SQLite.dll", "/r:System.Xml.dll", "/r:System.Xml.Linq.dll", "/r:System.Data.dll",
  "/r:System.Transactions.dll", "/r:System.Web.Extensions.dll", "/r:System.IO.Compression.dll", "/r:System.IO.Compression.FileSystem.dll",
  "/r:$fw\WPF\PresentationFramework.dll", "/r:$fw\WPF\PresentationCore.dll", "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\System.Xaml.dll")

& "$fw\csc.exe" /nologo /target:winexe /optimize "/win32icon:$src\app.ico" "/out:$out\Rowlight.exe" $refs `
  "/r:System.Drawing.dll" "/r:System.Windows.Forms.dll" (Get-ChildItem $src -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

# The installer carries the app inside it.
& "$fw\csc.exe" /nologo /target:winexe /optimize "/win32icon:$src\app.ico" "/out:$out\RowlightSetup.exe" "/resource:$out\Rowlight.exe,app" $refs `
  "/r:System.Windows.Forms.dll" "/r:Microsoft.CSharp.dll" "$src\Version.cs" "$src\Theme.cs" (Get-ChildItem (Join-Path $PSScriptRoot "setup") -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE -ne 0) { throw "Installer build failed" }
"Built $out\RowlightSetup.exe"

if ($Test) {
  $t = Join-Path $out "tests"
  New-Item -ItemType Directory -Force $t | Out-Null
  Copy-Item "$out\Rowlight.exe" $t -Force
  & "$fw\csc.exe" /nologo /target:exe "/out:$t\Tests.exe" "/r:$t\Rowlight.exe" $refs "/r:Microsoft.CSharp.dll" (Join-Path $PSScriptRoot "setup\Installer.cs") (Join-Path $PSScriptRoot "tests\Tests.cs")
  if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
  & "$t\Tests.exe"
  if ($LASTEXITCODE -ne 0) { throw "Tests failed" }
  if ($TestFolder) {
    "--- in $TestFolder"
    & "$t\Tests.exe" $TestFolder
    if ($LASTEXITCODE -ne 0) { throw "Tests failed in $TestFolder" }
  }
}
