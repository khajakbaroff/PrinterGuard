$ErrorActionPreference = "Stop"
$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
$proj = Join-Path $PSScriptRoot "PrinterGuard.csproj"
$releaseDir = Join-Path $PSScriptRoot "bin\Release"

if (Test-Path $releaseDir) { Remove-Item $releaseDir -Recurse -Force }

& $msbuild $proj /p:Configuration=Release /nologo /v:minimal
if ($LASTEXITCODE -ne 0) { throw "MSBuild failed" }

# Remove redundant GAC-copied runtime files so bin\Release stays a clean single PrinterGuard.exe
Get-ChildItem $releaseDir -Exclude "PrinterGuard.exe" | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Build completed: $releaseDir\PrinterGuard.exe" -ForegroundColor Green
