# Runs the whole live test on Windows: Docker, a world with programmable blocks, Quasar, Magnetar, Monitor and the screenshot tour.
# Pass a livetest.py command to run one step, for example: .\Run-LiveTest.ps1 tour
param([Parameter(ValueFromRemainingArguments = $true)] [string[]] $Arguments)

$ErrorActionPreference = 'Stop'
$py = (Get-Command py -ErrorAction SilentlyContinue)
$script = Join-Path $PSScriptRoot 'livetest.py'

if (-not $Arguments) { $Arguments = @('all') }

if ($py) { & py -3 $script @Arguments } else { & python $script @Arguments }
exit $LASTEXITCODE
