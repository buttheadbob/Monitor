# Runs every test that needs no server and no browser: the C# ones, the browser scripts' and the live test tool's own.
# Build first. Torch's tests run on Windows only, and only when -Torch is given, because they need Torch's files.
#
#   pwsh tests/Test-All.ps1
#   pwsh tests/Test-All.ps1 -Torch
param(
    [string]$Configuration = 'Release',
    [switch]$Torch
)

$ErrorActionPreference = 'Stop'
$failed = [System.Collections.Generic.List[string]]::new()

function Invoke-Test {
    param([string]$Name, [string]$Program, [string[]]$Arguments)

    Write-Output ''
    Write-Output "===== $Name ====="
    if (-not (Get-Command $Program -CommandType Application -ErrorAction Ignore)) {
        Write-Output "$Program isn't installed, so these did not run."
        $failed.Add("$Name (did not run)")
        return
    }

    # When the caller redirects errors, Windows PowerShell makes an error of every line a program writes there, and Stop
    # would end the run at the first one. The exit code says how it went.
    try {
        $ErrorActionPreference = 'Continue'
        & $Program @Arguments
    }
    finally {
        $ErrorActionPreference = 'Stop'
    }
    if ($LASTEXITCODE -ne 0) { $failed.Add($Name) }
}

# Node passes when a pattern matches no file, so the files are looked for here and given to it by name.
function Invoke-NodeTest {
    param([string]$Name, [string]$Folder)

    $files = @(Get-ChildItem -Path $Folder -Filter '*.test.mjs' -File -ErrorAction Ignore | Sort-Object -Property Name)
    if ($files.Count -eq 0) {
        Write-Output ''
        Write-Output "===== $Name ====="
        Write-Output "There is no *.test.mjs file in $Folder."
        $failed.Add("$Name (no tests found)")
        return
    }

    Invoke-Test -Name $Name -Program 'node' -Arguments (@('--test') + $files.FullName)
}

# The caller's shell goes back to its own folder afterwards.
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $solutions = @('Monitor.slnx')
    if ($Torch) { $solutions += 'Monitor.Torch.slnx' }
    foreach ($solution in $solutions) {
        $arguments = @('test', $solution, '-c', $Configuration, '--no-build', '-nologo')
        Invoke-Test -Name $solution -Program 'dotnet' -Arguments $arguments
    }

    Invoke-NodeTest -Name 'Browser scripts' -Folder 'tests/PageScripts'
    Invoke-NodeTest -Name 'Live test rules' -Folder 'tests/LiveTest/tour'
    Invoke-Test -Name 'Live test tool' -Program 'pytest' -Arguments @('-q', 'tests/LiveTest')
}
finally {
    Pop-Location
}

Write-Output ''
if ($failed.Count -gt 0) {
    Write-Output "FAILED: $($failed -join ', ')"
    exit 1
}

Write-Output 'All tests passed.'
