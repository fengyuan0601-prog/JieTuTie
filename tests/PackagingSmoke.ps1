#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\scripts\DistributionSafety.ps1')
$fixtureRoot = Join-Path 'E:\Codex\Temp' ('JieTuTie-package-check-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null
function New-Fixture {
    $folder = Join-Path $fixtureRoot ([Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $folder | Out-Null
    'fixture' | Set-Content -LiteralPath (Join-Path $folder '.distribution-folder')
    'original' | Set-Content -LiteralPath (Join-Path $folder 'app.bin')
    $lines = foreach ($name in @('.distribution-folder','app.bin')) { '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $folder $name) -Algorithm SHA256).Hash,$name }
    $lines | Set-Content -LiteralPath (Join-Path $folder 'PACKAGE_SHA256SUMS.txt')
    return $folder
}
function Must-Refuse([string]$folder) {
    $refused = $false
    try { Assert-DistributionUnchanged -Path $folder } catch { $refused = $true }
    if (!$refused) { throw '覆盖保护没有拒绝含用户改动的目录。' }
}
$folder = New-Fixture; Assert-DistributionUnchanged -Path $folder
Write-Host 'PASS pristine distribution may be replaced'
foreach ($name in @('settings-location.json','chosen-settings.json','user-image.png')) {
    $folder = New-Fixture; $path = Join-Path $folder $name; 'user-owned' | Set-Content -LiteralPath $path
    Must-Refuse $folder
    if ((Get-Content -LiteralPath $path -Raw).Trim() -ne 'user-owned') { throw '用户文件被修改。' }
}
Write-Host 'PASS extra settings and user images prevent replacement and remain intact'
$folder = New-Fixture; 'changed' | Set-Content -LiteralPath (Join-Path $folder 'app.bin'); Must-Refuse $folder
$folder = New-Fixture; Remove-Item -LiteralPath (Join-Path $folder 'app.bin'); Must-Refuse $folder
Write-Host 'PASS modified or missing payload prevents replacement'
$folder = New-Fixture; ('0' * 64 + '  ..\outside.bin') | Set-Content -LiteralPath (Join-Path $folder 'PACKAGE_SHA256SUMS.txt'); Must-Refuse $folder
Write-Host 'PASS manifest path escaping its directory is rejected'
$folder = New-Fixture; New-Item -ItemType Directory -Path (Join-Path $folder 'user-folder') | Out-Null; Must-Refuse $folder
Write-Host 'PASS additional empty user directory prevents replacement'
Write-Host 'Packaging: 5 checks passed; only generated fixtures were inspected, no distribution was deleted.'
