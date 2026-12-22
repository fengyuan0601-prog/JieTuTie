#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../scripts/ReleaseSafety.ps1')
$verify = Join-Path $PSScriptRoot '../scripts/verify-formal-acceptance.ps1'
$fixture = Join-Path 'E:\Codex\Temp' ('JieTuTie-formal-evidence-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture | Out-Null
$version = '91.92.93'
$names = @(Get-ReleaseArtifactNames $version)
$checklist = Join-Path $fixture 'synthetic-only.json'
$evidenceRoot = New-Item -ItemType Directory -Path (Join-Path $fixture 'evidence')
$proof = Join-Path $evidenceRoot 'fixture-not-real-evidence.txt'
'Inert fixture. This file is not evidence for any real Windows configuration.' | Set-Content -LiteralPath $proof
$reference = @{ path='evidence/fixture-not-real-evidence.txt'; sha256=(Get-FileHash -LiteralPath $proof).Hash }
$hashes = @{}
$catalog = foreach($name in $names) {
    $file = Join-Path $fixture $name
    "Inert fixture, never opened or executed: $name" | Set-Content -LiteralPath $file
    $hashes[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$($hashes[$name])  $name"
}
$catalog | Set-Content -LiteralPath (Join-Path $fixture 'SHA256SUMS.txt') -Encoding ascii
$config = @{os='Windows 11 x64'; build='26000'; resolution='1920x1080'; scale='100%'; milestones=@{}}
foreach($phase in 'M0','M1','M2','M3','M4'){
    $config.milestones[$phase] = @{status='passed'; evidence='Only exercises the verifier'; files=@($reference.Clone())}
}
$report = @{version=$version; artifacts=$hashes; configurations=@($config)}
function Expect-Rejection([string]$label,[string]$reason) {
    $script:report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $script:checklist -Encoding utf8
    try { & $script:verify -Artifacts $script:fixture -Acceptance $script:checklist | Out-Null }
    catch {
        if(!$_.Exception.Message.Contains($reason)){throw}
        Write-Output "PASS $label"
        return
    }
    throw "Expected rejection: $label"
}
$config.milestones.M3.status='untested'
Expect-Rejection 'an untested phase cannot clear the gate' 'M3 缺少'
$config.milestones.M3.status='passed'
$config.milestones.M4.evidence=''
Expect-Rejection 'a passing label with no evidence cannot clear the gate' 'M4 缺少'
$config.milestones.M4.evidence=$proof
$report.configurations=@($config,$config)
Expect-Rejection 'duplicate support configurations are rejected' '重复的验收配置'
$report.configurations=@($config)
$config.resolution=''
Expect-Rejection 'incomplete support configuration is rejected' '单屏分辨率'
$config.resolution='1920x1080'
foreach ($bad in @(
    @{field='os'; value=@()}, @{field='os'; value=@('Windows 11 x64')}, @{field='os'; value='Windows 10 x64'},
    @{field='build'; value=@('26000')}, @{field='build'; value=26000},
    @{field='resolution'; value=@('1920x1080')}, @{field='scale'; value=@('100%')})) {
    $kept = $config[$bad.field]
    $config[$bad.field] = $bad.value
    Expect-Rejection "a configuration $($bad.field) must be the expected text, not a coerced value" '单屏分辨率'
    $config[$bad.field] = $kept
}
$report.version=@($version)
Expect-Rejection 'a version inside an array is not a version' '正式数字版本'
$report.version=$version
$firstHash = $hashes[$names[0]]
$hashes[$names[0]] = @($firstHash)
Expect-Rejection 'an artifact hash inside an array is not a hash' '哈希不一致'
$hashes[$names[0]] = $firstHash
$report.version='1.0.0-preview.1'
Expect-Rejection 'preview acceptance cannot be applied to a formal version' '正式数字版本'
$report.version=$version
$m2 = $config.milestones.M2
$m2.files=@()
Expect-Rejection 'a text description alone cannot stand in for a measurement' 'M2 需要证据文件'
$m2.files=@($reference.Clone())
$m2.files[0].path='evidence/missing.png'
Expect-Rejection 'a missing attachment is rejected before package checks' 'M2 证据文件'
foreach ($bad in @('../outside.txt','evidence/../synthetic-only.json','evidence/','evidence/x.txt:stream',$proof)) {
    $m2.files[0].path=$bad
    Expect-Rejection 'an attachment must be a local evidence file' 'M2 证据路径'
}
$m2.files=@($reference.Clone())
$m2.files[0].sha256='0' * 64
Expect-Rejection 'a changed attachment is rejected' 'M2 证据文件'
$empty = Join-Path $evidenceRoot 'empty.log'
[IO.File]::WriteAllBytes($empty, [byte[]]::new(0))
$m2.files=@(@{path='evidence/empty.log';sha256=(Get-FileHash -LiteralPath $empty).Hash})
Expect-Rejection 'a matching hash for an empty file is insufficient' 'M2 证据文件'
$m2.files=@($reference.Clone(),$reference.Clone())
Expect-Rejection 'the same attachment is not counted twice in a phase' 'M2 证据路径'
$m2.files=@($reference.Clone())
$m2.evidence=@{empty=$true}
Expect-Rejection 'a non-text summary cannot pass through implicit coercion' 'M2 缺少'
$m2.evidence='Only exercises the verifier'
Add-Content -LiteralPath (Join-Path $fixture $names[0]) -Value 'synthetic tampering'
Expect-Rejection 'a modified artifact is rejected before release verification' '哈希不一致'
$portable = Join-Path $fixture $names[0]
$metadataFixture = Join-Path $fixture 'metadata-only'
New-Item -ItemType Directory -Path $metadataFixture | Out-Null
@{version='0.0.0-preview.1'; maturity='preview'; testsSkipped=$false} | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $metadataFixture 'BUILD_INFO.json') -Encoding utf8
$zipFixture = Join-Path $fixture 'inert-meta.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($metadataFixture, $zipFixture)
Copy-Item -LiteralPath $zipFixture -Destination $portable -Force
$hashes[$names[0]] = (Get-FileHash -LiteralPath $portable -Algorithm SHA256).Hash.ToLowerInvariant()
$names | ForEach-Object {"$($hashes[$_])  $_"} | Set-Content -LiteralPath (Join-Path $fixture 'SHA256SUMS.txt') -Encoding ascii
Expect-Rejection 'renaming a preview archive cannot satisfy a formal record' '便携包内版本'
@{version=$version; maturity='release-candidate'; testsSkipped='False'} | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $metadataFixture 'BUILD_INFO.json') -Encoding utf8
$stringFlag = Join-Path $fixture 'string-flag.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($metadataFixture, $stringFlag)
Copy-Item -LiteralPath $stringFlag -Destination $portable -Force
$hashes[$names[0]] = (Get-FileHash -LiteralPath $portable -Algorithm SHA256).Hash.ToLowerInvariant()
$names | ForEach-Object {"$($hashes[$_])  $_"} | Set-Content -LiteralPath (Join-Path $fixture 'SHA256SUMS.txt') -Encoding ascii
Expect-Rejection 'a string that looks like false cannot certify a tested build' '便携包内版本'
Write-Output 'Formal evidence tests used inert files only. No release was created.'
