# Dot-source this file in a Windows PowerShell session before verification.
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'This environment entry point is for Windows.'
}
# SSH services can retain an old PATH after a user-scoped tool installation.
# Refresh it without dropping paths supplied by a developer command prompt.
$pumaPaths = ([Environment]::GetEnvironmentVariable('Path', 'User') + ';' +
    [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + $env:Path) -split ';'
$env:Path = ($pumaPaths | Where-Object { $_ } | Select-Object -Unique) -join ';'
$env:PYTHONUTF8 = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
Remove-Variable pumaPaths
