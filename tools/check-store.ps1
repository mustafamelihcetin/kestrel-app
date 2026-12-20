# Checks a built installer against what the Microsoft Store looks at for EXE apps, before anything is submitted.
# Usage: tools\check-store.ps1 [-Url https://github.com/.../Kestrel-Setup-x.y.z.exe]. Exit code 0 = ready, 1 = do not submit.
param([string]$Url = "")
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$setup = "$root\artifacts\Kestrel-Setup-$version.exe"
$script:bad = 0
function Test-Rule([bool]$ok, [string]$what, [string]$fix) {
    if ($ok) { Write-Host "  OK    $what" -ForegroundColor Green } else { $script:bad++; Write-Host "  STOP  $what`n        $fix" -ForegroundColor Red }
}
Write-Host "Kestrel $version"
Test-Rule (Test-Path $setup) "Installer is built" "Run tools\build-setup.ps1"
if (Test-Path $setup) {
    Test-Rule ((Get-AuthenticodeSignature $setup).Status -eq "Valid") "10.2.9: installer signed by a trusted authority" "The Store does not sign EXE apps. Sign it, then submit."
    $info = (Get-Item $setup).VersionInfo
    Test-Rule ($info.CompanyName.Trim() -eq "Malthen" -and $info.ProductName.Trim() -eq "Kestrel") "Installer names its product and publisher" "Set AppName and AppPublisher in installer\Kestrel.iss"
}
$files = @(Get-ChildItem "$root\artifacts\publish" -Recurse -Include *.exe, *.dll -ErrorAction SilentlyContinue)
$unsigned = @($files | Where-Object { (Get-AuthenticodeSignature $_.FullName).Status -ne "Valid" })
Test-Rule ($files.Count -gt 0 -and $unsigned.Count -eq 0) "10.2.9: every program file inside is signed ($($files.Count - $unsigned.Count) of $($files.Count))" "Unsigned: $($unsigned.Name -join ', ')"
$iss = Get-Content "$root\installer\Kestrel.iss" -Raw
Test-Rule ($iss -match "StoreInstall") "Silent install (/STORE) opens no window" "installer\Kestrel.iss lost its StoreInstall check"
Test-Rule ($iss -match "UninstallRun") "10.2.7: uninstall puts back what Kestrel set up" "installer\Kestrel.iss lost its UninstallRun section"
Test-Rule ((Get-Content "$root\src\Kestrel.Core\Care\Prefs.cs" -Raw) -match 'crashreports"\) == "on"') "10.5.2: error reports only after the user agrees" "Prefs.CrashReports must be off by default"
Test-Rule ((Get-Content "$root\src\Kestrel.Core\Care\AdminTask.cs" -Raw) -match '!IsOn \|\| UserTurnedOff') "Installer never switches off Windows' admin question" "AdminTask.EnableFromInstaller must only refresh"
if ($Url) {
    Test-Rule ($Url.StartsWith("https://") -and $Url.Contains($version)) "Download address is https and names the version" "Use the release asset of v$version, never 'latest'"
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("kestrel-store-" + [guid]::NewGuid().ToString("N") + ".exe")
    try {
        Invoke-WebRequest $Url -OutFile $tmp -UseBasicParsing
        Test-Rule ((Get-AuthenticodeSignature $tmp).Status -eq "Valid") "The file at that address is signed" "The published file differs from a signed build"
    } catch { Test-Rule $false "Download address works" $_.Exception.Message } finally { Remove-Item $tmp -ErrorAction SilentlyContinue }
} else { Write-Host "  --    Download address not checked (pass -Url)" -ForegroundColor Yellow }
if ($script:bad) { Write-Host "`nDO NOT SUBMIT: $script:bad to fix." -ForegroundColor Red; exit 1 }
Write-Host "`nReady to submit." -ForegroundColor Green
