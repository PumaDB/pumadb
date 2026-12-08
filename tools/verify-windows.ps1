param(
    [ValidateSet('build', 'test', 'smoke', 'aot', 'benchmark', 'benchmark-smoke', 'profile', 'all')]
    [string] $Job = 'test'
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
. "$PSScriptRoot\windows\enter-env.ps1"
# Python owns subprocess logging/exit-code handling; Windows PowerShell 5.1
# otherwise turns native stderr into terminating NativeCommandError records.
$ErrorActionPreference = 'Continue'
python "$PSScriptRoot\verify-windows.py" $Job
exit $LASTEXITCODE
