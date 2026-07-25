# Builds ElevatorRedux, checks every Harmony target still exists in the installed game, and
# produces the Thunderstore / r2modman zip.
#
#   .\build.ps1                 build + verify + package
#   .\build.ps1 -SkipVerify     build + package only (e.g. game not installed on this machine)

[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$GameManaged = "E:\SteamLibrary\steamapps\common\Gamble With Your Friends\Gamble With Your Friends_Data\Managed",
    [switch]$SkipVerify
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

$project = Join-Path $root "src\ElevatorRedux\ElevatorRedux.csproj"
$builtDll = Join-Path $root "src\ElevatorRedux\bin\$Configuration\ElevatorRedux.dll"
$devProject = Join-Path $root "src\ElevatorRedux.DevKit\ElevatorReduxDevKit.csproj"
$devDll = Join-Path $root "src\ElevatorRedux.DevKit\bin\$Configuration\ElevatorReduxDevKit.dll"
$verifier = Join-Path $root "tools\VerifyPatchTargets\VerifyPatchTargets.csproj"
$packageSrc = Join-Path $root "package"
$devPackageSrc = Join-Path $root "package-devkit"
$distDir = Join-Path $root "dist"
$stageDir = Join-Path $distDir "stage"

Write-Host "==> Building" -ForegroundColor Cyan
dotnet build $project -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "build failed" }
if (-not (Test-Path $builtDll)) { throw "expected output missing: $builtDll" }

# the devkit is a local-only testing tool and is not in the repo
$hasDevKit = Test-Path $devProject
if ($hasDevKit) {
    dotnet build $devProject -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "devkit build failed" }
    if (-not (Test-Path $devDll)) { throw "expected output missing: $devDll" }
}

if (-not $SkipVerify) {
    Write-Host "==> Verifying patch targets against the installed game" -ForegroundColor Cyan
    if (-not (Test-Path $GameManaged)) {
        Write-Warning "Game not found at '$GameManaged'. Skipping verification. Pass -GameManaged or -SkipVerify."
    }
    else {
        # CaseOpening is reached by name at runtime, so verify its members too when it is installed.
        $caseOpening = Join-Path $env:APPDATA "r2modmanPlus-local\GambleWithYourFriends\cache\Syd4r-CaseOpening\1.0.3\Games\CaseOpening\CaseOpening.dll"
        if (Test-Path $caseOpening) {
            dotnet run --project $verifier -c Release -- $builtDll $GameManaged $caseOpening
        }
        else {
            dotnet run --project $verifier -c Release -- $builtDll $GameManaged
        }
        if ($LASTEXITCODE -ne 0) { throw "patch target verification failed - do not ship this build" }
    }
}

Write-Host "==> Packaging" -ForegroundColor Cyan

$manifest = Get-Content (Join-Path $packageSrc "manifest.json") -Raw | ConvertFrom-Json
$version = $manifest.version_number
$zipName = "ElevatorRedux-$version.zip"
$zipPath = Join-Path $distDir $zipName

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stageDir "plugins") -Force | Out-Null

Copy-Item (Join-Path $packageSrc "manifest.json") $stageDir
Copy-Item (Join-Path $packageSrc "README.md") $stageDir
Copy-Item (Join-Path $packageSrc "icon.png") $stageDir
if (Test-Path (Join-Path $packageSrc "CHANGELOG.md")) {
    Copy-Item (Join-Path $packageSrc "CHANGELOG.md") $stageDir
}
Copy-Item $builtDll (Join-Path $stageDir "plugins")

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item $stageDir -Recurse -Force

$sizeKb = [math]::Round((Get-Item $zipPath).Length / 1KB, 1)

# --- DevKit, packaged separately so it cannot end up in a normal session by accident.
#     local-only, skipped entirely when the folder is absent (public clones) ---

Write-Host ""
Write-Host "Built ElevatorRedux $version -> $zipPath ($sizeKb KB)" -ForegroundColor Green

if ($hasDevKit -and (Test-Path $devPackageSrc)) {
    $devManifest = Get-Content (Join-Path $devPackageSrc "manifest.json") -Raw | ConvertFrom-Json
    $devVersion = $devManifest.version_number
    $devZipPath = Join-Path $distDir "ElevatorReduxDevKit-$devVersion.zip"

    New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $stageDir "plugins") -Force | Out-Null
    Copy-Item (Join-Path $devPackageSrc "manifest.json") $stageDir
    Copy-Item (Join-Path $devPackageSrc "README.md") $stageDir
    Copy-Item (Join-Path $devPackageSrc "icon.png") $stageDir
    Copy-Item $devDll (Join-Path $stageDir "plugins")

    if (Test-Path $devZipPath) { Remove-Item $devZipPath -Force }
    Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $devZipPath -CompressionLevel Optimal
    Remove-Item $stageDir -Recurse -Force

    $devSizeKb = [math]::Round((Get-Item $devZipPath).Length / 1KB, 1)
    Write-Host "Built DevKit        $devVersion -> $devZipPath ($devSizeKb KB)" -ForegroundColor Green
}

Write-Host "Install: r2modman -> Settings -> Import local mod -> pick a zip." -ForegroundColor Green
