#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Version,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '../bin/Releases'),
    [string] $PublishDirectory
)

$ErrorActionPreference = 'Stop'
$parsedVersion = [version]::new()
if (![version]::TryParse($Version, [ref]$parsedVersion) -or $parsedVersion.Build -lt 0 -or
    $parsedVersion.Revision -ge 0 -or $parsedVersion.ToString() -cne $Version) {
    throw 'Specify a three-part release version such as 0.2.0.'
}

function Write-Zip([string] $Path, [System.Collections.IDictionary] $Entries) {
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::CreateNew)
    try {
        $archive = [System.IO.Compression.ZipArchive]::new(
            $stream, [System.IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            $names = [string[]]@($Entries.Keys)
            [Array]::Sort($names, [StringComparer]::Ordinal)
            foreach ($name in $names) {
                $entry = $archive.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal)
                # Stable ordering and timestamps keep unchanged components reusable.
                $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $destination = $entry.Open()
                try {
                    $source = [System.IO.File]::OpenRead($Entries[$name])
                    try { $source.CopyTo($destination) }
                    finally { $source.Dispose() }
                }
                finally { $destination.Dispose() }
            }
        }
        finally { $archive.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Invoke-Publish([string] $Project, [string] $Destination) {
    $publishArgs = @('publish', $Project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
        '-p:PublishSingleFile=true', '-p:PublishReadyToRun=false', "-p:Version=$Version", '-o', $Destination)
    dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Project." }
}

$outputRoot = [System.IO.Path]::GetFullPath($OutputDirectory)
$finalOutput = Join-Path $outputRoot $Version
if (Test-Path -LiteralPath $finalOutput) { throw "Release output already exists at $finalOutput." }
[void][System.IO.Directory]::CreateDirectory($outputRoot)
$work = Join-Path $outputRoot ('.fonster-release-' + [guid]::NewGuid().ToString('N'))
[void][System.IO.Directory]::CreateDirectory($work)
try {
    $artifacts = Join-Path $work 'artifacts'
    [void][System.IO.Directory]::CreateDirectory($artifacts)
    if (!$PublishDirectory) {
        $PublishDirectory = Join-Path $work 'app'
        Invoke-Publish (Join-Path $PSScriptRoot '../Fonster.csproj') $PublishDirectory
    }
    $publishRoot = (Resolve-Path -LiteralPath $PublishDirectory).ProviderPath
    foreach ($required in @('Fonster.exe', 'Libs/libmpv-2.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $publishRoot $required) -PathType Leaf)) {
            throw "Missing publish output: $required"
        }
    }

    $launcher = Join-Path $work 'launcher'
    Invoke-Publish (Join-Path $PSScriptRoot 'Launcher/Fonster.Launcher.csproj') $launcher
    $appEntries = @{}
    $engineEntries = @{}
    foreach ($file in Get-ChildItem -LiteralPath $publishRoot -File -Recurse) {
        $relative = [System.IO.Path]::GetRelativePath($publishRoot, $file.FullName).Replace('\', '/')
        if ($file.Extension -eq '.pdb') { continue }
        if ($relative.StartsWith('Libs/', [StringComparison]::OrdinalIgnoreCase)) {
            $engineEntries.Add($relative, $file.FullName)
        }
        else {
            $appEntries.Add($relative, $file.FullName)
        }
    }

    $appZip = Join-Path $artifacts 'Fonster-app-win-x64.zip'
    $engineZip = Join-Path $artifacts 'Fonster-libmpv-win-x64.zip'
    $fullZip = Join-Path $artifacts 'Fonster-win-x64.zip'
    Write-Zip $appZip $appEntries
    Write-Zip $engineZip $engineEntries

    $versionMetadata = [ordered]@{
        Version = $Version
        AppHash = (Get-FileHash -LiteralPath $appZip -Algorithm SHA256).Hash
        EngineHash = (Get-FileHash -LiteralPath $engineZip -Algorithm SHA256).Hash
    }
    $installedVersion = Join-Path $work 'fonster-version.json'
    $installState = Join-Path $work 'fonster-install.json'
    $versionMetadata | ConvertTo-Json | Set-Content -LiteralPath $installedVersion -Encoding utf8NoBOM
    @{ Current = $Version; Previous = $null } | ConvertTo-Json |
        Set-Content -LiteralPath $installState -Encoding utf8NoBOM

    $slot = "Fonster/versions/$Version/"
    $fullEntries = @{
        'Fonster/Fonster.exe' = (Join-Path $launcher 'Fonster.Launcher.exe')
        'Fonster/fonster-install.json' = $installState
        ($slot + 'fonster-version.json') = $installedVersion
    }
    foreach ($component in @($appEntries, $engineEntries)) {
        foreach ($name in $component.Keys) { $fullEntries.Add($slot + $name, $component[$name]) }
    }
    Write-Zip $fullZip $fullEntries
    $versionMetadata.Add('FullHash', (Get-FileHash -LiteralPath $fullZip -Algorithm SHA256).Hash)
    $versionMetadata | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $artifacts 'update.json') -Encoding utf8NoBOM

    [System.IO.Directory]::Move($artifacts, $finalOutput)
    Write-Host "Upload the four files in $finalOutput to a GitHub release tagged v$Version."
}
finally {
    $resolvedWork = (Resolve-Path -LiteralPath $work).ProviderPath
    $rootPrefix = [System.IO.Path]::TrimEndingDirectorySeparator($outputRoot) +
        [System.IO.Path]::DirectorySeparatorChar
    if ($resolvedWork.StartsWith($rootPrefix + '.fonster-release-', [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedWork -Recurse -Force
    }
}
