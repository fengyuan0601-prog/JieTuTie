#requires -Version 7.0
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\scripts\ReleaseSafety.ps1')
$fixture=Join-Path 'E:\Codex\Temp' ('JieTuTie-release-policy-'+[Guid]::NewGuid().ToString('N'));New-Item -ItemType Directory -Path $fixture | Out-Null
$version='9.8.7-guard';$checks=0
function Check-Release([bool]$value,[string]$message){if(!$value){throw $message};$script:checks++;Write-Host ('PASS '+$message)}
function New-Payload([string]$path,[string]$text){New-Item -ItemType Directory -Path $path | Out-Null;[IO.File]::WriteAllText((Join-Path $path '.distribution-folder'),'fixture');[IO.File]::WriteAllText((Join-Path $path 'app.bin'),$text);@('.distribution-folder','app.bin')|ForEach-Object{'{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $path $_)).Hash.ToLowerInvariant(),$_}|Set-Content -LiteralPath (Join-Path $path 'PACKAGE_SHA256SUMS.txt') -Encoding ascii}
function New-ReleaseFixture {
    $base=Join-Path $fixture ([Guid]::NewGuid().ToString('N'));$root=Join-Path $base 'dist';$stage=Join-Path $base 'stage';New-Item -ItemType Directory -Path $root,(Join-Path $stage 'artifacts') | Out-Null
    New-Payload (Join-Path $root "JieTuTie-$version-win-x64") 'old-payload';New-Payload (Join-Path $stage 'publish') 'new-payload'
    $names=@(Get-ReleaseArtifactNames $version $false);foreach($name in $names){[IO.File]::WriteAllText((Join-Path $root $name),'old-'+$name);[IO.File]::WriteAllText((Join-Path $stage ('artifacts\'+$name)),'new-'+$name)}
    [IO.File]::WriteAllText((Join-Path $root 'older-release.zip'),'preserve unrelated earlier artifact')
    @($names)+@('older-release.zip')|ForEach-Object{'{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $root $_)).Hash.ToLowerInvariant(),$_}|Set-Content -LiteralPath (Join-Path $root 'SHA256SUMS.txt') -Encoding ascii
    return @{Root=$root;Stage=$stage;Publish=(Join-Path $stage 'publish');Version=$version;IncludeInstaller=$false}
}
function Snapshot($case){$names=@(Get-ReleaseArtifactNames $version $false)+@('SHA256SUMS.txt',"JieTuTie-$version-win-x64\app.bin");return ($names|ForEach-Object{'{0}:{1}' -f $_,(Get-FileHash -LiteralPath (Join-Path $case.Root $_)).Hash}) -join '|'}
function Refused([scriptblock]$action){try{& $action;return $false}catch{return $true}}
$case=New-ReleaseFixture;Assert-ReleaseUnchanged $case.Root $version $false;Check-Release $true 'pristine release targets are accepted for a deliberate rebuild'
$before=Snapshot $case;Publish-Release @case;Check-Release ((Get-Content -LiteralPath (Join-Path $case.Root "JieTuTie-$version-win-x64\app.bin") -Raw) -eq 'new-payload') 'complete staged release replaces the expanded payload'
Check-Release ((Get-Content -LiteralPath (Join-Path $case.Stage 'previous-release\expanded\app.bin') -Raw) -eq 'old-payload') 'previous expanded contents remain in an E: backup without recursive deletion'
Check-Release ((Read-ReleaseCatalog $case.Root).ContainsKey('older-release.zip') -and (Get-Content -LiteralPath (Join-Path $case.Root 'older-release.zip') -Raw).StartsWith('preserve')) 'publishing retains prior checksum entries and unrelated earlier artifacts'
$case=New-ReleaseFixture;$before=Snapshot $case;[IO.File]::WriteAllText((Join-Path $case.Root "JieTuTie-$version-win-x64\chosen-settings.json"),'user-data');Check-Release ((Refused {Publish-Release @case}) -and (Snapshot $case) -eq $before) 'user file in expanded output refuses replacement before any release archive changes'
$case=New-ReleaseFixture;[IO.File]::WriteAllText((Join-Path $case.Root "JieTuTie-$version-source.zip"),'user-modified');$before=Snapshot $case;Check-Release ((Refused {Publish-Release @case}) -and (Snapshot $case) -eq $before) 'modified archive refuses replacement and stays intact'
$case=New-ReleaseFixture;[IO.File]::WriteAllText((Join-Path $case.Root 'SHA256SUMS.txt'),'');$before=Snapshot $case;Check-Release ((Refused {Publish-Release @case}) -and (Snapshot $case) -eq $before) 'archive without its known hash is not silently overwritten'
$case=New-ReleaseFixture;Add-Content -LiteralPath (Join-Path $case.Root 'SHA256SUMS.txt') -Value (Get-Content -LiteralPath (Join-Path $case.Root 'SHA256SUMS.txt') -First 1);Check-Release (Refused {Publish-Release @case}) 'duplicate checksum entries are rejected'
$case=New-ReleaseFixture;$before=Snapshot $case;$locked=[IO.File]::Open((Join-Path $case.Root 'SHA256SUMS.txt'),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
try{$refused=Refused {Publish-Release @case}}finally{$locked.Dispose()}
Check-Release ($refused -and (Snapshot $case) -eq $before) 'real locked checksum commit rolls back preceding archive and directory replacements'
Check-Release ((Get-Content -LiteralPath (Join-Path $case.Stage 'uncommitted-expanded\app.bin') -Raw) -eq 'new-payload') 'failed new payload remains recoverable in the stage'
$case=New-ReleaseFixture;$before=Snapshot $case;Remove-Item -LiteralPath (Join-Path $case.Stage "artifacts\JieTuTie-$version-source.zip");Check-Release ((Refused {Publish-Release @case}) -and (Snapshot $case) -eq $before) 'missing staged artifact refuses commit while old outputs stay unchanged'
$case=New-ReleaseFixture;[IO.File]::WriteAllText((Join-Path $case.Root "JieTuTie-$version-win-x64-setup.exe"),'not part of this portable-only build');Assert-ReleaseUnchanged $case.Root $version $false;Check-Release $true 'portable-only preflight leaves an unrelated installer target untouched'
$clone=Join-Path $fixture 'script-entry';New-Item -ItemType Directory -Path (Join-Path $clone 'scripts'),(Join-Path $clone 'dist') | Out-Null
foreach($name in @('build.ps1','ReleaseSafety.ps1','DistributionSafety.ps1','TestScope.ps1','BuildEnvironment.ps1')){Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('..\scripts\'+$name)) -Destination (Join-Path $clone ('scripts\'+$name))}
[IO.File]::WriteAllText((Join-Path $clone "dist\JieTuTie-$version-source.zip"),'user archive without known checksum');$message='';try{& (Join-Path $clone 'scripts\build.ps1') -Version $version -SkipTests -SkipInstaller -Dotnet (Join-Path $fixture 'this-tool-must-not-run.exe')}catch{$message=$_.Exception.Message}
Check-Release ($message.Contains('既有发行文件')) 'actual build entry refuses an unknown release before looking for the SDK or creating a build stage'
Write-Host "Release safety: $checks checks passed; isolated E: fixtures only, no real product installer, desktop, registry or user output mutation."
