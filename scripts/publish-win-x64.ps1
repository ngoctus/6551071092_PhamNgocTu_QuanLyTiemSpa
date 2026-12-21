# Script dong goi Aura Spa (QuanLyTiemSpa) thanh file .exe doc lap cho Windows x64
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "QuanLyTiemSpa\QuanLyTiemSpa.csproj"
$outputDir = Join-Path $repoRoot "publish\AuraSpa-win-x64"
$zipPath = Join-Path $repoRoot "publish\AuraSpa-win-x64.zip"

if (Test-Path $outputDir) {
    Remove-Item -Recurse -Force $outputDir
}
if (Test-Path $zipPath) {
    Remove-Item -Force $zipPath
}

Write-Host "==> Dang dong goi QuanLyTiemSpa (Release, win-x64, self-contained)..." -ForegroundColor Cyan
dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $outputDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish that bai voi ma loi $LASTEXITCODE"
}

# Xoa file DB cu (neu co) de ban phat hanh tu khoi tao du lieu mau sach khi mo lan dau
$bundledDataDir = Join-Path $outputDir "Data"
if (Test-Path $bundledDataDir) {
    Remove-Item -Recurse -Force $bundledDataDir
}

Write-Host "==> Dang nen ban phat hanh thanh file .zip..." -ForegroundColor Cyan
Compress-Archive -Path "$outputDir\*" -DestinationPath $zipPath -Force

$zipSizeMb = [Math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host "==> Hoan tat!" -ForegroundColor Green
Write-Host "    Thu muc chay thu : $outputDir"
Write-Host "    File nop Release : $zipPath ($zipSizeMb MB)"
