<#
.SYNOPSIS
    Static checks that run before the build and fail in seconds instead of minutes.

.DESCRIPTION
    Covers the mistakes a compiler cannot catch and a full build would only reveal at
    runtime:

      1. Every XAML file is well-formed XML.
      2. Every event handler named in XAML exists in its code-behind.
      3. Every .resw parses, has no duplicate keys, and all cultures carry the same
         key set.
      4. Every literal resource key used from XAML or C# exists in the neutral .resw.

    Dynamic keys built by interpolation are reported as informational: they cannot be
    resolved statically and have to be reviewed by hand.

.PARAMETER RepositoryRoot
    Repository root. Defaults to the parent of this script's folder.

.EXAMPLE
    pwsh ./build/preflight.ps1
#>

[CmdletBinding()]
param(
    [string] $RepositoryRoot = (Split-Path -Parent $PSScriptRoot)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$SourceRoot = Join-Path $RepositoryRoot 'src'
$NeutralCulture = 'en-US'

$problems = [System.Collections.Generic.List[string]]::new()

function Add-Problem {
    param([string] $Message)
    $problems.Add($Message) | Out-Null
}

function Get-RelativePath {
    param([string] $Path)
    return $Path.Substring($RepositoryRoot.Length).TrimStart('\', '/')
}

# ------------------------------------------------------------------------ XAML

# Attribute names that WinUI resolves to a method on the code-behind. A handler
# written as a binding ({x:Bind ...}) is skipped: it is checked by the generator.
$eventPattern = '\s(?:[A-Za-z]+\.)?([A-Z][A-Za-z]*(?:Click|Changed|Toggled|Opened|' +
                'Closed|Loaded|Invoked|Submitted|Down|Up|Tapped|Checked|Started|' +
                'Completed|Selected))\s*=\s*"([A-Za-z_][A-Za-z0-9_]*)"'

$xamlFiles = @(Get-ChildItem -Path $SourceRoot -Filter '*.xaml' -Recurse -File)

foreach ($xaml in $xamlFiles) {
    $text = Get-Content -Path $xaml.FullName -Raw -Encoding UTF8

    # Loaded from the path rather than from the string: the file declares its own
    # encoding and the reader has to honour it.
    try {
        (New-Object System.Xml.XmlDocument).Load($xaml.FullName)
    }
    catch {
        Add-Problem "$(Get-RelativePath $xaml.FullName): XML no valido. $($_.Exception.Message)"
        continue
    }

    $codeBehind = "$($xaml.FullName).cs"

    if (-not (Test-Path $codeBehind)) {
        continue
    }

    $code = Get-Content -Path $codeBehind -Raw -Encoding UTF8

    foreach ($match in [regex]::Matches($text, $eventPattern)) {
        $attribute = $match.Groups[1].Value
        $handler = $match.Groups[2].Value

        if ($code -notmatch "\b$([regex]::Escape($handler))\s*\(") {
            Add-Problem ("$(Get-RelativePath $xaml.FullName): $attribute=`"$handler`" " +
                         "no tiene metodo en $(Split-Path -Leaf $codeBehind).")
        }
    }
}

# ------------------------------------------------------------------- resources

$reswFiles = @(Get-ChildItem -Path $SourceRoot -Filter '*.resw' -Recurse -File)
$keysByCulture = @{}

foreach ($resw in $reswFiles) {
    $culture = Split-Path -Leaf (Split-Path -Parent $resw.FullName)

    $document = New-Object System.Xml.XmlDocument

    try {
        $document.Load($resw.FullName)
    }
    catch {
        Add-Problem "$(Get-RelativePath $resw.FullName): XML no valido. $($_.Exception.Message)"
        continue
    }

    $names = @($document.SelectNodes('/root/data/@name') | ForEach-Object { $_.Value })

    $duplicates = @($names | Group-Object | Where-Object { $_.Count -gt 1 } |
        ForEach-Object { $_.Name })

    if ($duplicates.Count -gt 0) {
        Add-Problem "$(Get-RelativePath $resw.FullName): claves duplicadas: $($duplicates -join ', ')."
    }

    $keysByCulture[$culture] = [System.Collections.Generic.HashSet[string]]::new(
        [string[]] $names, [System.StringComparer]::Ordinal)
}

if (-not $keysByCulture.ContainsKey($NeutralCulture)) {
    Add-Problem "No se encontro el archivo de recursos de $NeutralCulture."
}
else {
    $neutralKeys = $keysByCulture[$NeutralCulture]

    foreach ($culture in $keysByCulture.Keys | Where-Object { $_ -ne $NeutralCulture }) {
        $missing = @($neutralKeys | Where-Object { -not $keysByCulture[$culture].Contains($_) })
        $extra = @($keysByCulture[$culture] | Where-Object { -not $neutralKeys.Contains($_) })

        if ($missing.Count -gt 0) {
            Add-Problem "${culture}: faltan $($missing.Count) claves: $(($missing | Sort-Object) -join ', ')."
        }

        if ($extra.Count -gt 0) {
            Add-Problem "${culture}: sobran $($extra.Count) claves: $(($extra | Sort-Object) -join ', ')."
        }
    }

    # ------------------------------------------------------------- key usage

    $usedKeys = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    $dynamicPrefixes = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)

    foreach ($xaml in $xamlFiles) {
        $text = Get-Content -Path $xaml.FullName -Raw -Encoding UTF8

        foreach ($match in [regex]::Matches($text, 'Localize\s+Key=([A-Za-z0-9_]+)')) {
            $usedKeys.Add($match.Groups[1].Value) | Out-Null
        }
    }

    foreach ($source in Get-ChildItem -Path $SourceRoot -Filter '*.cs' -Recurse -File) {
        $text = Get-Content -Path $source.FullName -Raw -Encoding UTF8

        foreach ($match in [regex]::Matches($text, 'GetString\(\s*"([A-Za-z0-9_]+)"')) {
            $usedKeys.Add($match.Groups[1].Value) | Out-Null
        }

        foreach ($match in [regex]::Matches($text, 'GetString\(\s*\$"([A-Za-z0-9_]*)\{')) {
            $dynamicPrefixes.Add($match.Groups[1].Value) | Out-Null
        }
    }

    $unknown = @($usedKeys | Where-Object { -not $neutralKeys.Contains($_) } | Sort-Object)

    if ($unknown.Count -gt 0) {
        Add-Problem "Claves usadas que no existen en ${NeutralCulture}: $($unknown -join ', ')."
    }

    if ($dynamicPrefixes.Count -gt 0) {
        Write-Host "    Claves compuestas en ejecucion (revisar a mano): $(($dynamicPrefixes | Sort-Object) -join ', ')" -ForegroundColor DarkGray
    }

    Write-Host "    $($xamlFiles.Count) XAML, $($neutralKeys.Count) recursos, $($usedKeys.Count) claves en uso." -ForegroundColor DarkGray
}

# ----------------------------------------------------------- build scripts

# A variable followed by a colon inside a double-quoted string is read as a
# drive-qualified reference and fails at parse time, before a single check runs.
# The safe spelling is the braced one. Real scopes such as env are excluded.
$scopeNames = 'env|script|global|local|private|using|workflow|variable|function|alias'
$colonTrap = [regex] "\`$(?!($scopeNames)\b)[A-Za-z_][A-Za-z0-9_]*:"

foreach ($script in Get-ChildItem -Path $PSScriptRoot -Filter '*.ps1' -File) {
    $lines = Get-Content -Path $script.FullName -Encoding UTF8

    for ($index = 0; $index -lt $lines.Count; $index++) {
        if ($colonTrap.IsMatch($lines[$index])) {
            Add-Problem ("build/$($script.Name) linea $($index + 1): " +
                         'variable seguida de ":" dentro de una cadena. Usa ${nombre}.')
        }
    }
}

# ----------------------------------------------------------------------- result

if ($problems.Count -gt 0) {
    Write-Host ''

    foreach ($problem in $problems) {
        Write-Host "    $problem" -ForegroundColor Red
    }

    throw "Verificacion previa: $($problems.Count) problema(s)."
}
