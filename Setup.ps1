<#
.SYNOPSIS
    One time setup for a fresh clone. Run it before opening the solution.

.DESCRIPTION
    Makes a junction in the repository folder, which Directory.Build.props finds by itself: GameBinaries, to the
    Dedicated Server's DedicatedServer64 folder. With a Torch folder it also makes TorchBinaries, to that folder, which
    only Monitor.Torch.slnx needs. Torch isn't supported, so leave it out unless you build the Torch plugin.
    A junction that is already there is replaced. To use other paths, put them in Directory.Build.props.user,
    which wins over these.

    Every folder is checked before any junction is made: the game folder must hold Sandbox.Game.dll and the Torch folder
    Torch.dll, the files the build looks for. On a failure it says why and exits with code 1.

    With -WhatIf it checks the folders and says which junctions it would make, and makes none. With -Confirm it asks
    before each junction.

.PARAMETER GameDirectory
    The folder holding SpaceEngineersDedicated.exe. Inside Torch, that's the DedicatedServer64 folder.
    Asked for when it isn't given. Quotes around a pasted folder are fine.

.PARAMETER TorchDirectory
    The folder holding Torch.Server.exe. Only Monitor.Torch.slnx needs it. When no folder is given at all it's asked
    for, and an empty answer skips it. Otherwise it's skipped unless given.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Setup.ps1
    Asks for the folders, then makes the junctions, and waits for Enter before closing.

.EXAMPLE
    .\Setup.ps1 -GameDirectory D:\DedicatedServer\DedicatedServer64
    Makes GameBinaries without asking, for building Monitor.slnx.

.EXAMPLE
    .\Setup.ps1 -GameDirectory D:\Torch\DedicatedServer64 -TorchDirectory D:\Torch
    Makes both junctions without asking.

.EXAMPLE
    .\Setup.ps1 -GameDirectory D:\Torch\DedicatedServer64 -TorchDirectory D:\Torch -WhatIf
    Checks both folders and says which junctions it would make, without making them.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $GameDirectory,
    [string] $TorchDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# A window opened by "Run with PowerShell" closes as soon as this ends, so only then does it ask and wait for Enter. A
# tool, a CI job or anyone who passed a folder gets no prompt.
$noPromptSwitch = [Environment]::GetCommandLineArgs() | Where-Object { $_ -like '-NonI*' }
$canAsk = [Environment]::UserInteractive -and -not $noPromptSwitch
# Only the folders count: -WhatIf, -Confirm or -Verbose alone still asks for both and waits at the end.
$folderGiven = $PSBoundParameters.ContainsKey('GameDirectory') -or $PSBoundParameters.ContainsKey('TorchDirectory')
$askAll = $canAsk -and -not $folderGiven

# Explorer's "Copy as path" puts quotes round a folder, and a pasted answer can carry spaces.
function Get-Folder([string] $Folder) {
    if (-not $Folder) {
        return $Folder
    }

    return $Folder.Trim().Trim('"').Trim()
}

# Windows PowerShell 5.1 reads a junction's target as a wildcard, so a folder with [ or ] in its name isn't found
# there. Escaped, it's read as written. PowerShell 7 reads it as written already.
function Get-JunctionTarget([string] $Folder) {
    if ($PSVersionTable.PSVersion.Major -lt 6) {
        return [System.Management.Automation.WildcardPattern]::Escape($Folder)
    }

    return $Folder
}

$made = @()
$name = $null

# Every way setup can fail throws its reason, and the catch at the end says it and exits with code 1.
try {
    if (-not $GameDirectory) {
        if (-not $canAsk) {
            throw 'Give the Dedicated Server folder with -GameDirectory, because there is no prompt to ask with here.'
        }

        $question = 'Folder containing SpaceEngineersDedicated.exe (inside Torch: the DedicatedServer64 folder)'
        $GameDirectory = Read-Host -Prompt $question
    }

    $GameDirectory = Get-Folder $GameDirectory

    if (-not $TorchDirectory -and $askAll) {
        $question = 'Folder containing Torch.Server.exe, only to build the Torch plugin (leave empty to skip)'
        $TorchDirectory = Read-Host -Prompt $question
    }

    $TorchDirectory = Get-Folder $TorchDirectory

    if (-not $GameDirectory) {
        throw 'No Dedicated Server folder was given, so nothing was set up.'
    }

    $links = [ordered]@{ GameBinaries = $GameDirectory }

    # The file Directory.Build.props looks for in each junction. Without it the build doesn't use the junction.
    $needs = @{
        GameBinaries  = 'Sandbox.Game.dll'
        TorchBinaries = 'Torch.dll'
    }

    $notGame = 'so it isn''t the Dedicated Server''s DedicatedServer64 folder.'
    $wrongFolder = @{
        GameBinaries  = $notGame + ' If it''s Torch''s folder, give its DedicatedServer64 folder.'
        TorchBinaries = 'so it isn''t the folder holding Torch.Server.exe.'
    }

    if ($TorchDirectory) {
        $links.TorchBinaries = $TorchDirectory
    }

    # Checked before any junction is made, so a wrong folder leaves nothing half done.
    foreach ($name in $links.Keys) {
        if (-not (Test-Path -LiteralPath $links[$name] -PathType Container)) {
            throw ("There is no folder at '" + $links[$name] + "', so nothing was set up.")
        }

        $file = Join-Path -Path $links[$name] -ChildPath $needs[$name]

        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
            $why = $needs[$name] + ', ' + $wrongFolder[$name]
            throw ("'" + $links[$name] + "' doesn't hold " + $why + ' Nothing was set up.')
        }
    }

    foreach ($name in $links.Keys) {
        $link = Join-Path -Path $PSScriptRoot -ChildPath $name

        # -WhatIf says what would be made and makes nothing. -Confirm asks before each junction.
        if (-not $PSCmdlet.ShouldProcess($link, 'Make a junction to ' + $links[$name])) {
            continue
        }

        try {
            # Only the junction itself goes, never what it points to. A real folder that isn't empty stays, and stops
            # this.
            if (Test-Path -LiteralPath $link) {
                [System.IO.Directory]::Delete($link)
            }

            # Already confirmed above, so New-Item doesn't ask again.
            $target = Get-JunctionTarget $links[$name]
            $null = New-Item -ItemType Junction -Path $link -Target $target -WhatIf:$false -Confirm:$false
        }
        catch {
            $done = 'none'

            if ($made.Count -gt 0) {
                $done = $made -join ', '
            }

            $reason = $_.Exception.Message
            throw ('Making the ' + $name + ' junction failed: ' + $reason + ' Junctions made: ' + $done + '.')
        }

        $made += $name
    }
}
catch {
    Write-Output -InputObject $_.Exception.Message

    if ($askAll) {
        $null = Read-Host -Prompt 'Press Enter to close'
    }

    exit 1
}

if ($made.Count -lt $links.Count) {
    Write-Output -InputObject ('Junctions made: ' + $made.Count + ' of ' + $links.Count + '.')
}
elseif ($links.Contains('TorchBinaries')) {
    Write-Output -InputObject 'Done! You can now open Monitor.slnx or Monitor.Torch.slnx.'
}
else {
    $done = 'Done! You can now open Monitor.slnx. Run this again with a Torch folder to build Monitor.Torch.slnx.'
    Write-Output -InputObject $done
}

if ($askAll) {
    $null = Read-Host -Prompt 'Press Enter to close'
}
