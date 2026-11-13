#requires -Version 7.0
param([Parameter(Mandatory=$true)][string]$PortableZip,[string]$Installer)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead([IO.Path]::GetFullPath($PortableZip))
try {
    $manifest=$archive.GetEntry('PACKAGE_SHA256SUMS.txt')
    if($null -eq $manifest){throw '包内缺少 PACKAGE_SHA256SUMS.txt。'}
    $stream=$manifest.Open();$reader=[IO.StreamReader]::new($stream)
    try{$lines=$reader.ReadToEnd() -split "`r?`n"}finally{$reader.Dispose();$stream.Dispose()}
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $count=0
    foreach($line in $lines){
        if([string]::IsNullOrWhiteSpace($line)){continue}
        if($line -notmatch '^([0-9a-f]{64})  (.+)$'){throw "无效清单行：$line"}
        $expected=$Matches[1];$name=$Matches[2]
        if(!$seen.Add($name)){throw "重复清单项目：$name"}
        if($name.StartsWith('/') -or $name.Contains('..') -or $name.Contains('\')){throw "非法包内路径：$name"}
        $entry=$archive.GetEntry($name);if($null -eq $entry){throw "文件缺失：$name"}
        $content=$entry.Open();$sha=[Security.Cryptography.SHA256]::Create()
        try{$actual=[BitConverter]::ToString($sha.ComputeHash($content)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose();$content.Dispose()}
        if($actual -ne $expected){throw "SHA-256 不符：$name"}
        $count++
    }
    $files=@($archive.Entries | Where-Object { $_.Name -ne '' })
    if($files.Count -ne ($count+1)){throw '包内存在未列入清单的文件或重复 ZIP 条目。'}
    foreach($required in @('JieTuTie.exe','JieTuTie.runtimeconfig.json','portable.mode','LICENSE','models/models.lock.json','models/ch-v5/ch_PP-OCRv5_det_mobile.onnx','models/ch-v5/ch_PP-OCRv5_rec_mobile.onnx','models/ch-v5/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx','models/ch-v5/ppocrv5_dict.txt')){
        if(!$seen.Contains($required)){throw "必要交付文件缺失：$required"}
    }
    Write-Output "PASS: $count payload files match their SHA-256; all required executables, model records and offline models present."
    if($Installer){
        $infoEntry=$archive.GetEntry('BUILD_INFO.json');if(!$infoEntry){throw 'Missing BUILD_INFO.json'}
        $infoStream=$infoEntry.Open();$infoReader=[IO.StreamReader]::new($infoStream)
        try{$build=$infoReader.ReadToEnd() | ConvertFrom-Json}finally{$infoReader.Dispose();$infoStream.Dispose()}
        $numeric=([string]$build.version -split '-')[0]+'.0'
        $metadata=(Get-Item -LiteralPath $Installer).VersionInfo
        $actual='{0}.{1}.{2}.{3}' -f $metadata.FileMajorPart,$metadata.FileMinorPart,$metadata.FileBuildPart,$metadata.FilePrivatePart
        if($metadata.ProductVersion -ne $build.version -or $metadata.FileVersion -ne $numeric -or $actual -ne $numeric){throw "Installer version mismatch: product=$($metadata.ProductVersion), file=$($metadata.FileVersion), fixed=$actual; expected $($build.version) / $numeric"}
        Write-Output "PASS: installer product version $($build.version), file version and fixed PE version $numeric match the portable build. Installer was not executed."
    }
}finally{$archive.Dispose()}
