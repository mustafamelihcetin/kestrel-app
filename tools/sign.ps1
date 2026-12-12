# Signs files with the code-signing certificate, when one is configured; otherwise does nothing.
# Configure with KESTREL_SIGN_PFX (path to .pfx) and KESTREL_SIGN_PASSWORD.
param([Parameter(Mandatory)][string[]]$Files)
$ErrorActionPreference = "Stop"
$pfx = $env:KESTREL_SIGN_PFX
if (-not $pfx -or -not (Test-Path $pfx)) { Write-Host "Signing skipped (no certificate configured)"; return }
$cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new((Resolve-Path $pfx).Path, $env:KESTREL_SIGN_PASSWORD)
foreach ($f in $Files) {
    $r = Set-AuthenticodeSignature -FilePath $f -Certificate $cert -HashAlgorithm SHA256 -TimestampServer "http://timestamp.digicert.com"
    if (-not $r.SignerCertificate) { throw "signing failed: $f ($($r.StatusMessage))" }
    Write-Host "Signed $f"
}
