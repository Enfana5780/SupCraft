param(
    [int]$Port = 5080,
    [string]$DataDirectory = "",
    [string]$DevRoots = ""
)

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $DataDirectory) { $DataDirectory = Join-Path $root "devdata\data" }
if (-not $DevRoots) { $DevRoots = Join-Path $root "devdata" }
$env:SUPCRAFT_DEV = "1"
$env:SUPCRAFT_PORT = "$Port"
$env:SUPCRAFT_DATA_DIR = $DataDirectory
$env:SUPCRAFT_WEB_ROOT = Join-Path $root "web"
$env:SUPCRAFT_DEV_ROOTS = $DevRoots
$env:SUPCRAFT_BUILTIN_FONTS = Join-Path $root "assets\fonts"
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project (Join-Path $root "SupCraft.Server\SupCraft.Server.csproj") -c Release
