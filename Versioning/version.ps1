# Run by build.ps1 before every build. Increments the build number (fourth part) of the version in
# AssemblyVersion.cs, which the Torch, Magnetar and Quasar builds all compile, and copies it everywhere else a version
# is written: the Torch manifest, the Quasar plugin manifest (quasar-plugin.json), the sample plugin's manifest and the
# copy of it in the wiki, the live test's probe plugin, and the changelog's heading for this release. So every build
# carries the same version.
# MagnetarHub compiles this folder too: it is listed in Monitor.xml's SourceDirectories.
# To start a new release, edit the first three parts in AssemblyVersion.cs by hand (for example 0.2.0.0).
# Every file is read and its new text worked out before any is written, and any failure ends with exit code 1,
# so a build never runs with versions that disagree.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

try {
    $versionFile = "$PSScriptRoot/AssemblyVersion.cs"
    $versionPattern = 'AssemblyVersion\("([0-9]+)\.([0-9]+)\.([0-9]+)\.([0-9]+)"\)'

    $match = [regex]::Match([System.IO.File]::ReadAllText($versionFile), $versionPattern)
    if (-not $match.Success) { throw "Could not read the version from $versionFile" }
    $major = [int]$match.Groups[1].Value
    $minor = [int]$match.Groups[2].Value
    $patch = [int]$match.Groups[3].Value
    $build = [int]$match.Groups[4].Value + 1

    $dotNetVersion = "$major.$minor.$patch.$build"
    $infoVersion = "v$dotNetVersion"

    $versionText = @"
using System.Reflection;

[assembly: AssemblyVersion("$dotNetVersion")]
[assembly: AssemblyFileVersion("$dotNetVersion")]
[assembly: AssemblyInformationalVersion("$infoVersion")]

"@

    # Where else the version stands. Each has to have it exactly once.
    $repo = Split-Path $PSScriptRoot
    $inManifest = '(?<=<Version>)[^<]*(?=</Version>)'
    $inJson = '(?<="version": ")[^"]*(?=")'
    $inCode = '(?<=AssemblyVersion\(")[^"]*(?="\))'
    $places = @(
        @{ Path = "$repo/src/SenX.Monitor.Torch/manifest.xml"; Pattern = $inManifest; Version = $infoVersion }
        @{ Path = "$repo/quasar-plugin.json"; Pattern = $inJson; Version = $dotNetVersion }
        @{ Path = "$repo/samples/ApiConsumer/quasar-plugin.json"; Pattern = $inJson; Version = $dotNetVersion }
        @{ Path = "$repo/docs/wiki/API.md"; Pattern = $inJson; Version = $dotNetVersion }
        @{ Path = "$repo/tests/LiveTest/probe/probe-src/LiveProbe.cs"; Pattern = $inCode; Version = $dotNetVersion }
    )
    $texts = @{ $versionFile = $versionText }

    foreach ($place in $places) {
        $text = [System.IO.File]::ReadAllText($place.Path)
        $count = [regex]::Matches($text, $place.Pattern).Count
        if ($count -ne 1) { throw "Expected one version in $($place.Path), and found $count" }
        $texts[$place.Path] = [regex]::Replace($text, $place.Pattern, $place.Version)
    }

    # Only this release's own heading, which is the first with its number: an earlier build of it can have one too. The
    # ones after it keep the version they came out with.
    $changelogPath = "$repo/CHANGELOG.md"
    $heading = "(?m)(?<=^## )$major\.$minor\.$patch(\.[0-9]+)?(?=\r?$)"
    $changelog = [System.IO.File]::ReadAllText($changelogPath)
    $texts[$changelogPath] = [regex]::new($heading).Replace($changelog, $dotNetVersion, 1)

    # Not a failure: a new release can be built before its changelog is written.
    if (-not [regex]::IsMatch($changelog, $heading)) {
        Write-Warning "CHANGELOG.md has no heading for $major.$minor.$patch, so no heading there got $dotNetVersion."
    }

    foreach ($path in $texts.Keys) { [System.IO.File]::WriteAllText($path, $texts[$path]) }

    Write-Output $infoVersion
}
catch {
    Write-Output "ERROR: $($_.Exception.Message)"
    exit 1
}
# Said outright, so a caller running this in its own PowerShell never reads an exit code left by an earlier command.
exit 0
