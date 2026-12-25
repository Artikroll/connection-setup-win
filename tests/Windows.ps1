$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Disposable hosted runner required' }
if (Test-Path "$env:ProgramFiles\FlyFrogLLC\Happ\Happ.exe") { throw 'Not a clean runner' }
$artifact=Join-Path $env:RUNNER_TEMP 'setup-Happ.x64.exe'
$pin=(Select-String 'const string Sha256 = "([a-f0-9]{64})"' src\SetupCore.cs).Matches[0].Groups[1].Value
$download='https://github.com/Happ-proxy/happ-desktop/releases/download/4.8.17/setup-Happ.x64.exe'
curl.exe --fail --location --silent --show-error --retry 2 -o $artifact $download
if ($LASTEXITCODE -ne 0 -or (Get-FileHash $artifact).Hash -ne $pin) { throw 'Installer mismatch' }
$disposable = '/SILENT /NORESTART /RESTARTEXITCODE=3010 /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /TASKS=desktopicon,resetsettings'
function Invoke-VerifiedSetup {
    $result=Start-Process $artifact -ArgumentList $disposable -PassThru -Wait
    if ($result.ExitCode -ne 0) { throw "Install exit $($result.ExitCode)" }
    $item=Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{3e689cea-b2c3-401f-b42e-0fb22a105679}_is1'
    if ($item.DisplayName -notlike 'Happ*') { throw 'Registration mismatch' }
    $exe="$env:ProgramFiles\FlyFrogLLC\Happ\Happ.exe"
    if (!(Test-Path $exe)) { throw 'Client missing' }
    $un=$item.UninstallString.Trim('"')
    if ($un -notmatch '\\unins\d{3}\.exe$' -or (Split-Path $exe) -ne (Split-Path $un) -or !(Test-Path ([IO.Path]::ChangeExtension($un,'dat')))) { throw 'Unexpected uninstaller' }
    Write-Host "Verified installation, app version $((Get-Item $exe).VersionInfo.ProductVersion)."
    return $un
}
$uninstall=Invoke-VerifiedSetup
$p=Start-Process $uninstall -ArgumentList '/SILENT /NORESTART' -PassThru -Wait
if ($p.ExitCode -ne 0 -or (Test-Path "$env:ProgramFiles\FlyFrogLLC\Happ\Happ.exe")) { throw 'Uninstall failed' }
Write-Host 'Verified uninstall.'
$null=Invoke-VerifiedSetup
Write-Host 'Verified reinstall. No subscription or server connection used.'
