<#
.SYNOPSIS
    Builds Keyward, publishes a self-contained x64 application and produces the MSI installer.

.DESCRIPTION
    Run this script on Windows. It performs, in order:
      1. Prerequisite checks (.NET 10 SDK, WiX v6 CLI).
      2. Restore, build and test.
      3. Self-contained publish of the WinUI 3 application.
      4. MSI packaging with WiX.

    Everything it produces lands in the artifacts folder at the repository root.

.PARAMETER Configuration
    Build configuration. Release by default.

.PARAMETER SingleFile
    Also produce a single-file portable executable next to the folder publish.
    Windows App SDK supports this only for unpackaged, self-contained apps and the
    result still extracts itself on first launch. The MSI always uses the folder
    publish, which is the supported layout.

.PARAMETER SkipTests
    Skips the unit test run. Use only for a quick local iteration.

.PARAMETER SkipInstaller
    Stops after the publish step and does not build the MSI.

.PARAMETER ReadyToRun
    Compiles the application ahead of time. Improves cold start, but crossgen2 walks
    the whole self-contained Windows App SDK graph and needs several GB of memory;
    it fails with OutOfMemoryException on constrained machines. Off by default.

.PARAMETER WindowsAppSdkVersion
    Overrides the Windows App SDK package version pinned in Directory.Build.props.

.EXAMPLE
    pwsh ./build/build.ps1

.EXAMPLE
    pwsh ./build/build.ps1 -SingleFile -SkipTests
#>

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [switch] $SingleFile,

    [switch] $SkipTests,

    [switch] $SkipInstaller,

    [switch] $ReadyToRun,

    [string] $WindowsAppSdkVersion
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepositoryRoot = Split-Path -Parent $PSScriptRoot
$Solution       = Join-Path $RepositoryRoot 'Keyward.sln'
$AppProject     = Join-Path $RepositoryRoot 'src/Keyward.App/Keyward.App.csproj'
$TestProject    = Join-Path $RepositoryRoot 'tests/Keyward.Core.Tests/Keyward.Core.Tests.csproj'
$ArtifactsRoot  = Join-Path $RepositoryRoot 'artifacts'
$PublishDir     = Join-Path $ArtifactsRoot 'publish'
$InstallerDir   = Join-Path $ArtifactsRoot 'installer'
$Runtime        = 'win-x64'

# The runtime identifier is declared per project. Passing -r to a solution build is
# rejected with NETSDK1134, so the solution is built by platform only and the RID is
# supplied where it is allowed: on the publish of a single project.
$Platform       = 'x64'

function Write-Step {
    param([string] $Message)
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Assert-Command {
    param([string] $Name, [string] $Hint)

    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "'$Name' was not found on PATH. $Hint"
    }
}

function Get-BuildProperties {
    $properties = @()

    if ($WindowsAppSdkVersion) {
        $properties += "-p:WindowsAppSdkVersion=$WindowsAppSdkVersion"
    }

    return $properties
}

function Invoke-Checked {
    param([string] $Description, [string[]] $Arguments)

    Write-Host "    dotnet $($Arguments -join ' ')" -ForegroundColor DarkGray
    & dotnet @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "$Description failed with exit code $LASTEXITCODE."
    }
}

# ---------------------------------------------------------------- prerequisites
Write-Step 'Checking prerequisites'

Assert-Command -Name 'dotnet' -Hint 'Install the .NET 10 SDK from https://dotnet.microsoft.com/download'

$sdkVersions = (& dotnet --list-sdks) | ForEach-Object { ($_ -split ' ')[0] }
if (-not ($sdkVersions | Where-Object { $_ -like '10.*' })) {
    throw "No .NET 10 SDK found. Installed SDKs: $($sdkVersions -join ', ')"
}

Write-Host "    .NET SDKs: $($sdkVersions -join ', ')" -ForegroundColor DarkGray

if (-not $SkipInstaller) {
    if (-not (Get-Command 'wix' -ErrorAction SilentlyContinue)) {
        Write-Host '    Installing the WiX v6 CLI as a global tool.' -ForegroundColor DarkGray
        & dotnet tool install --global wix --version '6.*'

        if ($LASTEXITCODE -ne 0) {
            throw 'Could not install the WiX CLI. Install it manually with: dotnet tool install --global wix'
        }

        $env:PATH = "$env:PATH;$env:USERPROFILE\.dotnet\tools"
    }

    Assert-Command -Name 'wix' -Hint 'Add %USERPROFILE%\.dotnet\tools to PATH and run the script again.'
}

# -------------------------------------------------------------------- preflight
# Static checks first: they cost two seconds and catch what only shows up at
# runtime, such as a resource key that exists in one culture and not the other.
Write-Step 'Running preflight checks'

& (Join-Path $PSScriptRoot 'preflight.ps1') -RepositoryRoot $RepositoryRoot

# ----------------------------------------------------------------- build servers
# MSBuild worker nodes and the Roslyn compiler server outlive the command that
# started them, and they keep the PDBs of the last build memory-mapped. After a
# build that died mid-flight the next one fails with CS2012 on a file nothing
# appears to be using. Shutting them down first is the fix; disabling node reuse
# keeps this run from leaving the same trap behind.
Write-Step 'Stopping stale build servers'

$env:MSBUILDDISABLENODEREUSE = '1'

& dotnet build-server shutdown 2>&1 | Out-Null

# build-server shutdown does not reach every tool. crossgen2 and testhost are
# build-time processes with no interactive use, and both keep their inputs
# memory-mapped, so a leftover one blocks the next compile.
foreach ($name in @('crossgen2', 'testhost', 'VBCSCompiler')) {
    Get-Process -Name $name -ErrorAction SilentlyContinue |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

# Symbols are embedded in the assemblies, so a loose .pdb is a leftover from an
# older build and is exactly the kind of file that ends up mapped and locked.
Get-ChildItem -Path $RepositoryRoot -Filter '*.pdb' -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '[\\/](obj|bin)[\\/]' } |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }

# A running instance holds its own binaries, which surfaces at publish time.
$runningApp = Get-Process -Name 'Keyward' -ErrorAction SilentlyContinue

if ($runningApp) {
    throw 'Keyward is running. Close it (including the tray icon) and run the script again.'
}

# ---------------------------------------------------------------------- restore
Write-Step 'Restoring packages'

if (Test-Path $ArtifactsRoot) {
    Remove-Item $ArtifactsRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $ArtifactsRoot | Out-Null

Invoke-Checked -Description 'Restore' -Arguments (
    @('restore', $Solution, "-p:Platform=$Platform") + (Get-BuildProperties))

# ------------------------------------------------------------------------ build
Write-Step "Building ($Configuration)"

Invoke-Checked -Description 'Build' -Arguments (
    @('build', $Solution, '-c', $Configuration, "-p:Platform=$Platform", '--no-restore') +
    (Get-BuildProperties))

# ------------------------------------------------------------------------ tests
if (-not $SkipTests) {
    Write-Step 'Running tests'

    Invoke-Checked -Description 'Test' -Arguments (
        @('test', $TestProject, '-c', $Configuration, "-p:Platform=$Platform", '--no-build') +
        (Get-BuildProperties))
}

# ---------------------------------------------------------------------- publish
Write-Step 'Publishing the application'

Invoke-Checked -Description 'Publish' -Arguments (
    @(
        'publish', $AppProject,
        '-c', $Configuration,
        '-r', $Runtime,
        "-p:Platform=$Platform",
        '--self-contained', 'true',
        '-p:PublishSingleFile=false',
        "-p:PublishReadyToRun=$($ReadyToRun.IsPresent.ToString().ToLowerInvariant())",
        '-o', $PublishDir
    ) + (Get-BuildProperties))

$executable = Join-Path $PublishDir 'Keyward.exe'
if (-not (Test-Path $executable)) {
    throw "The publish step did not produce $executable."
}

Write-Host "    Application: $executable" -ForegroundColor Green

if ($SingleFile) {
    Write-Step 'Publishing the single-file portable build'

    $singleFileDir = Join-Path $ArtifactsRoot 'portable'

    Invoke-Checked -Description 'Single-file publish' -Arguments (
        @(
            'publish', $AppProject,
            '-c', $Configuration,
            '-r', $Runtime,
            "-p:Platform=$Platform",
            '--self-contained', 'true',
            '-p:PublishSingleFile=true',
            '-p:IncludeAllContentForSelfExtract=true',
            '-o', $singleFileDir
        ) + (Get-BuildProperties))

    Write-Host "    Portable build: $(Join-Path $singleFileDir 'Keyward.exe')" -ForegroundColor Green
    Write-Host '    Note: the single-file build extracts its runtime on first launch.' -ForegroundColor Yellow
}

# -------------------------------------------------------------------- installer
if ($SkipInstaller) {
    Write-Step 'Done (installer skipped)'
    return
}

Write-Step 'Building the MSI installer'

New-Item -ItemType Directory -Path $InstallerDir -Force | Out-Null

# Read through XPath: dotted member access on the document would fail under
# Set-StrictMode when a PropertyGroup does not carry the element.
$propsPath = Join-Path $RepositoryRoot 'Directory.Build.props'
$versionNode = ([xml](Get-Content $propsPath)).SelectSingleNode('//VersionPrefix')

$version = if ($versionNode) { $versionNode.InnerText.Trim() } else { '1.0.0' }

$msiPath = Join-Path $InstallerDir "Keyward-$version-x64.msi"

# The UI extension has to come from the same line as the toolset. An unversioned
# `wix extension add` resolves to the newest package on nuget.org (7.x today) and
# the v6 CLI then rejects it with WIX0144, so the version is pinned to whatever
# `wix --version` reports.
$wixVersion = ((& wix --version) | Select-Object -First 1) `
    -replace '^[^\d]*(\d+\.\d+\.\d+).*$', '$1'

if ($wixVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "Could not determine the WiX toolset version (got '$wixVersion')."
}

Write-Host "    WiX toolset: $wixVersion" -ForegroundColor DarkGray

# A mismatched extension already in the global cache would keep winning.
& wix extension remove -g WixToolset.UI.wixext 2>&1 | Out-Null

$uiExtension = $null

foreach ($candidate in @("WixToolset.UI.wixext/$wixVersion",
                         "WixToolset.UI.wixext/$($wixVersion.Split('.')[0]).0.0")) {
    & wix extension add -g $candidate 2>&1 | Out-Null

    if ($LASTEXITCODE -eq 0) {
        $uiExtension = $candidate
        break
    }
}

if (-not $uiExtension) {
    throw "Could not add the WiX UI extension for toolset $wixVersion to the extension cache."
}

Write-Host "    WiX UI extension: $uiExtension" -ForegroundColor DarkGray

# The package declares Spanish, so the interface strings have to come from the same
# culture or the dialogs stay in English around a Spanish licence.
& wix build `
    (Join-Path $PSScriptRoot 'installer/Package.wxs') `
    -arch x64 `
    -culture es-ES `
    -ext $uiExtension `
    -d "PublishDir=$PublishDir" `
    -d "ProductVersion=$version" `
    -d "LicenseRtf=$(Join-Path $PSScriptRoot 'installer/License.rtf')" `
    -d "IconFile=$(Join-Path $RepositoryRoot 'src/Keyward.App/Assets/Keyward.ico')" `
    -o $msiPath

if ($LASTEXITCODE -ne 0) {
    throw "WiX failed with exit code $LASTEXITCODE."
}

Write-Host ''
Write-Host "Installer: $msiPath" -ForegroundColor Green
Write-Host 'Done.' -ForegroundColor Green
