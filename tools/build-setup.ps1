# Publishes self-contained Kestrel (no .NET install needed, ReadyToRun for fast start) and builds the installer.
# -Dev builds "Kestrel Dev" instead: a separate app next to the released one. Output: artifacts\dev\Kestrel-Dev-Setup.exe
# Output: artifacts\Kestrel-Setup-<version>.exe and artifacts\publish\Kestrel.exe
param([string]$Version = "", [string]$Iscc = "", [switch]$Dev)
$ErrorActionPreference = "Stop"
# One version for everything: Directory.Build.props, unless one is passed.
if (-not $Version) { $Version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$root = Resolve-Path "$PSScriptRoot\.."
$pub = Join-Path $root $(if ($Dev) { "artifacts\dev\publish" } else { "artifacts\publish" })
if (Test-Path $pub) { Remove-Item -Recurse -Force $pub }
dotnet publish "$root\src\Kestrel\Kestrel.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=en%3Btr -p:Version=$Version "-p:Dev=$(([string]$Dev).ToLower())" -o $pub
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
# The Microsoft Store wants every program file inside the installer signed, not just the installer: sign whatever has no signature yet.
$unsigned = @(Get-ChildItem $pub -Recurse -Include *.exe, *.dll | Where-Object { (Get-AuthenticodeSignature $_.FullName).Status -eq "NotSigned" } | ForEach-Object FullName)
if ($unsigned) { & "$PSScriptRoot\sign.ps1" -Files $unsigned }
if (-not $Iscc) {
    $Iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc) { throw "Inno Setup 6 not found (winget install JRSoftware.InnoSetup)" }
[string[]]$devArg = if ($Dev) { "/DDev" } else { @() }
# The uninstaller is a program file too: Inno Setup signs it with the same script when a certificate is configured.
[string[]]$signArg = if ($env:KESTREL_SIGN_PFX) { "/DSign", "/Skestrel=powershell.exe -NoProfile -ExecutionPolicy Bypass -File `$q$PSScriptRoot\sign.ps1`$q -Files `$f" } else { @() }
& $Iscc @devArg @signArg "/DAppVersion=$Version" "/DSourceDir=$pub" "$root\installer\Kestrel.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
& "$PSScriptRoot\sign.ps1" -Files $(if ($Dev) { "$root\artifacts\dev\Kestrel-Dev-Setup.exe" } else { "$root\artifacts\Kestrel-Setup-$Version.exe" })
Get-ChildItem $(if ($Dev) { "$root\artifacts\dev\Kestrel-Dev-Setup.exe" } else { "$root\artifacts\Kestrel-Setup-$Version.exe" })
