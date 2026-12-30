param(
    [string]$Destination = "",
    [switch]$IncludeBold
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Destination) { $Destination = Join-Path $root "fnos\assets\fonts" }
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$base = "https://raw.githubusercontent.com/notofonts/noto-cjk/main/Sans/OTF/SimplifiedChinese"
$files = @("NotoSansCJKsc-Regular.otf")
if ($IncludeBold) { $files += "NotoSansCJKsc-Bold.otf" }
foreach ($file in $files) {
    $target = Join-Path $Destination $file
    if (Test-Path -LiteralPath $target) { Write-Host "exists: $target"; continue }
    curl.exe -fL --retry 3 --connect-timeout 20 --max-time 900 -o $target "$base/$file"
    if ($LASTEXITCODE -ne 0) { throw "download failed: $file" }
}
curl.exe -fL --retry 3 --max-time 60 -o (Join-Path $Destination "OFL.txt") "https://raw.githubusercontent.com/notofonts/noto-cjk/main/Sans/LICENSE"
Get-FileHash (Join-Path $Destination "NotoSansCJKsc-Regular.otf") -Algorithm SHA256
