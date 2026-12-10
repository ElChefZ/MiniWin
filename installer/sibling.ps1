# Downloads the latest official installer of another app by the same author (GitHub Releases).
# Usage: sibling.ps1 -Repo owner/repo -Prefix Name-Setup -Dest C:\...\file.exe     Exit code: 0 = ok
# Only accepts links from the repository itself (HTTPS) and requires the SHA-256 reported by GitHub (no SHA-256 = no download).
param([Parameter(Mandatory)][string]$Repo, [Parameter(Mandatory)][string]$Prefix, [Parameter(Mandatory)][string]$Dest)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  $ua = @{ 'User-Agent' = 'Setup-' + $Prefix }
  $rel = Invoke-RestMethod -UseBasicParsing -Headers $ua -TimeoutSec 30 -Uri "https://api.github.com/repos/$Repo/releases/latest"
  $rx = '^' + [regex]::Escape($Prefix) + '(-v?[0-9][0-9.]*)?\.exe$'
  $asset = $rel.assets | Where-Object { $_.name -match $rx } | Select-Object -First 1
  if (-not $asset) { exit 2 }
  $url = [string]$asset.browser_download_url
  if (-not $url.StartsWith("https://github.com/$Repo/releases/download/", [StringComparison]::OrdinalIgnoreCase)) { exit 3 }
  $digest = [string]$asset.digest
  if ($digest -notmatch '^sha256:[0-9a-fA-F]{64}$') { exit 5 }  # no published SHA-256: don't download
  Invoke-WebRequest -UseBasicParsing -Headers $ua -Uri $url -OutFile $Dest
  $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $Dest).Hash
  if ($hash -ne $digest.Substring(7)) { Remove-Item -LiteralPath $Dest -Force; exit 4 }
  exit 0
} catch {
  if (Test-Path -LiteralPath $Dest) { Remove-Item -LiteralPath $Dest -Force -ErrorAction SilentlyContinue }
  exit 1
}
