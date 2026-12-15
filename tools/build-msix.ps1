# Builds the Microsoft Store package (MSIX) for upload to Partner Center. The Store signs it.
# Needs makeappx.exe: Windows SDK, or the Microsoft.Windows.SDK.BuildTools NuGet package (pass -MakeAppx).
# Output: artifacts\Kestrel-<version>.msix
param([string]$Version = "", [string]$MakeAppx = "")
$ErrorActionPreference = "Stop"
# One version for everything: Directory.Build.props, unless one is passed.
if (-not $Version) { $Version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$root = Resolve-Path "$PSScriptRoot\.."
$stage = Join-Path $root "artifacts\msix"
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
dotnet publish "$root\src\Kestrel\Kestrel.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=en%3Btr -p:Version=$Version -o $stage
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

# Tile and logo images from the app icon.
New-Item -ItemType Directory -Force "$stage\Assets" | Out-Null
Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Image]::FromFile("$root\src\Kestrel\Assets\kestrel.png")
foreach ($a in @(@("StoreLogo", 50, 50), @("Square44x44Logo", 44, 44), @("Square150x150Logo", 150, 150), @("Wide310x150Logo", 310, 150))) {
    $bmp = New-Object System.Drawing.Bitmap $a[1], $a[2]
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = "HighQualityBicubic"
    $s = [Math]::Min($a[1], $a[2]) * 0.8; $g.DrawImage($src, ($a[1] - $s) / 2, ($a[2] - $s) / 2, $s, $s); $g.Dispose()
    $bmp.Save("$stage\Assets\$($a[0]).png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
$src.Dispose()

(Get-Content "$root\store\AppxManifest.xml" -Raw).Replace('$VERSION$', "$Version.0") | Set-Content "$stage\AppxManifest.xml" -Encoding utf8

if (-not $MakeAppx) {
    $MakeAppx = @(Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe", "$env:USERPROFILE\tools-sdk\bt\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1).FullName
}
if (-not $MakeAppx) { throw "makeappx.exe not found" }
$out = Join-Path $root "artifacts\Kestrel-$Version.msix"
& $MakeAppx pack /o /d $stage /p $out
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }
Get-ChildItem $out
