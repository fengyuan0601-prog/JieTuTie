#requires -Version 7.0
param([string]$Dotnet='E:\Codex\Programs\dotnet\dotnet.exe')
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\scripts\BuildEnvironment.ps1')
$keys=@('DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','NUGET_PLUGINS_CACHE_PATH','NUGET_SCRATCH','TEMP','TMP','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO','DOTNET_SKIP_FIRST_TIME_EXPERIENCE')
$previous=@{};foreach($key in $keys){$previous[$key]=[Environment]::GetEnvironmentVariable($key,'Process')}
$userProfileBefore=$env:USERPROFILE;$userHomeBefore=$HOME;$checks=0
function Check-Environment([bool]$value,[string]$label){if(!$value){throw $label};$script:checks++;Write-Host ('PASS '+$label)}
try{
    # Sentinel configuration only: no directory or file is created on C:.
    $env:NUGET_HTTP_CACHE_PATH='C:\must-not-be-used\http';$env:NUGET_PLUGINS_CACHE_PATH='C:\must-not-be-used\plugins'
    Set-JieTuTieBuildEnvironment
    $paths=@('DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','NUGET_PLUGINS_CACHE_PATH','NUGET_SCRATCH','TEMP','TMP')|ForEach-Object {[Environment]::GetEnvironmentVariable($_,'Process')}
    Check-Environment (@($paths|Where-Object {!$_.StartsWith('E:\',[StringComparison]::OrdinalIgnoreCase)}).Count -eq 0) 'all configured build and NuGet storage paths resolve to E:'
    $output=@(& $Dotnet nuget locals all --list);if($LASTEXITCODE -ne 0){throw 'NuGet cache inventory failed'}
    foreach($name in @('http-cache','global-packages','temp','plugins-cache')){$line=@($output|Where-Object {$_.StartsWith($name+':',[StringComparison]::Ordinal)});Check-Environment ($line.Count -eq 1 -and $line[0].Substring($name.Length+1).Trim().StartsWith('E:\',[StringComparison]::OrdinalIgnoreCase)) ('actual NuGet '+$name+' inventory uses E:')}
    Check-Environment ($env:USERPROFILE -eq $userProfileBefore -and $HOME -eq $userHomeBefore) 'build setup leaves system user profile and PowerShell HOME unchanged'
    Write-Host "Build environment: $checks checks passed; cache paths queried only, no cache deletion or package installation."
}finally{foreach($key in $keys){[Environment]::SetEnvironmentVariable($key,$previous[$key],'Process')}}
