param(
    [string]$FnpPack = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Split-Path -Parent $root
$package = Join-Path $root "package"
$app = Join-Path $package "app"
$tools = Join-Path $app "tools"
$dist = Join-Path $root "dist"
$expectedVersion = "0.11.1"
$isWindowsHost = ($env:OS -eq "Windows_NT")
$wslHint = "请优先在 WSL/Linux 中构建与打包：bash tools/build-native-user.sh && ./build.sh（或使用 Debian 12 Docker 构建工具链）。"

$stage = $null
$tmpFpk = $null
$failed = $false
$script:pythonExe = $null

function Get-Python {
    foreach ($name in @("python3", "python")) {
        $command = Get-Command $name -ErrorAction SilentlyContinue
        if ($command) { return $command.Source }
    }
    throw "python3 is required for packaging checks"
}

function Assert-NativeTools {
    $required = @(
        "ass2bdnxml",
        "render.sh",
        "encode.sh",
        "mux.sh",
        "super\super-cli",
        "mkvtoolnix\mkvmerge",
        "lib\libass.so.9",
        "lib\libpng16.so.16",
        "lib\libimagequant.so",
        "lib\libimagequant.so.0",
        "lib\libz.so.1",
        "lib\libgomp.so.1"
    )
    $missing = @()
    foreach ($relative in $required) {
        $candidate = Join-Path $tools $relative
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            $missing += $relative
        }
    }
    $mkvLibDir = Join-Path $tools "mkvtoolnix\lib"
    $mkvLibs = @(Get-ChildItem -LiteralPath $mkvLibDir -Filter "*.so*" -File -ErrorAction SilentlyContinue)
    if ($mkvLibs.Count -eq 0) { $missing += "mkvtoolnix\lib\*.so*" }
    if ($missing.Count -gt 0) {
        $detail = "缺少 Linux 原生工具：$($missing -join ', ')。$wslHint"
        if ($isWindowsHost) {
            $detail += " Windows 无法完整保留 Linux 符号链接，拒绝继续打包。"
        }
        throw $detail
    }
}

try {
    if (-not (Test-Path -LiteralPath (Join-Path $package "manifest") -PathType Leaf)) {
        throw "manifest not found"
    }

    Assert-NativeTools
    $script:pythonExe = Get-Python

    $manifest = Get-Content -LiteralPath (Join-Path $package "manifest") -Raw
    $version = [regex]::Match($manifest, "(?m)^\s*version\s*=\s*(\S+)").Groups[1].Value
    if (-not $version) { throw "manifest version missing" }
    if ($version -ne $expectedVersion) { throw "manifest version $version does not match expected $expectedVersion" }

    $fnpack = $FnpPack
    if (-not $fnpack -and $env:FNPACK_BIN) { $fnpack = $env:FNPACK_BIN }
    if (-not $fnpack) {
        $candidates = @(
            (Join-Path $root "tools\fnpack-windows-amd64.exe"),
            (Join-Path $root "tools\fnpack.exe"),
            (Join-Path $root "tools\fnpack")
        )
        $fnpack = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
    }
    if (-not $fnpack) {
        $command = Get-Command fnpack -ErrorAction SilentlyContinue
        if ($command) { $fnpack = $command.Source }
    }
    if (-not $fnpack) { throw "fnpack not found; set FNPACK_BIN or pass -FnpPack <path>" }
    if (-not (Test-Path -LiteralPath $fnpack -PathType Leaf)) { throw "fnpack not found: $fnpack" }
    $fnpack = (Resolve-Path -LiteralPath $fnpack).Path

    $skipPublish = $SkipPublish -or ($env:SKIP_PUBLISH -eq "1")
    if (-not $skipPublish) {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw "dotnet not found; install the SDK or use -SkipPublish with package\app\bin prebuilt"
        }
    }

    if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Force -Path $dist | Out-Null }
    $stage = Join-Path $dist (".stage-" + [Guid]::NewGuid().ToString("N"))
    $tmpFpk = Join-Path $dist (".supcraft_${expectedVersion}_x86." + [Guid]::NewGuid().ToString("N") + ".fpk")
    $stageApp = Join-Path $stage "app"
    $stageBin = Join-Path $stageApp "bin"
    $stageTools = Join-Path $stageApp "tools"
    New-Item -ItemType Directory -Force -Path $stage, (Join-Path $stageApp "bin"), (Join-Path $stageApp "fonts"), (Join-Path $stageApp "legal"), $stageTools | Out-Null

    # Fresh staging: never copy old package\app\bin, www, fonts, legal or *.fpk output.
    Copy-Item -LiteralPath (Join-Path $package "manifest") -Destination (Join-Path $stage "manifest") -Force
    foreach ($dir in @("cmd", "config", "wizard")) {
        $source = Join-Path $package $dir
        if (Test-Path -LiteralPath $source) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $stage $dir) -Recurse -Force
        }
    }
    Copy-Item -LiteralPath (Join-Path $app "ui") -Destination (Join-Path $stageApp "ui") -Recurse -Force
    Copy-Item -Path (Join-Path $tools "*") -Destination $stageTools -Recurse -Force

    if ($skipPublish) {
        $sourceBin = Join-Path $app "bin"
        if (-not (Test-Path -LiteralPath (Join-Path $sourceBin "SupCraft.Server") -PathType Leaf)) {
            throw "SkipPublish requires an existing publish output at package\app\bin"
        }
        Copy-Item -Path (Join-Path $sourceBin "*") -Destination $stageBin -Recurse -Force
    } else {
        dotnet publish (Join-Path $root "SupCraft.Server\SupCraft.Server.csproj") `
            -c Release -r linux-x64 --self-contained true `
            -p:PublishSingleFile=false -p:DebugType=embedded `
            -o $stageBin
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
    }

    $www = Join-Path $stageApp "www"
    Copy-Item -LiteralPath (Join-Path $root "web") -Destination $www -Recurse -Force
    & $script:pythonExe (Join-Path $root "tools\web_assets.py") $www
    if ($LASTEXITCODE -ne 0) { throw "failed to fingerprint staged web assets" }
    Copy-Item -Path (Join-Path $root "assets\fonts\*") -Destination (Join-Path $stageApp "fonts") -Recurse -Force

    $legal = Join-Path $stageApp "legal"
    foreach ($name in @("LICENSE", "THIRD-PARTY-NOTICES.md")) {
        $source = Join-Path $project $name
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination $legal -Force
        }
    }
    $projectLegal = Join-Path $project "legal"
    if (Test-Path -LiteralPath $projectLegal) {
        Copy-Item -Path (Join-Path $projectLegal "*") -Destination $legal -Recurse -Force -ErrorAction SilentlyContinue
    }

    $icon = Join-Path $stageApp "ui\images\icon_256.png"
    if (Test-Path -LiteralPath $icon -PathType Leaf) {
        Copy-Item -LiteralPath $icon -Destination (Join-Path $stage "ICON.PNG") -Force
        Copy-Item -LiteralPath $icon -Destination (Join-Path $stage "ICON_256.PNG") -Force
    }

    $toolchainJson = @'
{
  "renderer": "render.sh",
  "encoder": "encode.sh",
  "quantizer": "lib/libimagequant.so"
}
'@
    [IO.File]::WriteAllText((Join-Path $stageTools "toolchain.json"), $toolchainJson, [Text.UTF8Encoding]::new($false))

    if (-not $isWindowsHost) {
        & $script:pythonExe (Join-Path $root "tools\fix_fpk_modes.py") --stage $stage
        if ($LASTEXITCODE -ne 0) { throw "unable to normalize staging permissions" }
    }

    $stageArgs = @(
        (Join-Path $root "tools\verify_package.py"),
        "stage",
        $stage,
        "--version",
        $expectedVersion,
        "--csproj",
        (Join-Path $root "SupCraft.Server\SupCraft.Server.csproj")
    )
    if ($isWindowsHost) { $stageArgs += "--allow-missing-exec" }
    & $script:pythonExe @stageArgs
    if ($LASTEXITCODE -ne 0) { throw "package stage verification failed" }

    Write-Host "Using fnpack: $fnpack"
    Push-Location $stage
    try {
        & $fnpack build --nosign
        if ($LASTEXITCODE -ne 0) { throw "fnpack failed" }
    } finally {
        Pop-Location
    }

    $fpks = @(Get-ChildItem -LiteralPath $stage -Filter *.fpk -File)
    if ($fpks.Count -ne 1) { throw "fnpack produced $($fpks.Count) fpk files (expected 1)" }

    Move-Item -LiteralPath $fpks[0].FullName -Destination $tmpFpk -Force
    & $script:pythonExe (Join-Path $root "tools\fix_fpk_modes.py") $tmpFpk
    if ($LASTEXITCODE -ne 0) { throw "failed to normalize fpk modes" }
    & $script:pythonExe (Join-Path $root "tools\verify_package.py") fpk $tmpFpk --version $expectedVersion
    if ($LASTEXITCODE -ne 0) { throw "fpk verification failed" }

    $target = Join-Path $dist "supcraft_${expectedVersion}_x86.fpk"
    Move-Item -LiteralPath $tmpFpk -Destination $target -Force
    $tmpFpk = $null
    Write-Host "Built: $target"
} catch {
    [Console]::Error.WriteLine("error: " + $_.Exception.Message)
    $failed = $true
} finally {
    if ($stage -and (Test-Path -LiteralPath $stage)) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($tmpFpk -and (Test-Path -LiteralPath $tmpFpk)) {
        Remove-Item -LiteralPath $tmpFpk -Force -ErrorAction SilentlyContinue
    }
}
if ($failed) { exit 1 }
