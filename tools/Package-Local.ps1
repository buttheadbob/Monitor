<#
.SYNOPSIS
    Builds Monitor into a Quasar plugin package folder, the same shape Quasar installs from a hub.

.DESCRIPTION
    The build uses the arguments Quasar itself passes. Nothing is installed unless -Destination points at the
    package's folder inside Quasar's Plugins folder, and Quasar only picks a new package up after a restart.

    The package is built in a temporary folder and takes the place of the old one only when everything has built, so
    nothing from an older build is installed with it, and a build that fails leaves the old package where it was.
    To keep the swap from ever deleting anything else, a folder that isn't empty must already hold this package,
    or nothing is built.

.PARAMETER QuasarInstall
    The folder holding Agent\Magnetar.Protocol.dll, Quasar.Plugin.Abstractions.dll and Quasar.Ui.Abstractions.dll:
    Quasar's app folder.

.PARAMETER Destination
    The package folder to build into. The package's files go straight into it, so for Quasar it's
    <QuasarRoot>/Quasar/Plugins/senx.monitor, never the Plugins folder itself. Defaults to artifacts/senx.monitor in
    this repo.

.PARAMETER DS64
    The Dedicated Server's DedicatedServer64 folder, when the build can't find it by itself (see Setup.ps1).

.EXAMPLE
    ./tools/Package-Local.ps1 -QuasarInstall <QuasarRoot>/QuasarApp
    Builds to artifacts/senx.monitor in this repo.

.EXAMPLE
    ./tools/Package-Local.ps1 -QuasarInstall <QuasarRoot>/QuasarApp `
        -Destination <QuasarRoot>/Quasar/Plugins/senx.monitor
    Builds straight into Quasar's Plugins folder.
#>
[CmdletBinding()]
param(
    [string] $Destination,
    [Parameter(Mandatory)]
    [string] $QuasarInstall,
    [string] $DS64
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1 passes a path with a space and a trailing backslash to dotnet broken, because the backslash
# escapes the closing quote it adds. A drive's root keeps its backslash: it has no space.
function Get-Folder([string] $Folder) {
    $trimmed = $Folder.TrimEnd([char] '\', [char] '/')

    if ($trimmed.EndsWith(':')) {
        return $trimmed + '\'
    }

    return $trimmed
}

$repo = Split-Path -Parent $PSScriptRoot
if (-not $Destination) { $Destination = Join-Path $repo 'artifacts\senx.monitor' }

# Every folder is made absolute once, here. dotnet and .NET read a relative path from the process's folder, and the
# checks below from PowerShell's, which differ after a Set-Location, and an MSBuild property is read from the project's.
function Get-Absolute([string] $Folder) {
    return Get-Folder ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder))
}

$Destination = Get-Absolute $Destination
if ($DS64) { $DS64 = Get-Absolute $DS64 }
if ($QuasarInstall) { $QuasarInstall = Get-Absolute $QuasarInstall }

$protocol = Join-Path $QuasarInstall 'Agent\Magnetar.Protocol.dll'
$abstractions = Join-Path $QuasarInstall 'Quasar.Plugin.Abstractions.dll'
$uiAbstractions = Join-Path $QuasarInstall 'Quasar.Ui.Abstractions.dll'

foreach ($required in $protocol, $abstractions, $uiAbstractions) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Not found: $required. Set -QuasarInstall to your Quasar install."
    }
}

# Quasar installs every file in here, and deploys the companion's to the servers, so nothing can be left from an older
# build. Only a folder that already holds this package is emptied, so a wrong -Destination can't delete anything else.
if (Test-Path -LiteralPath $Destination -PathType Leaf) {
    throw "'$Destination' is a file. Give the package folder with -Destination."
}

# A link would take what is deleted from the folder it points to, which is not the one that was named.
$destinationItem = Get-Item -LiteralPath $Destination -Force -ErrorAction SilentlyContinue

if ($destinationItem -and ($destinationItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
    throw "'$Destination' is a link to another folder, so nothing was built. Give the package folder itself."
}

# This repository holds a quasar-plugin.json of its own, so the manifest alone can't tell a package folder from the
# source. The repository, and any folder it sits in, is never a package folder.
$paths = $ExecutionContext.SessionState.Path
$resolvedDestination = $paths.GetUnresolvedProviderPathFromPSPath($Destination).TrimEnd('\', '/')
$resolvedRepo = $paths.GetUnresolvedProviderPathFromPSPath($repo).TrimEnd('\', '/')
$separator = [System.IO.Path]::DirectorySeparatorChar
$comparison = [System.StringComparison]::OrdinalIgnoreCase
$holdsRepo = $resolvedRepo.StartsWith($resolvedDestination + $separator, $comparison)

if ($resolvedRepo -ieq $resolvedDestination -or $holdsRepo) {
    throw ("'$Destination' is this repository, or a folder that holds it, so nothing was built. " +
        'Give the package folder with -Destination.')
}

$old = @()

if (Test-Path -LiteralPath $Destination) {
    $old = @(Get-ChildItem -LiteralPath $Destination -Force)
    $manifest = Join-Path $Destination 'quasar-plugin.json'
    $ours = $false

    # The manifest names the package, and the built adapter is what only a package folder holds.
    $adapter = Join-Path $Destination 'SenX.Monitor.Quasar.dll'
    $hasManifest = Test-Path -LiteralPath $manifest -PathType Leaf
    $hasAdapter = Test-Path -LiteralPath $adapter -PathType Leaf

    if ($hasManifest -and $hasAdapter) {
        try {
            $ours = (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).id -eq 'senx.monitor'
        }
        catch {
            $ours = $false
        }
    }

    if ($old.Count -gt 0 -and -not $ours) {
        throw ("'$Destination' isn't empty and doesn't hold this package, so nothing was built. " +
            "Give an empty folder, or the senx.monitor folder in Quasar's Plugins folder.")
    }
}

# The package is built in a folder of its own, and takes the old one's place only once it has built, so a build that
# fails leaves the installed package as it was.
$final = $Destination
$Destination = Join-Path ([System.IO.Path]::GetTempPath()) ('senx-monitor-package-' + [guid]::NewGuid().ToString('N'))
$companionOutput = Join-Path $Destination '.quasar\companions\senx.monitor'

try {
    $adapterArgs = @(
        'build', (Join-Path $repo 'src\SenX.Monitor.Quasar\SenX.Monitor.Quasar.csproj'),
        '-c', 'Release', '-v:minimal', '-o', $Destination,
        "-p:QuasarPluginAbstractionsAssembly=$abstractions",
        "-p:QuasarUiAbstractionsAssembly=$uiAbstractions"
    )

    $companionArgs = @(
        'build', (Join-Path $repo 'src\SenX.Monitor.QuasarCompanion\SenX.Monitor.QuasarCompanion.csproj'),
        '-c', 'Release', '-v:minimal', '-o', $companionOutput,
        '-p:Platform=x64', '-p:CopyLocalLockFileAssemblies=true',
        "-p:MagnetarProtocolAssembly=$protocol"
    )

    if ($DS64) { $companionArgs += "-p:DS64=$DS64" }

    & dotnet @adapterArgs
    if ($LASTEXITCODE -ne 0) { throw 'The Quasar adapter failed to build.' }

    & dotnet @companionArgs
    if ($LASTEXITCODE -ne 0) { throw 'The Magnetar companion failed to build.' }

    $null = [System.IO.Directory]::CreateDirectory($Destination)
    $sourceManifest = Join-Path $repo 'quasar-plugin.json'
    Copy-Item -LiteralPath $sourceManifest -Destination (Join-Path $Destination 'quasar-plugin.json') -Force

    # A hub install keeps the whole repository, LICENSE with it, so this package carries it too. uPlot's licence
    # comes with the static files below.
    $license = Join-Path $repo 'LICENSE'
    Copy-Item -LiteralPath $license -Destination (Join-Path $Destination 'LICENSE') -Force

    # Every path is read as written: only the last step of the source is a wildcard, so the repo's own folder name is
    # escaped.
    $assets = Join-Path $Destination 'src\SenX.Monitor\wwwroot'
    $null = [System.IO.Directory]::CreateDirectory($assets)
    $escapedRepo = [System.Management.Automation.WildcardPattern]::Escape($repo)
    $assetSource = Join-Path $escapedRepo 'src\SenX.Monitor\wwwroot\*'
    Copy-Item -Path $assetSource -Destination $assets -Recurse -Force

    $null = [System.IO.Directory]::CreateDirectory($final)

    # The old package is moved aside, not deleted, until the new one is in, so a copy that fails puts it back. It goes
    # beside its own folder, because a move on one drive is a rename, which happens whole or not at all. MoveTo is only
    # ever that for a folder, where Move-Item falls back to copying file by file. It sits one folder down there, where
    # Quasar doesn't look for a plugin, so what is left behind is never loaded as one.
    $aside = $final + '-old-' + [guid]::NewGuid().ToString('N')
    $kept = Join-Path $aside 'package'
    if ($old.Count -gt 0) { $null = [System.IO.Directory]::CreateDirectory($kept) }
    $built = @(Get-ChildItem -LiteralPath $Destination -Force)
    $movedAside = @()
    $copiedIn = @()

    try {
        foreach ($item in $old) {
            $name = $item.Name
            $item.MoveTo((Join-Path $kept $name))
            $movedAside += $name
        }

        foreach ($item in $built) {
            # Noted first, because a copy can fail with part of it there already. The build folder can be on another
            # drive, where Windows PowerShell can't move a folder to.
            $copiedIn += $item.Name
            Copy-Item -LiteralPath $item.FullName -Destination $final -Recurse -Force
        }
    }
    catch {
        $problem = $_

        try {
            # Only what this run put there. An old file that couldn't be moved aside has the same name as a new one.
            foreach ($name in $copiedIn) {
                $put = Join-Path $final $name
                if (Test-Path -LiteralPath $put) { Remove-Item -LiteralPath $put -Recurse -Force }
            }

            foreach ($name in $movedAside) {
                (Get-Item -LiteralPath (Join-Path $kept $name) -Force).MoveTo((Join-Path $final $name))
            }

            # Not recursive, so it fails if anything of the old package is still there.
            if ($old.Count -gt 0) {
                [System.IO.Directory]::Delete($kept)
                [System.IO.Directory]::Delete($aside)
            }
        }
        catch {
            throw ("The new package couldn't be put in '$final': $problem The old one couldn't all be put back: $_ " +
                "What is left of it is in '$kept'.")
        }

        throw $problem
    }

    # The new package is in by now, so an old file that something still has open is no failure.
    if (Test-Path -LiteralPath $aside) {
        try {
            Remove-Item -LiteralPath $aside -Recurse -Force
        }
        catch {
            Write-Warning "What is left of the old package couldn't be deleted. Delete '$aside' yourself: $_"
        }
    }

    Write-Output -InputObject "Package ready: $final"
}
finally {
    if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Recurse -Force }
}
