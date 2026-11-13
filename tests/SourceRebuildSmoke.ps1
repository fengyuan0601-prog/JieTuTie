#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=Join-Path 'E:\Codex\Temp' ('JieTuTie-source-guard-'+[Guid]::NewGuid().ToString('N'));New-Item -ItemType Directory -Path $root|Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$scriptPath=Join-Path $PSScriptRoot '..\scripts\rebuild-source.ps1';$version='9.8.7-guard';$checks=0
function New-GuardZip([string[]]$Extra=@(),[switch]$Missing,[int]$LinkAttributes=0){$path=Join-Path $root ([Guid]::NewGuid().ToString('N')+'.zip');$zip=[IO.Compression.ZipFile]::Open($path,[IO.Compression.ZipArchiveMode]::Create);try{$names=if($Missing){@('JieTuTie/README.md')}else{@('JieTuTie/global.json','JieTuTie/scripts/BuildEnvironment.ps1','JieTuTie/src/JieTuTie.App/JieTuTie.App.csproj','JieTuTie/src/JieTuTie.App/packages.win-x64.lock.json')};foreach($name in @($names)+@($Extra)){$entry=$zip.CreateEntry($name);if($name -eq 'JieTuTie/link'){$entry.ExternalAttributes=$LinkAttributes};$writer=[IO.StreamWriter]::new($entry.Open());try{$writer.Write('This fixture must never be executed.')}finally{$writer.Dispose()}}}finally{$zip.Dispose()};return $path}
$reference=Join-Path $root 'reference';New-Item -ItemType Directory -Path $reference|Out-Null
[IO.File]::WriteAllText((Join-Path $reference '.distribution-folder'),'fixture');[ordered]@{version=$version;sdk='10.0.402';runtime='10.0.13';target='win-x64'}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $reference 'BUILD_INFO.json') -Encoding utf8
@('.distribution-folder','BUILD_INFO.json')|ForEach-Object {'{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $reference $_)).Hash,$_}|Set-Content -LiteralPath (Join-Path $reference 'PACKAGE_SHA256SUMS.txt') -Encoding ascii
function Expect-Refusal([hashtable]$Arguments,[string]$Message,[string]$Label){$actual='';try{& $scriptPath @Arguments}catch{$actual=$_.Exception.Message};if(!$actual.Contains($Message)){throw "$Label failed: $actual"};$script:checks++;Write-Host ('PASS '+$Label)}
function Arguments([string]$Zip){return @{SourceZip=$Zip;ExpectedSha256=(Get-FileHash -LiteralPath $Zip).Hash;Destination=(Join-Path $root ([Guid]::NewGuid().ToString('N')));ReferencePublish=$reference;Version=$version;Dotnet=(Join-Path $root 'this-tool-must-not-run.exe')}}
$argsCase=Arguments (New-GuardZip);$argsCase.ExpectedSha256='0'*64;Expect-Refusal $argsCase '校验' 'wrong source hash refuses before extraction or tools'
$argsCase=Arguments (New-GuardZip);New-Item -ItemType Directory -Path $argsCase.Destination|Out-Null;[IO.File]::WriteAllText((Join-Path $argsCase.Destination 'user.txt'),'keep');Expect-Refusal $argsCase '已存在' 'existing destination is preserved';if((Get-Content -LiteralPath (Join-Path $argsCase.Destination 'user.txt') -Raw) -ne 'keep'){throw 'Destination changed'}
$argsCase=Arguments (New-GuardZip);$argsCase.Destination='C:\must-not-create-'+[Guid]::NewGuid().ToString('N');Expect-Refusal $argsCase 'E:' 'non-E output is refused without writing there'
$argsCase=Arguments (New-GuardZip -Extra @('../outside.txt'));Expect-Refusal $argsCase '路径' 'archive traversal refuses before extraction'
$argsCase=Arguments (New-GuardZip -Extra @('JieTuTie/global.json'));Expect-Refusal $argsCase '重复' 'duplicate archive destination refuses before extraction'
$argsCase=Arguments (New-GuardZip -Extra @('JieTuTie/link') -LinkAttributes (0xA1FF -shl 16));Expect-Refusal $argsCase '链接' 'Unix symlink archive metadata refuses before extraction'
$argsCase=Arguments (New-GuardZip -Extra @('JieTuTie/link') -LinkAttributes 0x400);Expect-Refusal $argsCase '链接' 'Windows reparse archive metadata refuses before extraction'
$argsCase=Arguments (New-GuardZip);$argsCase.Version='9.8.6-guard';Expect-Refusal $argsCase '版本' 'reference build version mismatch refuses before tools'
$argsCase=Arguments (New-GuardZip -Missing);Expect-Refusal $argsCase '缺少' 'incomplete source refuses before extraction'
$argsCase=Arguments (New-GuardZip);Expect-Refusal $argsCase 'SDK' 'missing tool refuses before executing fixture source';if(Test-Path -LiteralPath $argsCase.Destination){throw 'Invalid rebuild unexpectedly extracted its source'}
Write-Host "Source rebuild guards: $checks checks passed; generated ZIP fixtures only, no source compiled or executed."
