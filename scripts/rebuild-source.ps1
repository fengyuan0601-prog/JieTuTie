#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceZip,
    [Parameter(Mandatory)][string]$ExpectedSha256,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$ReferencePublish,
    [Parameter(Mandatory)][string]$Version,
    [string]$Dotnet='E:\Codex\Programs\dotnet\dotnet.exe'
)
$ErrorActionPreference='Stop';Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'DistributionSafety.ps1')
$destinationPath=[IO.Path]::GetFullPath($Destination)
if(!$destinationPath.StartsWith('E:\',[StringComparison]::OrdinalIgnoreCase)){throw '源码重建输出必须位于 E:。'}
if(Test-Path -LiteralPath $destinationPath){throw '源码重建目录已存在，请保留并使用新目录。'}
if($Version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$'){throw '重建版本格式无效。'}
$archivePath=[IO.Path]::GetFullPath($SourceZip);$referencePath=[IO.Path]::GetFullPath($ReferencePublish)
if($ExpectedSha256 -notmatch '^[a-fA-F0-9]{64}$' -or (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $ExpectedSha256){throw '源码 ZIP 校验不匹配，未解压或执行源码。'}
Assert-DistributionUnchanged -Path $referencePath
$info=Get-Content -LiteralPath (Join-Path $referencePath 'BUILD_INFO.json') -Raw|ConvertFrom-Json
if($info.version -ne $Version -or $info.sdk -ne '10.0.402' -or $info.runtime -ne '10.0.13' -or $info.target -ne 'win-x64'){throw '参考构建的版本或工具链不匹配。'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead($archivePath);$source=Join-Path $destinationPath 'JieTuTie';$prefix=$source.TrimEnd('\')+'\';$paths=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
try{
    foreach($entry in $archive.Entries){
        $name=$entry.FullName.Replace('\','/');if($name.TrimEnd('/') -eq 'JieTuTie'){continue}
        if(!$name.StartsWith('JieTuTie/',[StringComparison]::Ordinal) -or @($name.Split('/')|Where-Object {$_ -in @('.','..')}).Count){throw '源码 ZIP 路径无效，未解压。'}
        $path=[IO.Path]::GetFullPath((Join-Path $destinationPath $name.Replace('/','\')))
        if(!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$paths.Add($path.TrimEnd('\')) -or (($entry.ExternalAttributes -shr 16) -band 0xF000) -eq 0xA000 -or ($entry.ExternalAttributes -band 0x400)){throw '源码 ZIP 含重复或链接路径，未解压。'}
    }
    foreach($required in @('global.json','scripts\BuildEnvironment.ps1','src\JieTuTie.App\JieTuTie.App.csproj','src\JieTuTie.App\packages.win-x64.lock.json')){if(!$paths.Contains((Join-Path $source $required))){throw '源码 ZIP 缺少必需文件，未解压。'}}
}finally{$archive.Dispose()}
if(!(Test-Path -LiteralPath $Dotnet -PathType Leaf)){throw '没有找到指定的 .NET SDK；未执行源码。'}
New-Item -ItemType Directory -Path $destinationPath | Out-Null
Expand-Archive -LiteralPath $archivePath -DestinationPath $destinationPath
# Only the checksum-verified, freshly extracted project's environment helper is used.
. (Join-Path $source 'scripts\BuildEnvironment.ps1');Set-JieTuTieBuildEnvironment
$publish=Join-Path $destinationPath 'publish'
function Invoke-RebuildDotnet([string[]]$Arguments){& $Dotnet @Arguments;if($LASTEXITCODE -ne 0){throw "源码重建命令失败，退出码 $LASTEXITCODE。暂存保留于 $destinationPath"}}
Push-Location $source
try{
    $sdk=(& $Dotnet --version).Trim();if($LASTEXITCODE -ne 0 -or $sdk -ne '10.0.402'){throw '源码重建需要 SDK 10.0.402。'}
    $cacheInventory=@(& $Dotnet nuget locals all --list);if($LASTEXITCODE -ne 0 -or @($cacheInventory|Where-Object {$_ -match '^[a-z-]+:\s*E:\\'}).Count -ne 4){throw '源码重建的 NuGet 缓存没有全部解析到 E:。'}
    $app=Join-Path $source 'src\JieTuTie.App\JieTuTie.App.csproj';$publishLock=Join-Path $source 'src\JieTuTie.App\packages.win-x64.lock.json'
    Invoke-RebuildDotnet @('restore',$app,'-r','win-x64','-p:SelfContained=true','-p:RuntimeFrameworkVersion=10.0.13',"-p:NuGetLockFilePath=$publishLock",'--locked-mode')
    Invoke-RebuildDotnet @('publish',$app,'-c','Release','-r','win-x64','--self-contained','true','--no-restore','-o',$publish,"-p:Version=$Version",'-p:RuntimeFrameworkVersion=10.0.13','-p:PublishSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false')
    $compared=0;$differences=[Collections.Generic.List[string]]::new()
    foreach($file in Get-ChildItem -LiteralPath $publish -File -Recurse){$relative=[IO.Path]::GetRelativePath($publish,$file.FullName);$shipped=Join-Path $referencePath $relative;if(!(Test-Path -LiteralPath $shipped -PathType Leaf) -or (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $shipped -Algorithm SHA256).Hash){$differences.Add($relative)};$compared++}
    if($compared -eq 0){throw '源码重建没有输出发布文件。'}
    $report=[ordered]@{version=$Version;sourceZipSha256=$ExpectedSha256.ToLowerInvariant();scope='Fresh verified source ZIP extraction, locked publish and byte comparison on same host/SDK/existing global package cache. Extracted source uses its own E: environment helper. No product execution or clean OS acceptance.';sdk=$sdk;runtime='10.0.13';cacheInventory=$cacheInventory;allFourNugetLocationsOnE=$true;environmentHelperSha256=(Get-FileHash -LiteralPath (Join-Path $source 'scripts\BuildEnvironment.ps1') -Algorithm SHA256).Hash.ToLowerInvariant();filesCompared=$compared;differences=@($differences.ToArray());passed=($differences.Count -eq 0);cleanWindowsTested=$false;existingPackageCacheUsed=$true;applicationLaunched=$false;desktopCapturePerformed=$false}
    $report|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $destinationPath 'verification.json') -Encoding utf8
    if($differences.Count){throw ('源码重建发布文件不一致：'+($differences -join ', '))}
    Write-Output "PASS source rebuild: $compared published files byte-identical; all four NuGet cache locations on E:. Same host only."
}finally{Pop-Location}
