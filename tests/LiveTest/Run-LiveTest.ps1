# Runs the whole live test on Windows: Docker, a world with programmable blocks, Quasar, Magnetar, Monitor and the
# screenshot tour.
# Pass a livetest.py command to run one step, for example: .\Run-LiveTest.ps1 tour
param([Parameter(ValueFromRemainingArguments = $true)] [object[]] $Arguments)

$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'livetest.py'

$python = @('py', 'python') |
    Where-Object { Get-Command $_ -CommandType Application -ErrorAction Ignore } |
    Select-Object -First 1
if (-not $python) { throw 'Python is not installed or not on the PATH.' }
$start = @(if ($python -eq 'py') { '-3' }) + $script

if (-not $Arguments) { $Arguments = @('all') }

# PowerShell makes an array of runs,inside, and livetest.py takes the steps as one word with commas.
$words = @(foreach ($argument in $Arguments) { @($argument) -join ',' })

# When its caller redirects errors, Windows PowerShell makes an error of every line a program writes there, and Stop
# would end the run at the first one. The exit code says how it went.
try {
    $ErrorActionPreference = 'Continue'
    & $python @start @words
}
finally {
    $ErrorActionPreference = 'Stop'
}
exit $LASTEXITCODE
