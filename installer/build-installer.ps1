param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$projectRoot = (Resolve-Path (Split-Path -Parent $PSScriptRoot)).Path
$outputDirectory = Join-Path $projectRoot "release"
$publishDirectory = Join-Path $projectRoot ("obj\VoiceDeskPublish-" + [guid]::NewGuid().ToString("N"))
$compilerCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$compiler = $compilerCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if (-not $compiler) { throw "Inno Setup 6 or 7 is required." }

# Publish into the project's intermediate directory so the installer never includes itself.
if (-not $publishDirectory.StartsWith($projectRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Invalid publish directory."
}
try {
    dotnet publish (Join-Path $projectRoot "VoiceDeskStudio.csproj") `
        -c $Configuration -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false `
        -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

    New-Item -ItemType Directory -Force $outputDirectory | Out-Null
    & $compiler "/DPublishDir=$publishDirectory" "/DInstallerOutputDir=$outputDirectory" (Join-Path $PSScriptRoot "VoiceDeskStudio.iss")
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }

    $targetExe = Join-Path $outputDirectory "VoiceDeskStudio.exe"
    $previousExe = Join-Path $projectRoot ("obj\VoiceDeskPrevious-" + [guid]::NewGuid().ToString("N") + ".exe")
    if (Test-Path -LiteralPath $targetExe) { [IO.File]::Move($targetExe, $previousExe) }
    try {
        Copy-Item -LiteralPath (Join-Path $publishDirectory "VoiceDeskStudio.exe") -Destination $targetExe -Force
    }
    catch {
        if (Test-Path -LiteralPath $previousExe) { [IO.File]::Move($previousExe, $targetExe) }
        throw
    }
    if (Test-Path -LiteralPath $previousExe) {
        try { [IO.File]::Delete($previousExe) }
        catch { Write-Warning "Previous EXE is still in use: $previousExe" }
    }
    Copy-Item -LiteralPath (Join-Path $publishDirectory "Models") -Destination $outputDirectory -Recurse -Force
    Get-ChildItem -LiteralPath $outputDirectory -Filter "*.exe"
}
finally {
    if (Test-Path -LiteralPath $publishDirectory) {
        Remove-Item -LiteralPath $publishDirectory -Recurse -Force
    }
}
