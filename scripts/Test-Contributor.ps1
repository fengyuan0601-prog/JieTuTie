#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Core','Full')][string]$Suite = 'Core',
    [string]$Dotnet = 'E:\Codex\Programs\dotnet\dotnet.exe',
    [string]$ReportDirectory = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$IsWindows) { throw 'Windows x64 is required for the WPF test projects.' }
foreach ($candidate in @($projectRoot, [IO.Path]::GetFullPath($Dotnet))) {
    if (!$candidate.StartsWith('E:\',[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Repository and SDK must be on E:.'
    }
}
if (!(Test-Path -LiteralPath $Dotnet -PathType Leaf)) { throw "Pinned SDK not found: $Dotnet" }
. (Join-Path $PSScriptRoot 'BuildEnvironment.ps1')
Set-JieTuTieBuildEnvironment
if ([string]::IsNullOrWhiteSpace($ReportDirectory)) {
    $ReportDirectory=Join-Path 'E:\Codex\Temp' ('JieTuTie-contributor-'+[Guid]::NewGuid().ToString('N'))
}
$ReportDirectory=[IO.Path]::GetFullPath($ReportDirectory)
if (!$ReportDirectory.StartsWith('E:\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Reports must be on E:.' }
if (Test-Path -LiteralPath $ReportDirectory) { throw 'Use a new report directory so existing evidence is preserved.' }
New-Item -ItemType Directory -Path $ReportDirectory | Out-Null
$log=Join-Path $ReportDirectory 'checks.log'
$report=[ordered]@{
    suite=$Suite; startedUtc=[DateTime]::UtcNow.ToString('o')
    passed=$false; steps=[Collections.Generic.List[string]]::new()
    scope='Fresh source compilation and background assertions. Not desktop, clipboard, installation, network-disconnect, performance or real UI acceptance.'
    applicationLaunched=$false; windowsShown=$false; desktopCapturePerformed=$false
    systemClipboardAccessed=$false; installerExecuted=$false; releasePackaged=$false
}
function Invoke-CheckedDotnet([string[]]$Arguments) {
    & $Dotnet @Arguments 2>&1 | Tee-Object -FilePath $log -Append
    $nativeExit=$LASTEXITCODE
    if ($nativeExit -ne 0) { throw "dotnet failed with exit code $nativeExit. See $log" }
}
Push-Location $projectRoot
try {
    $sdk=(& $Dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0 -or $sdk -ne '10.0.402') { throw "Expected SDK 10.0.402, got $sdk" }
    $report.sdk=$sdk
    $inventory=@(& $Dotnet nuget locals all --list)
    if ($LASTEXITCODE -ne 0 -or @($inventory | Where-Object {$_ -match '^[a-z-]+:\s*E:\\'}).Count -ne 4) {
        throw 'All four NuGet storage locations must resolve to E:.'
    }
    $report.nugetStorage=$inventory
    if ($Suite -eq 'Full') {
        $modelLock=Get-Content -LiteralPath (Join-Path $projectRoot 'models\models.lock.json') -Raw | ConvertFrom-Json
        foreach ($model in $modelLock.files) {
            $modelPath=Join-Path $projectRoot ('models\ch-v5\'+$model.name)
            if (!(Test-Path -LiteralPath $modelPath -PathType Leaf) -or
                (Get-Item -LiteralPath $modelPath).Length -ne $model.size -or
                (Get-FileHash -LiteralPath $modelPath -Algorithm SHA256).Hash -ne $model.sha256) {
                throw ('Pinned model verification failed: '+$model.name)
            }
        }
        $report.steps.Add('four pinned model hashes')
    }
    # This restore is online-capable; audit is outside this build reproducibility check.
    $app=Join-Path $projectRoot 'src\JieTuTie.App\JieTuTie.App.csproj'
    Invoke-CheckedDotnet @('restore',$app,'--locked-mode','-p:NuGetAudit=false','--verbosity','minimal')
    Invoke-CheckedDotnet @('build',$app,'-c','Release','--no-restore','--verbosity','minimal')
    $report.steps.Add('app build')
    $suites=@('JieTuTie.Tests','CaptureBufferTests','PlatformSmoke')
    if ($Suite -eq 'Full') { $suites+=@('OcrSmoke','JieTuTie.IntegrationTests') }
    foreach ($name in $suites) {
        $project=Join-Path $projectRoot ("tests\$name\$name.csproj")
        $restore=@('restore',$project,'-p:NuGetAudit=false','--verbosity','minimal')
        if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $project) 'packages.lock.json')) {
            $restore+='--locked-mode'
        }
        Invoke-CheckedDotnet $restore
        $run=@('run','--project',$project,'-c','Release','--no-restore','--verbosity','minimal')
        if ($name -eq 'PlatformSmoke') { $run+=@('--','--synthetic') }
        Invoke-CheckedDotnet $run
        $report.steps.Add($name)
    }
    $report.passed=$true
} finally {
    $report.completedUtc=[DateTime]::UtcNow.ToString('o')
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $ReportDirectory 'result.json') -Encoding utf8
    Pop-Location
    Write-Host "Contributor check report: $ReportDirectory"
}
