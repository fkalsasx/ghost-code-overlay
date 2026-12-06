param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$outDir = Join-Path $PSScriptRoot "release"
if (Test-Path $outDir) { Remove-Item -Recurse -Force $outDir }

$scFlag = if ($SelfContained) { "true" } else { "false" }
$suffix = if ($SelfContained) { "win-x64-standalone" } else { "win-x64" }

Write-Host "Publishing GhostCodeOverlay ($suffix)..." -ForegroundColor Cyan

dotnet publish GhostCodeOverlay.csproj `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $outDir `
    --nologo

$srcExe = Join-Path $outDir "GhostCodeOverlay.exe"
$dstExe = Join-Path $outDir "GhostCodeOverlay-$suffix.exe"
Move-Item -Force $srcExe $dstExe

$hash = (Get-FileHash $dstExe -Algorithm SHA256).Hash
"$hash  $(Split-Path $dstExe -Leaf)" | Set-Content (Join-Path $outDir "SHA256SUMS.txt")

$sizeMb = [Math]::Round((Get-Item $dstExe).Length / 1MB, 2)
Write-Host ""
Write-Host "Release ready: $dstExe ($sizeMb MB)" -ForegroundColor Green
Write-Host "SHA256: $hash" -ForegroundColor DarkGray
