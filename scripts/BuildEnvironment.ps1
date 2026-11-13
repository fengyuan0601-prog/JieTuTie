function Set-JieTuTieBuildEnvironment {
    $env:DOTNET_CLI_HOME='E:\CHATGPT\.dotnet-home'
    $env:NUGET_PACKAGES='E:\CHATGPT\.nuget\packages'
    $env:NUGET_HTTP_CACHE_PATH='E:\CHATGPT\.nuget\http-cache'
    $env:NUGET_PLUGINS_CACHE_PATH='E:\CHATGPT\.nuget\plugins-cache'
    $env:NUGET_SCRATCH='E:\Codex\Temp\NuGetScratch'
    $env:TEMP='E:\Codex\Temp';$env:TMP=$env:TEMP
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1';$env:DOTNET_NOLOGO='1';$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
    New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME,$env:NUGET_PACKAGES,$env:NUGET_HTTP_CACHE_PATH,$env:NUGET_PLUGINS_CACHE_PATH,$env:NUGET_SCRATCH,$env:TEMP | Out-Null
}
