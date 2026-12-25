param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$flags = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/r:System.Runtime.Serialization.dll')
foreach ($lib in 'UIAutomationClient','UIAutomationTypes','WindowsBase') { $flags += "/r:$framework\WPF\$lib.dll" }
$src = (Get-ChildItem src\*.cs).FullName
& $csc @flags /target:winexe /win32icon:src\setup.ico /win32manifest:src\app.manifest /out:Connect-NL.exe @src
if ($LASTEXITCODE -ne 0) { throw 'Application build failed' }
if ($Test) {
  & $csc @flags /target:exe /main:Checks /out:Checks.exe @src tests\Checks.cs
  if ($LASTEXITCODE -ne 0) { throw 'Tests did not compile' }
  & .\Checks.exe
  if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}
