# All paths are exact generated release targets. Previous contents are retained in the build stage.
. (Join-Path $PSScriptRoot 'DistributionSafety.ps1')
function Get-ReleaseArtifactNames([string]$Version,[bool]$IncludeInstaller=$true) {
    if($Version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$'){throw '版本号格式不合法。'}
    "JieTuTie-$Version-win-x64-portable.zip";"JieTuTie-$Version-source.zip"
    if($IncludeInstaller){"JieTuTie-$Version-win-x64-setup.exe"}
}
function Read-ReleaseCatalog([string]$Root) {
    $map=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase);$path=Join-Path $Root 'SHA256SUMS.txt'
    if(Test-Path -LiteralPath $path){
        $item=Get-Item -LiteralPath $path -Force
        if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 1MB){throw '既有发行文件校验目录无效，拒绝覆盖。'}
        foreach($line in Get-Content -LiteralPath $path){
            $m=[regex]::Match($line,'^([a-fA-F0-9]{64})  ([^\\/:]+)$')
            if(!$m.Success -or $m.Groups[2].Value -in @('.','..') -or $map.ContainsKey($m.Groups[2].Value)){throw '既有发行文件校验记录无效或重复，拒绝覆盖。'}
            $map.Add($m.Groups[2].Value,$m.Groups[1].Value.ToLowerInvariant())
        }
    }
    return ,$map
}
function Assert-ReleaseUnchanged([string]$Root,[string]$Version,[bool]$IncludeInstaller=$true) {
    $rootPath=[IO.Path]::GetFullPath($Root);$names=@(Get-ReleaseArtifactNames $Version $IncludeInstaller)
    if(Test-Path -LiteralPath $rootPath){if((Get-Item -LiteralPath $rootPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '拒绝覆盖链接发行目录。'}}
    $catalog=Read-ReleaseCatalog $rootPath
    foreach($name in $names){
        $path=Join-Path $rootPath $name
        if(Test-Path -LiteralPath $path){
            $item=Get-Item -LiteralPath $path -Force
            if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or !$catalog.ContainsKey($name) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $catalog[$name]){throw '既有发行文件已修改或缺少校验记录，拒绝覆盖。请保留文件并选择新版本。'}
        }
    }
    $expanded=Join-Path $rootPath "JieTuTie-$Version-win-x64"
    if(Test-Path -LiteralPath $expanded){Assert-DistributionUnchanged -Path $expanded}
}
function Copy-ReleaseFileAtomic([string]$Source,[string]$Destination) {
    $temporary=Join-Path ([IO.Path]::GetDirectoryName($Destination)) ('.'+[IO.Path]::GetFileName($Destination)+'.'+[Guid]::NewGuid().ToString('N')+'.tmp')
    try{[IO.File]::Copy($Source,$temporary,$false);[IO.File]::Move($temporary,$Destination,$true)}
    finally{if(Test-Path -LiteralPath $temporary){Remove-Item -LiteralPath $temporary -Force}}
}
function Publish-Release([string]$Root,[string]$Stage,[string]$Publish,[string]$Version,[bool]$IncludeInstaller=$true) {
    $rootPath=[IO.Path]::GetFullPath($Root);$stagePath=[IO.Path]::GetFullPath($Stage);$prefix=$rootPath.TrimEnd('\')+'\';$stagePrefix=$stagePath.TrimEnd('\')+'\'
    if($stagePath.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or $rootPath.StartsWith($stagePrefix,[StringComparison]::OrdinalIgnoreCase) -or $stagePath -eq $rootPath){throw '发行目录和暂存目录必须分离。'}
    $publishPath=[IO.Path]::GetFullPath($Publish)
    if(!$publishPath.StartsWith($stagePrefix,[StringComparison]::OrdinalIgnoreCase)){throw '发布内容必须位于当前构建暂存目录。'}
    Assert-DistributionUnchanged -Path $publishPath
    $names=@(Get-ReleaseArtifactNames $Version $IncludeInstaller);$artifacts=Join-Path $stagePath 'artifacts'
    foreach($name in $names){if(!(Test-Path -LiteralPath (Join-Path $artifacts $name) -PathType Leaf)){throw '暂存发行文件不完整，未修改原发行文件。'}}
    if((Get-Item -LiteralPath $stagePath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '拒绝使用链接构建暂存目录。'}
    Assert-ReleaseUnchanged $rootPath $Version $IncludeInstaller
    New-Item -ItemType Directory -Force -Path $rootPath | Out-Null
    $lockPath=Join-Path $rootPath '.release.lock'
    if((Test-Path -LiteralPath $lockPath) -and ((Get-Item -LiteralPath $lockPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '拒绝使用链接发行锁文件。'}
    $lock=[IO.File]::Open($lockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    $expanded=Join-Path $rootPath "JieTuTie-$Version-win-x64";$next=Join-Path $rootPath ('.JieTuTie-next-'+[Guid]::NewGuid().ToString('N'));$backup=Join-Path $stagePath 'previous-release';$oldExpanded=Join-Path $backup 'expanded';$failedExpanded=Join-Path $stagePath 'uncommitted-expanded'
    if(!$expanded.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$next.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$oldExpanded.StartsWith($stagePrefix,[StringComparison]::OrdinalIgnoreCase) -or !$failedExpanded.StartsWith($stagePrefix,[StringComparison]::OrdinalIgnoreCase)){$lock.Dispose();throw '发行移动路径越界。'}
    $committed=[Collections.Generic.List[string]]::new();$oldMoved=$false;$newMoved=$false
    try{
        Assert-ReleaseUnchanged $rootPath $Version $IncludeInstaller
        if(Test-Path -LiteralPath $backup){throw '当前暂存已有发行备份，请使用新的构建暂存目录。'}
        New-Item -ItemType Directory -Path $backup | Out-Null
        $catalog=Read-ReleaseCatalog $rootPath
        foreach($name in $names){$catalog[$name]=(Get-FileHash -LiteralPath (Join-Path $artifacts $name) -Algorithm SHA256).Hash.ToLowerInvariant()}
        $catalog.Keys | Sort-Object | ForEach-Object {'{0}  {1}' -f $catalog[$_],$_} | Set-Content -LiteralPath (Join-Path $artifacts 'SHA256SUMS.txt') -Encoding ascii
        $commitNames=@($names)+@('SHA256SUMS.txt')
        foreach($name in $commitNames){$target=Join-Path $rootPath $name;if(Test-Path -LiteralPath $target){Copy-Item -LiteralPath $target -Destination (Join-Path $backup $name)}}
        Copy-Item -LiteralPath $publishPath -Destination $next -Recurse
        # Recheck after the potentially long copy. No original is deleted, even on rollback.
        Assert-ReleaseUnchanged $rootPath $Version $IncludeInstaller
        if(!$expanded.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$next.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !$oldExpanded.StartsWith($stagePrefix,[StringComparison]::OrdinalIgnoreCase)){throw '发行移动路径越界。'}
        if(Test-Path -LiteralPath $expanded){Move-Item -LiteralPath $expanded -Destination $oldExpanded;$oldMoved=$true}
        Move-Item -LiteralPath $next -Destination $expanded;$newMoved=$true
        foreach($name in $commitNames){Copy-ReleaseFileAtomic (Join-Path $artifacts $name) (Join-Path $rootPath $name);$committed.Add($name)}
    }
    catch{
        $failure=$_;$rollbackErrors=[Collections.Generic.List[string]]::new()
        $reverse=$committed.ToArray();[array]::Reverse($reverse)
        foreach($name in $reverse){
            try{$target=Join-Path $rootPath $name;$saved=Join-Path $backup $name;if(Test-Path -LiteralPath $saved){Copy-ReleaseFileAtomic $saved $target}else{Remove-Item -LiteralPath $target -Force}}
            catch{$rollbackErrors.Add($_.Exception.Message)}
        }
        try{
            if($newMoved){Move-Item -LiteralPath $expanded -Destination $failedExpanded}
            if($oldMoved){Move-Item -LiteralPath $oldExpanded -Destination $expanded}
            if(Test-Path -LiteralPath $next){Move-Item -LiteralPath $next -Destination $failedExpanded}
        }catch{$rollbackErrors.Add($_.Exception.Message)}
        if($rollbackErrors.Count){throw "发行提交失败，回滚也有错误。原文件备份位于 $backup。原因：$($failure.Exception.Message)；$($rollbackErrors -join '；')"}
        throw $failure
    }
    finally{$lock.Dispose()}
}
