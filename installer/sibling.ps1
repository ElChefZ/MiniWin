# Baixa o instalador oficial mais recente de outro app do mesmo autor (GitHub Releases).
# Uso: sibling.ps1 -Repo dono/repo -Prefix Nome-Setup -Dest C:\...\arquivo.exe     Saida: 0 = ok
# So aceita link do proprio repositorio (HTTPS) e confere o SHA-256 informado pelo GitHub, quando houver.
param([Parameter(Mandatory)][string]$Repo, [Parameter(Mandatory)][string]$Prefix, [Parameter(Mandatory)][string]$Dest)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  $ua = @{ 'User-Agent' = 'Setup-' + $Prefix }
  $rel = Invoke-RestMethod -UseBasicParsing -Headers $ua -TimeoutSec 30 -Uri "https://api.github.com/repos/$Repo/releases/latest"
  $asset = $rel.assets | Where-Object { $_.name -like "$Prefix*.exe" } | Select-Object -First 1
  if (-not $asset) { exit 2 }
  $url = [string]$asset.browser_download_url
  if (-not $url.StartsWith("https://github.com/$Repo/releases/download/", [StringComparison]::OrdinalIgnoreCase)) { exit 3 }
  Invoke-WebRequest -UseBasicParsing -Headers $ua -Uri $url -OutFile $Dest
  $digest = [string]$asset.digest
  if ($digest.StartsWith('sha256:')) {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $Dest).Hash
    if ($hash -ne $digest.Substring(7)) { Remove-Item -LiteralPath $Dest -Force; exit 4 }
  }
  exit 0
} catch {
  if (Test-Path -LiteralPath $Dest) { Remove-Item -LiteralPath $Dest -Force -ErrorAction SilentlyContinue }
  exit 1
}
