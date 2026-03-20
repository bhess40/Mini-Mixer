param(
    [string]$Runtime = "win-x64",
    [switch]$NoInstaller
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "MiniMixerApp\MiniMixerApp.csproj"
$artifactsRoot = Join-Path $repoRoot "artifacts"
$publishRoot = Join-Path $artifactsRoot "publish"
$installerRoot = Join-Path $artifactsRoot "installer"

[xml]$projectXml = Get-Content $projectPath
$version = $projectXml.Project.PropertyGroup.Version | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Could not find <Version> in $projectPath"
}

$publishDir = Join-Path $publishRoot "$Runtime\$version"
$installerDir = Join-Path $installerRoot $version

New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

$env:DOTNET_CLI_HOME = Join-Path $repoRoot ".dotnet"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"

Write-Host "Publishing Mini Mixer $version for $Runtime ..."
dotnet publish $projectPath `
    -c Release `
    -r $Runtime `
    --self-contained true `
    /p:PublishSingleFile=false `
    /p:PublishReadyToRun=true `
    /p:DebugType=none `
    /p:DebugSymbols=false `
    -o $publishDir

if ($NoInstaller) {
    Write-Host "Publish complete: $publishDir"
    return
}

$iscc = Get-Command "iscc.exe" -ErrorAction SilentlyContinue
if (-not $iscc) {
    Write-Warning "Inno Setup compiler (iscc.exe) not found. Publish is ready at $publishDir"
    Write-Warning "Install Inno Setup, then run packaging\\build-release.ps1 again to produce an installer."
    return
}

$issPath = Join-Path $PSScriptRoot "MiniMixerApp.iss"
$installerName = "MiniMixer-Setup-$version.exe"

Write-Host "Building installer $installerName ..."
& $iscc.Source `
    "/DMyAppVersion=$version" `
    "/DMyAppRuntime=$Runtime" `
    "/DMyPublishDir=$publishDir" `
    "/DMyInstallerOutputDir=$installerDir" `
    $issPath

Write-Host "Installer complete: $(Join-Path $installerDir $installerName)"
