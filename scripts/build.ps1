#requires -Version 7.0
param(
    [string]$Dotnet = 'E:\Codex\Programs\dotnet\dotnet.exe',
    [string]$Nsis = 'E:\Codex\Programs\LocalMedia-NSIS\makensis.exe',
    [string]$Version = '0.6.0-preview.49',
    [switch]$SkipTests,
    [switch]$SyntheticOnly,
    [switch]$DesktopValidation,
    [switch]$SkipInstaller,
    [switch]$UpdateLock
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'DistributionSafety.ps1')
. (Join-Path $PSScriptRoot 'ReleaseSafety.ps1')
. (Join-Path $PSScriptRoot 'TestScope.ps1')
$platformMode=Get-PlatformTestMode -SyntheticOnly:$SyntheticOnly -DesktopValidation:$DesktopValidation -SkipTests:$SkipTests
. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
Set-JieTuTieBuildEnvironment
$distRoot = Join-Path $projectRoot 'dist'
$tempRoot = 'E:\Codex\Temp'
New-Item -ItemType Directory -Force -Path $tempRoot,$distRoot,$env:DOTNET_CLI_HOME,$env:NUGET_PACKAGES | Out-Null
if ($Version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw '版本号格式不合法。' }
Assert-ReleaseUnchanged -Root $distRoot -Version $Version -IncludeInstaller:(!$SkipInstaller)
if (!(Test-Path -LiteralPath $Dotnet)) { throw "没有找到 .NET SDK：$Dotnet。安装 SDK 10.0.402 到 E:，或使用 -Dotnet 指定位置。" }
$stage = Join-Path $tempRoot ('JieTuTie-build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage 'publish'
$stageArtifacts=Join-Path $stage 'artifacts'
New-Item -ItemType Directory -Force -Path $publish,$stageArtifacts | Out-Null
function Invoke-Dotnet([string[]]$Arguments) {
    & $Dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet 命令失败，退出码 $LASTEXITCODE。" }
}
Push-Location $projectRoot
try {
    $actualSdk = (& $Dotnet --version).Trim()
    if ($actualSdk -ne '10.0.402') { throw "global.json 需要 SDK 10.0.402，实际为 $actualSdk。" }
    $app = Join-Path $projectRoot 'src\JieTuTie.App\JieTuTie.App.csproj'
    $publishLock = Join-Path (Split-Path -Parent $app) 'packages.win-x64.lock.json'
    $restoreArguments = @('restore',$app,'-r','win-x64','-p:SelfContained=true','-p:RuntimeFrameworkVersion=10.0.13',"-p:NuGetLockFilePath=$publishLock")
    if (!$UpdateLock) { $restoreArguments += '--locked-mode' }
    if (!$SkipTests) {
        & (Join-Path $projectRoot 'tests\BuildScopeSmoke.ps1')
        & (Join-Path $projectRoot 'tests\BuildEnvironmentSmoke.ps1') -Dotnet $Dotnet
        & (Join-Path $projectRoot 'tests\PackagingSmoke.ps1')
        & (Join-Path $projectRoot 'tests\ReleaseSafetySmoke.ps1')
        & (Join-Path $projectRoot 'tests\SourceRebuildSmoke.ps1')
        if (!$SkipInstaller) { & (Join-Path $projectRoot 'tests\InstallerOwnershipSmoke.ps1') -Nsis $Nsis }
        Invoke-Dotnet @('run','--project',(Join-Path $projectRoot 'tests\JieTuTie.Tests\JieTuTie.Tests.csproj'),'-c','Release')
        $platformArgs = @('run','--project',(Join-Path $projectRoot 'tests\PlatformSmoke\PlatformSmoke.csproj'),'-c','Release')
        $platformArgs += @('--',$platformMode)
        Invoke-Dotnet $platformArgs
        foreach ($testName in @('OcrSmoke','JieTuTie.IntegrationTests')) {
            $testProject = Join-Path $projectRoot "tests\$testName\$testName.csproj"
            if (Test-Path -LiteralPath $testProject) { Invoke-Dotnet @('run','--project',$testProject,'-c','Release') }
        }
    }
    # Integration projects reference the app and may restore without a RID; restore the publish target last.
    Invoke-Dotnet $restoreArguments
    if ($UpdateLock) { Invoke-Dotnet ($restoreArguments + @('--locked-mode')) }
    $runtimeLicenseFolder = Join-Path $projectRoot 'licenses\Runtime'
    New-Item -ItemType Directory -Force -Path $runtimeLicenseFolder | Out-Null
    foreach ($entry in @(
        @('microsoft.netcore.app.runtime.win-x64','LICENSE.TXT'),
        @('microsoft.netcore.app.runtime.win-x64','THIRD-PARTY-NOTICES.TXT'),
        @('microsoft.windowsdesktop.app.runtime.win-x64','LICENSE')
    )) {
        $licenseSource = Join-Path $env:NUGET_PACKAGES ($entry[0] + '\10.0.13\' + $entry[1])
        if (!(Test-Path -LiteralPath $licenseSource)) { throw "运行时许可证缺失：$licenseSource" }
        Copy-Item -LiteralPath $licenseSource -Destination (Join-Path $runtimeLicenseFolder ($entry[0] + '-10.0.13-' + $entry[1]))
    }
    Invoke-Dotnet @('publish',$app,'-c','Release','-r','win-x64','--self-contained','true','--no-restore','-o',$publish,"-p:Version=$Version",'-p:RuntimeFrameworkVersion=10.0.13','-p:PublishSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false')
    if (!(Test-Path -LiteralPath (Join-Path $publish 'JieTuTie.exe'))) { throw '发布输出缺少 JieTuTie.exe。' }
    foreach ($name in @('LICENSE','LICENSE-ASSETS.txt','README.md','DEPENDENCIES.md','THIRD_PARTY_NOTICES.md')) {
        $source = Join-Path $projectRoot $name
        if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination $publish }
    }
    foreach ($name in @('licenses','docs')) { if (Test-Path -LiteralPath (Join-Path $projectRoot $name)) { Copy-Item -LiteralPath (Join-Path $projectRoot $name) -Destination $publish -Recurse } }
    foreach ($modelRecord in @('models.lock.json','rapidocr-registry-v3.10.0.yaml')) {
        $recordSource = Join-Path $projectRoot ('models\' + $modelRecord)
        if (!(Test-Path -LiteralPath $recordSource)) { throw "OCR 模型溯源记录缺失：$recordSource" }
        Copy-Item -LiteralPath $recordSource -Destination (Join-Path $publish ('models\' + $modelRecord))
    }
    '截图贴便携模式：配置位于本目录下的 data 文件夹。' | Set-Content -LiteralPath (Join-Path $publish 'portable.mode') -Encoding utf8
    '{"generatedBy":"JieTuTie build.ps1","doNotInstallHere":true}' | Set-Content -LiteralPath (Join-Path $publish '.distribution-folder') -Encoding utf8
    $buildInfo = [ordered]@{ product='截图贴'; version=$Version; target='win-x64'; sdk=$actualSdk; runtime='10.0.13'; selfContained=$true; buildUtc=[DateTime]::UtcNow.ToString('o'); signing='unsigned'; maturity='preview'; testsSkipped=[bool]$SkipTests; platformSyntheticOnly=($platformMode -eq '--synthetic') }
    $buildInfo.buildStorage=[ordered]@{scope='process environment';cliHome=$env:DOTNET_CLI_HOME;globalPackages=$env:NUGET_PACKAGES;httpCache=$env:NUGET_HTTP_CACHE_PATH;pluginsCache=$env:NUGET_PLUGINS_CACHE_PATH;scratch=$env:NUGET_SCRATCH;temp=$env:TEMP}
    $buildInfo | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $publish 'BUILD_INFO.json') -Encoding utf8
    $packageFiles = Get-ChildItem -LiteralPath $publish -File -Recurse | Sort-Object FullName
    $hashLines = foreach ($file in $packageFiles) { '{0}  {1}' -f (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(),([IO.Path]::GetRelativePath($publish,$file.FullName).Replace('\','/')) }
    $hashLines | Set-Content -LiteralPath (Join-Path $publish 'PACKAGE_SHA256SUMS.txt') -Encoding ascii
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $portableZip = Join-Path $stageArtifacts "JieTuTie-$Version-win-x64-portable.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($publish,$portableZip,[IO.Compression.CompressionLevel]::Optimal,$false)
    if (!$SkipInstaller) {
        if (!(Test-Path -LiteralPath $Nsis)) { throw "没有找到 NSIS：$Nsis。可使用 -SkipInstaller 仅生成便携包。" }
        $uninstallInclude = Join-Path $stage 'uninstall-files.nsh'
        $deleteLines = foreach ($file in (Get-ChildItem -LiteralPath $publish -File -Recurse)) {
            $relative = [IO.Path]::GetRelativePath($publish,$file.FullName).Replace('$','$$')
            'Delete "$INSTDIR\' + $relative + '"'
        }
        $removeDirectories = foreach ($directory in (Get-ChildItem -LiteralPath $publish -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending)) {
            $relative = [IO.Path]::GetRelativePath($publish,$directory.FullName).Replace('$','$$')
            'RMDir "$INSTDIR\' + $relative + '"'
        }
        @($deleteLines) + @($removeDirectories) | Set-Content -LiteralPath $uninstallInclude -Encoding utf8
        $installer = Join-Path $stageArtifacts "JieTuTie-$Version-win-x64-setup.exe"
        $numericVersion=($Version -split '-')[0]+'.0'
        & $Nsis '/V2' '/INPUTCHARSET' 'UTF8' "/DAPP_VERSION=$Version" "/DAPP_NUMERIC_VERSION=$numericVersion" "/DPUBLISH_DIR=$publish" "/DAPP_OUTPUT=$installer" "/DUNINSTALL_FILES=$uninstallInclude" (Join-Path $projectRoot 'installer\JieTuTie.nsi')
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $installer)) { throw 'NSIS 安装包构建失败。' }
    }
    $sourceStage = Join-Path $stage 'source\JieTuTie'
    New-Item -ItemType Directory -Force -Path $sourceStage | Out-Null
    foreach ($file in (Get-ChildItem -LiteralPath $projectRoot -File -Recurse -Force)) {
        $relative = [IO.Path]::GetRelativePath($projectRoot,$file.FullName)
        if ($relative -match '(^|[\\/])(bin|obj|dist|data|\.git|\.vs)([\\/]|$)') { continue }
        $target = Join-Path $sourceStage $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
    $sourceZip = Join-Path $stageArtifacts "JieTuTie-$Version-source.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory((Split-Path -Parent $sourceStage),$sourceZip,[IO.Compression.CompressionLevel]::Optimal,$false)
    Publish-Release -Root $distRoot -Stage $stage -Publish $publish -Version $Version -IncludeInstaller:(!$SkipInstaller)
    Write-Host "发行文件：$distRoot"
    Write-Host "编译暂存：$stage（保留供排查，不含实际用户截图）"
} finally { Pop-Location }







