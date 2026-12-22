#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Artifacts,
    [Parameter(Mandatory)][string]$Acceptance
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'ReleaseSafety.ps1')

$artifactDirectory = [IO.Path]::GetFullPath($Artifacts)
$acceptancePath = [IO.Path]::GetFullPath($Acceptance)
if (!(Test-Path -LiteralPath $acceptancePath -PathType Leaf)) {
    throw '尚无实机验收记录。需要完成单屏 M0–M4 后才能核对正式发行条件。'
}

$record = Get-Content -LiteralPath $acceptancePath -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
if ($record -isnot [System.Collections.IDictionary] -or
    $record['version'] -isnot [string] -or $record['version'] -notmatch '\A\d+\.\d+\.\d+\z') {
    throw '验收记录必须提供正式数字版本号。'
}
$version = $record['version']
$requiresFiles = [int]($version.Split('.')[0]) -ge 2
$recordRoot = [IO.Path]::GetDirectoryName($acceptancePath)

function Assert-PhaseEvidence($phase, $result) {
    $files = $result['files']
    if ($files -isnot [System.Collections.IList] -or !$files.Count) {
        throw "$phase 需要证据文件及其 SHA-256。"
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $directory = Join-Path $recordRoot 'evidence'
    foreach ($file in $files) {
        # Only direct children of the record's local evidence directory.
        if ($file -isnot [System.Collections.IDictionary] -or $file['path'] -isnot [string] -or
            $file['path'] -cnotmatch '\Aevidence/[^/\\:*?"<>|\x00-\x1F]+(?<![ .])\z' -or !$seen.Add($file['path'])) {
            throw "$phase 证据路径无效或重复。"
        }
        $path = Join-Path $recordRoot $file['path']
        if (![IO.Directory]::Exists($directory) -or
            ([IO.File]::GetAttributes($directory) -band [IO.FileAttributes]::ReparsePoint) -or
            ![IO.File]::Exists($path) -or ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -or
            [IO.FileInfo]::new($path).Length -eq 0 -or $file['sha256'] -isnot [string] -or
            $file['sha256'] -notmatch '\A[0-9a-fA-F]{64}\z' -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file['sha256']) {
            throw "$phase 证据文件缺失、为空、是链接或与记录摘要不符。"
        }
    }
}
$names = @(Get-ReleaseArtifactNames -Version $version)
$hashes = $record['artifacts']
if ($hashes -isnot [System.Collections.IDictionary] -or $hashes.Count -ne $names.Count) {
    throw '验收记录必须包含对应便携包、源码包和安装器的 SHA-256。'
}

$configurations = $record['configurations']
if (!$configurations -or $configurations -isnot [System.Collections.IList]) {
    throw '尚无通过验收的 Windows 11 x64 单屏配置。'
}
$seenConfigurations = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($configuration in $configurations) {
    if ($configuration -isnot [System.Collections.IDictionary] -or
        # An array would turn a comparison into a filter, and an empty result reads as a pass.
        @('os','build','resolution','scale').Where({ $configuration[$_] -isnot [string] }).Count -or
        $configuration['os'] -cne 'Windows 11 x64' -or
        $configuration['build'] -notmatch '\A\d{5}(\.\d+)?\z' -or
        $configuration['resolution'] -notmatch '\A[1-9]\d{2,4}x[1-9]\d{2,4}\z' -or
        $configuration['scale'] -notmatch '\A[1-9]\d{1,2}%\z') {
        throw '每组支持配置必须记录 Windows 11 x64 构建号、单屏分辨率和缩放。'
    }
    $configurationName = "$($configuration['build']) / $($configuration['resolution']) / $($configuration['scale'])"
    if (!$seenConfigurations.Add($configurationName)) { throw "重复的验收配置：$configurationName" }
    $milestones = $configuration['milestones']
    if ($milestones -isnot [System.Collections.IDictionary]) {
        throw "配置缺少验收阶段记录：$configurationName"
    }
    foreach ($phase in 'M0','M1','M2','M3','M4') {
        $result = $milestones[$phase]
        if ($result -isnot [System.Collections.IDictionary] -or $result['status'] -isnot [string] -or
            $result['status'] -cne 'passed' -or $result['evidence'] -isnot [string] -or
            [string]::IsNullOrWhiteSpace($result['evidence'])) {
            throw "配置 $configurationName 的 $phase 缺少通过结果或可追溯证据。"
        }
        if ($requiresFiles) { Assert-PhaseEvidence $phase $result }
    }
}

$stageCatalog = Read-ReleaseCatalog -Root $artifactDirectory
if ($stageCatalog.Count -ne $names.Count) { throw '暂存目录没有完整且独立的三件交付物校验清单。' }
foreach ($name in $names) {
    $expected = $hashes[$name]
    $target = Join-Path $artifactDirectory $name
    if ($expected -isnot [string] -or $expected -notmatch '\A[0-9a-fA-F]{64}\z' -or !$stageCatalog.ContainsKey($name) -or
        $stageCatalog[$name] -ne $expected -or !(Test-Path -LiteralPath $target -PathType Leaf) -or
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected) {
        throw "暂存包及验收记录哈希不一致：$name"
    }
}
$portable = Join-Path $artifactDirectory "JieTuTie-$version-win-x64-portable.zip"
$archive = [IO.Compression.ZipFile]::OpenRead($portable)
try {
    $entry = $archive.GetEntry('BUILD_INFO.json')
    if (!$entry -or $entry.Length -gt 64KB) { throw '便携包缺少有效的构建信息。' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $metadata = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable }
    finally { $reader.Dispose() }
    if ($metadata -isnot [System.Collections.IDictionary] -or
        $metadata['version'] -isnot [string] -or $metadata['version'] -cne $version -or
        $metadata['maturity'] -isnot [string] -or $metadata['maturity'] -cne 'release-candidate' -or
        $metadata['testsSkipped'] -isnot [bool] -or $metadata['testsSkipped']) {
        throw '便携包内版本或发行准备状态与验收记录不符。'
    }
}
finally { $archive.Dispose() }
& (Join-Path $PSScriptRoot 'verify-package.ps1') -PortableZip (Join-Path $artifactDirectory "JieTuTie-$version-win-x64-portable.zip") -Installer (Join-Path $artifactDirectory "JieTuTie-$version-win-x64-setup.exe")
Write-Output "PASS $version 的验收记录字段、$($seenConfigurations.Count) 组支持配置和三个包的哈希对应。结果不改写任何发行文件。"
