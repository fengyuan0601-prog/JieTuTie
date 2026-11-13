function Assert-DistributionUnchanged {
    param([Parameter(Mandatory)][string]$Path)
    $directory = [IO.Path]::GetFullPath($Path)
    $prefix = $directory.TrimEnd('\') + '\'
    if (!(Test-Path -LiteralPath (Join-Path $directory '.distribution-folder')) -or (Test-Path -LiteralPath (Join-Path $directory 'data')) -or (Test-Path -LiteralPath (Join-Path $directory 'settings-location.json'))) {
        throw '既有发行目录包含设置或不是本脚本生成，拒绝覆盖。请改名保留后重试。'
    }
    if ((Get-Item -LiteralPath $directory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw '拒绝覆盖链接或重解析目录。' }
    $manifest = Join-Path $directory 'PACKAGE_SHA256SUMS.txt'
    if (!(Test-Path -LiteralPath $manifest)) { throw '既有发行目录缺少校验清单，拒绝覆盖。' }
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $folders = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($line in Get-Content -LiteralPath $manifest) {
        $match = [regex]::Match($line, '^([a-fA-F0-9]{64})  (.+)$')
        if (!$match.Success) { throw '既有发行清单格式无效，拒绝覆盖。' }
        $relative = $match.Groups[2].Value.Replace('/', '\')
        $absolute = [IO.Path]::GetFullPath((Join-Path $directory $relative))
        if (!$absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or $relative -eq 'PACKAGE_SHA256SUMS.txt' -or $expected.ContainsKey($relative)) { throw '既有发行清单路径无效，拒绝覆盖。' }
        $expected.Add($relative, $match.Groups[1].Value)
        $parent = [IO.Path]::GetDirectoryName($relative)
        while ($parent) { [void]$folders.Add($parent); $parent = [IO.Path]::GetDirectoryName($parent) }
    }
    if ($expected.Count -eq 0) { throw '既有发行清单为空，拒绝覆盖。' }
    $fileCount = 0
    foreach ($entry in Get-ChildItem -LiteralPath $directory -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw '既有发行目录包含链接，拒绝覆盖。' }
        $relative = [IO.Path]::GetRelativePath($directory, $entry.FullName)
        if ($entry.PSIsContainer) {
            if (!$folders.Contains($relative)) { throw '既有发行目录包含额外目录，拒绝覆盖。' }
            continue
        }
        if ($relative -eq 'PACKAGE_SHA256SUMS.txt') { continue }
        $fileCount++
        if (!$expected.ContainsKey($relative) -or (Get-FileHash -LiteralPath $entry.FullName -Algorithm SHA256).Hash -ne $expected[$relative]) { throw '既有发行目录包含新增或修改的文件，拒绝覆盖。请改名保留后重试。' }
    }
    if ($fileCount -ne $expected.Count) { throw '既有发行目录有文件缺失，拒绝覆盖。' }
}
