param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path -Parent $PSScriptRoot
$outputDirectory = Join-Path $projectRoot "artifacts\installer"
$publishDirectory = Join-Path $projectRoot "publish\$Runtime"
$compilerCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

if (Test-Path $publishDirectory) { Remove-Item -LiteralPath $publishDirectory -Recurse -Force }

dotnet publish (Join-Path $projectRoot "VoiceDeskStudio.csproj") `
    -c $Configuration -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false `
    -o $publishDirectory

$compiler = $compilerCandidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $compiler) {
    Write-Warning "Inno Setup 6 or 7 was not found. The self-contained application is published at $publishDirectory."
    exit 0
}

New-Item -ItemType Directory -Force $outputDirectory | Out-Null
& $compiler "/DPublishDir=$publishDirectory" "/DInstallerOutputDir=$outputDirectory" (Join-Path $PSScriptRoot "VoiceDeskStudio.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup exited with code $LASTEXITCODE." }

Get-ChildItem $outputDirectory -Filter "VoiceDeskStudio-Setup-*.exe"
