# Publishes self-contained Kestrel (no .NET install needed, ReadyToRun for fast start) and builds the installer.
# Output: artifacts\Kestrel-Setup-<version>.exe and artifacts\publish\Kestrel.exe
param([string]$Version = "", [string]$Iscc = "")
$ErrorActionPreference = "Stop"
# One version for everything: Directory.Build.props, unless one is passed.
if (-not $Version) { $Version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$root = Resolve-Path "$PSScriptRoot\.."
$pub = Join-Path $root "artifacts\publish"
if (Test-Path $pub) { Remove-Item -Recurse -Force $pub }
dotnet publish "$root\src\Kestrel\Kestrel.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=en%3Btr -p:Version=$Version -o $pub
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
& "$PSScriptRoot\sign.ps1" -Files "$pub\Kestrel.exe", "$pub\Kestrel.Core.dll"
if (-not $Iscc) {
    $Iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc) { throw "Inno Setup 6 not found (winget install JRSoftware.InnoSetup)" }
& $Iscc "/DAppVersion=$Version" "/DSourceDir=$pub" "$root\installer\Kestrel.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
& "$PSScriptRoot\sign.ps1" -Files "$root\artifacts\Kestrel-Setup-$Version.exe"
Get-ChildItem "$root\artifacts\Kestrel-Setup-$Version.exe"
