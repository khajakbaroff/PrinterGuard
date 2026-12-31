$ErrorActionPreference = "Stop"
$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
$proj = Join-Path $PSScriptRoot "PrinterGuard.csproj"
& $msbuild $proj /p:Configuration=Release /nologo /v:minimal
Write-Host "Build completed: $PSScriptRoot\bin\Release\PrinterGuard.exe" -ForegroundColor Green
