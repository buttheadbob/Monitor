# Builds Monitor for Torch, Magnetar and the Quasar plugin. Every build raises the shared version first
# (Versioning/version.ps1), so all of them always carry the same number.
#
#   .\build.ps1                                       all of them, Release
#   .\build.ps1 torch                                 Torch only      -> artifacts\torch\Monitor.zip
#   .\build.ps1 magnetar                              Magnetar only   -> src\SenX.Monitor.Magnetar\bin\<config>
#   .\build.ps1 quasar -QuasarInstall <Quasar app>    Quasar plugin and its companion -> artifacts\senx.monitor
#   .\build.ps1 all debug                             all of them, Debug (the Torch zip and the Quasar package are
#                                                     made by Release builds only)
#
# The Torch build is a WPF build for .NET Framework 4.8, so it builds on Windows only. It finds Torch through
# TorchBinaries or TorchDir (Setup.ps1). Magnetar finds the Dedicated Server and PluginSdk.dll as
# the wiki's Build from source page says. The Quasar plugin is built by tools/Package-Local.ps1, which needs Quasar's app
# folder.
param(
    [string]$Target = 'all',
    [string]$Configuration = 'Release',
    [string]$QuasarInstall = $env:MONITOR_QUASAR_INSTALL
)

if ($Target -notin 'all', 'torch', 'magnetar', 'quasar') {
    Write-Output "Unknown target ""$Target"". Use: torch, magnetar, quasar or all."
    exit 2
}

if ($Configuration -notin 'Release', 'Debug') {
    Write-Output "Unknown configuration ""$Configuration"". Use: release or debug."
    exit 2
}

# A relative folder is the caller's, so it is made absolute before this script moves to its own. One that isn't there
# stops everything here, before the version is raised for a build that can't be finished.
if ($Target -in 'all', 'quasar' -and $Configuration -eq 'Release' -and $QuasarInstall) {
    $given = $QuasarInstall
    try {
        $QuasarInstall = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($given)
        $isThere = Test-Path -LiteralPath $QuasarInstall -PathType Container
    }
    catch {
        $isThere = $false
    }
    if (-not $isThere) {
        Write-Output "There is no folder ""$given"" (-QuasarInstall or MONITOR_QUASAR_INSTALL). Nothing was built."
        exit 2
    }
}

# The caller's shell goes back to its own folder afterwards.
Push-Location $PSScriptRoot
try {
    $failed = $false
    $onWindows = [System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT

    # What stops each requested build is worked out before the version step: a run that can build nothing it was asked
    # for never raises the version. Off Windows, Torch is only skipped when everything was asked for.
    $torchProblem = $null
    if ($Target -in 'all', 'torch' -and -not $onWindows) {
        $torchProblem = 'Skipped: the Torch build is a WPF build for .NET Framework, so it builds on Windows only.'
    }
    $quasarProblem = $null
    if ($Target -in 'all', 'quasar') {
        if (-not $QuasarInstall) {
            $quasarProblem = 'Skipped: needs -QuasarInstall <Quasar app folder> (or MONITOR_QUASAR_INSTALL).'
        }
        elseif ($Configuration -ne 'Release') {
            $quasarProblem = 'Skipped: tools/Package-Local.ps1 builds the Quasar package in Release only.'
        }
    }
    $canTorch = $Target -in 'all', 'torch' -and -not $torchProblem
    $canMagnetar = $Target -in 'all', 'magnetar'
    $canQuasar = $Target -in 'all', 'quasar' -and -not $quasarProblem
    $canBuild = $canTorch -or $canMagnetar -or $canQuasar

    if ($canBuild) {
        Write-Output ''
        Write-Output '===== Version ====='
        # In this same PowerShell, so it works however PowerShell is installed. Its exit only ends that script and
        # sets the exit code, and its StrictMode and error preference stay in its own scope.
        & (Join-Path $PSScriptRoot 'Versioning/version.ps1')
        if ($LASTEXITCODE -ne 0) {
            Write-Output 'ERROR: Versioning/version.ps1 failed.'
            $failed = $true
            $Target = 'none' # Nothing is built with a version that was not raised.
        }
    }
    else {
        Write-Output ''
        Write-Output 'Nothing that was asked for can be built here, so the version was not raised:'
    }

    if ($Target -in 'all', 'torch') {
        Write-Output ''
        Write-Output "===== Torch ($Configuration) ====="
        if ($torchProblem) {
            Write-Output $torchProblem
            if ($Target -eq 'torch') { $failed = $true }
        }
        else {
            $torchArgs = @(
                'build', 'src/SenX.Monitor.Torch/SenX.Monitor.Torch.csproj',
                '-c', $Configuration, '-v:m', '-nologo'
            )
            & dotnet @torchArgs
            if ($LASTEXITCODE -ne 0) {
                Write-Output 'Torch build FAILED.'
                $failed = $true
            }
            elseif ($Configuration -eq 'Release') {
                Write-Output "Torch build OK: $(Join-Path $PSScriptRoot 'artifacts/torch/Monitor.zip')"
            }
            else {
                Write-Output 'Torch build OK. The zip is made by Release builds only.'
            }
        }
    }

    if ($Target -in 'all', 'magnetar') {
        Write-Output ''
        Write-Output "===== Magnetar ($Configuration) ====="
        $magnetarArgs = @(
            'build', 'src/SenX.Monitor.Magnetar/SenX.Monitor.Magnetar.csproj',
            '-c', $Configuration, '-v:m', '-nologo'
        )
        & dotnet @magnetarArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Output 'Magnetar build FAILED.'
            $failed = $true
        }
        else {
            Write-Output "Magnetar build OK: $(Join-Path $PSScriptRoot "src/SenX.Monitor.Magnetar/bin/$Configuration")"
        }
    }

    if ($Target -in 'all', 'quasar') {
        Write-Output ''
        Write-Output "===== Quasar plugin ($Configuration) ====="
        if ($quasarProblem) {
            Write-Output $quasarProblem
            if ($Target -eq 'quasar') { $failed = $true }
        }
        else {
            # Its own failures throw, and the catch below reports them.
            & (Join-Path $PSScriptRoot 'tools/Package-Local.ps1') -QuasarInstall $QuasarInstall
            Write-Output "Quasar plugin build OK: $(Join-Path $PSScriptRoot 'artifacts/senx.monitor')"
        }
    }
}
catch {
    # A tool that is not installed, dotnet say, or a step that throws, stops the script here.
    Write-Output "ERROR: $($_.Exception.Message)"
    $failed = $true
}
finally {
    Pop-Location
}

Write-Output ''
if ($failed) {
    Write-Output '===== BUILD FAILED ====='
    exit 1
}
Write-Output '===== BUILD OK ====='
exit 0
