$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "=== 1. Chay build & dong goi Desktop (.exe) ===" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File (Join-Path $root "build-exe.ps1")
if ($LASTEXITCODE -ne 0) { throw "build-exe.ps1 that bai." }

Write-Host "=== 2. Chay build & dong goi Web API (.exe) ===" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File (Join-Path $root "build-api.ps1")
if ($LASTEXITCODE -ne 0) { throw "build-api.ps1 that bai." }

$releaseDir = Join-Path $root "artifacts\release"
if (Test-Path $releaseDir) {
    Remove-Item -Path $releaseDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

Copy-Item (Join-Path $root "artifacts\publish\DienChiNhanh.Desktop.exe") (Join-Path $releaseDir "DienChiNhanh.Desktop.exe") -Force
Copy-Item (Join-Path $root "artifacts\publish-api\DienChiNhanh.Api.exe") (Join-Path $releaseDir "DienChiNhanh.Api.exe") -Force

$vpkCmd = Get-Command "vpk" -ErrorAction SilentlyContinue
if ($vpkCmd) {
    Write-Host "=== 3. Phat hien Velopack CLI (vpk) -> dong goi DienChiNhanh-win-Setup.exe ===" -ForegroundColor Yellow
    $velopackApp = Join-Path $root "artifacts\velopack-app"
    $velopackOut = Join-Path $root "artifacts\velopack-out"
    if (Test-Path $velopackApp) { Remove-Item $velopackApp -Recurse -Force }
    if (Test-Path $velopackOut) { Remove-Item $velopackOut -Recurse -Force }

    dotnet publish (Join-Path $root "src\DienChiNhanh.Desktop\DienChiNhanh.Desktop.csproj") `
        -c Release -r win-x64 --self-contained true -o $velopackApp
    if ($LASTEXITCODE -eq 0) {
        & $vpkCmd.Source pack -u DienChiNhanh -v "5.0.10" -p $velopackApp -e "DienChiNhanh.Desktop.exe" -o $velopackOut
        $setupFile = Get-ChildItem (Join-Path $velopackOut "*Setup.exe") -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($setupFile) {
            Copy-Item $setupFile.FullName (Join-Path $releaseDir "DienChiNhanh-win-Setup.exe") -Force
        }
    }
}
else {
    Write-Host "=== 3. Bo qua Velopack Setup (may chua cai cong cu 'vpk'; CI GitHub Actions se tu tao khi push tag v*) ===" -ForegroundColor DarkGray
}

Write-Host "=== 4. Sinh bang kiem tra SHA256SUMS.txt ===" -ForegroundColor Cyan
$checksumLines = Get-ChildItem $releaseDir -File | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
}
$checksumPath = Join-Path $releaseDir "SHA256SUMS.txt"
$checksumLines | Set-Content -Path $checksumPath -Encoding ASCII

Write-Host "=== Hoan tat bo phat hanh tai artifacts\release: ===" -ForegroundColor Green
Get-ChildItem $releaseDir | Format-Table Name, Length, LastWriteTime
Get-Content $checksumPath
