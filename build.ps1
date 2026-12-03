$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# Safety self-test first: permission checks, saved-permission rules, blocked addresses, text cleaning.
dotnet run -c Release --project .\tests\RouterCode.SelfTest -v q
if ($LASTEXITCODE -ne 0) { Write-Host "Safety self-test failed - not building." -ForegroundColor Red; exit 1 }

dotnet publish .\src\routercode-gui\routercode-gui.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o .\publish `
    -v minimal

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "\nBuilt .\publish\routercode-gui.exe" -ForegroundColor Green
