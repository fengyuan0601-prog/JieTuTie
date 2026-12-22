#requires -Version 7.0
param([string]$Nsis='E:\Codex\Programs\JieTuTie-NSIS-3.04\nsis-3.04\makensis.exe',[string]$ReportPath='')
$ErrorActionPreference='Stop'
$fixtureRoot=Join-Path 'E:\Codex\Temp' ('JieTuTie-ownership-'+[Guid]::NewGuid().ToString('N'))
$env:TEMP='E:\Codex\Temp';$env:TMP=$env:TEMP
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null
foreach($folder in @('自身 安装A','安装B','自身 安装A-extra')) {
    $path=Join-Path $fixtureRoot $folder;New-Item -ItemType Directory -Path $path | Out-Null
    foreach($file in @('JieTuTie.exe','Uninstall.exe')) {[IO.File]::WriteAllText((Join-Path $path $file),'inert fixture, never executed')}
}
$probe=Join-Path $fixtureRoot 'path-policy-probe.exe'
& $Nsis '/V2' '/INPUTCHARSET' 'UTF8' "/DFIXTURE_DIR=$fixtureRoot" "/DPROBE_OUTPUT=$probe" (Join-Path $PSScriptRoot 'InstallerOwnershipProbe.nsi')
if($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $probe)){throw 'Ownership policy probe compile failed.'}
# This executable contains only the shared path comparison and an E: fixture report.
# It is not the product installer/uninstaller and has no registry or shortcut instructions.
$process=Start-Process -FilePath $probe -ArgumentList '/S' -WindowStyle Hidden -PassThru
if(!$process.WaitForExit(30000)){throw 'Ownership path policy probe exceeded its 30-second deadline.'}
if($process.ExitCode -ne 0){throw "Ownership path policy assertions failed ($($process.ExitCode)); inspect $fixtureRoot"}
$lines=@(Get-Content -LiteralPath (Join-Path $fixtureRoot 'results.txt'))
if($lines.Count -ne 16){throw "Expected 16 path policy assertions, got $($lines.Count)."}
$report=[ordered]@{utc=[DateTime]::UtcNow.ToString('o');scope='Silent shared NSIS path-policy probe only. No actual installation/uninstallation, registry, shortcuts, desktop, clipboard or input.';passed=$lines.Count;fixture=$fixtureRoot;cases=$lines;macroSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '..\installer\Ownership.nsh')).Hash.ToLowerInvariant()}
if($ReportPath){$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ReportPath -Encoding utf8}
Write-Host "InstallerOwnership: $($lines.Count) path policy assertions passed; no product installation or registry access. Fixtures: $fixtureRoot"
