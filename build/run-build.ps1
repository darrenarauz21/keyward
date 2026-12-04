<#
.SYNOPSIS
    Runs build.ps1 while mirroring every line to the console and to a log file.

.DESCRIPTION
    The launcher does not redirect the build output, so progress is visible while the
    build runs instead of appearing only at the end.

    If the log file is locked by another application, the run continues against a
    timestamped file next to it: losing the log must never mean losing the build.

.PARAMETER LogPath
    Preferred log file. A timestamped sibling is used when it cannot be written.

.PARAMETER BuildArguments
    Everything else is forwarded to build.ps1 as is.

.EXAMPLE
    pwsh ./build/run-build.ps1 -LogPath ./build-log.txt

.EXAMPLE
    pwsh ./build/run-build.ps1 -LogPath ./build-log.txt -SkipTests -ReadyToRun
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $LogPath,

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $BuildArguments = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'

function Resolve-WritableLogPath {
    param([string] $Path)

    try {
        [System.IO.File]::WriteAllText($Path, '')
        return $Path
    }
    catch [System.IO.IOException] {
        $directory = Split-Path -Parent $Path
        $name = [System.IO.Path]::GetFileNameWithoutExtension($Path)
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
        $fallback = Join-Path $directory "$name-$stamp.txt"

        Write-Host "El registro $Path esta en uso por otra aplicacion." -ForegroundColor Yellow
        Write-Host "Se usara $fallback en su lugar." -ForegroundColor Yellow

        return $fallback
    }
}

$buildScript = Join-Path $PSScriptRoot 'build.ps1'

if (-not (Test-Path $buildScript)) {
    Write-Host "No se encontro $buildScript." -ForegroundColor Red
    exit 1
}

$resolvedLog = Resolve-WritableLogPath -Path $LogPath

@(
    '============================================================'
    'Keyward - compilacion'
    "Fecha: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
    "Registro: $resolvedLog"
    '============================================================'
) | Tee-Object -FilePath $resolvedLog -Append

# The SDK list is short and is the first thing worth knowing when a build fails on
# another machine. The full `dotnet --info` is too noisy for a live console.
(& dotnet --list-sdks) 2>&1 | Tee-Object -FilePath $resolvedLog -Append

$exitCode = 0

try {
    # All streams are merged so that Write-Host progress and native stderr both reach
    # the console and the log in the order they happened.
    & $buildScript @BuildArguments *>&1 | Tee-Object -FilePath $resolvedLog -Append

    if ($LASTEXITCODE -ne 0) {
        $exitCode = $LASTEXITCODE
    }
}
catch {
    $exitCode = 1
    ($_ | Out-String) | Tee-Object -FilePath $resolvedLog -Append
}

@(
    '============================================================'
    "Codigo de salida: $exitCode"
    '============================================================'
) | Tee-Object -FilePath $resolvedLog -Append

exit $exitCode
