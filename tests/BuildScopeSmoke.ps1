#requires -Version 7.0
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\scripts\TestScope.ps1')
$checks=0
function Check-Scope([bool]$value,[string]$label){if(!$value){throw $label};$script:checks++;Write-Output ('PASS '+$label)}
Check-Scope ((Get-PlatformTestMode) -eq '--synthetic') 'default build runs synthetic platform checks'
Check-Scope ((Get-PlatformTestMode -SyntheticOnly) -eq '--synthetic') 'legacy SyntheticOnly flag remains supported'
Check-Scope ((Get-PlatformTestMode -DesktopValidation) -eq '--desktop') 'desktop mode is explicit (argument resolution only)'
Check-Scope ((Get-PlatformTestMode -SkipTests) -eq '--synthetic') 'skipping tests never implies desktop validation'
foreach($request in @(@{SyntheticOnly=$true;DesktopValidation=$true},@{SkipTests=$true;DesktopValidation=$true})){
    $refused=$false;try{Get-PlatformTestMode @request | Out-Null}catch{$refused=$true}
    Check-Scope $refused 'conflicting helper flags are rejected'
}
# Real script entry points must reject these combinations before creating a stage or invoking dotnet.
foreach($request in @(@{SyntheticOnly=$true;DesktopValidation=$true},@{SkipTests=$true;DesktopValidation=$true})){
    $refused=$false;try{& (Join-Path $PSScriptRoot '..\scripts\build.ps1') @request | Out-Null}catch{if($_.Exception.Message -notmatch '不能'){throw};$refused=$true}
    Check-Scope $refused 'conflicting build invocation is rejected before build work'
}
$build = Join-Path $PSScriptRoot '..\scripts\build.ps1'
foreach ($request in @(
    @{args=@{}; text='明确指定'},
    @{args=@{Version='1.0.0'}; text='PrepareFormal'},
    @{args=@{PrepareFormal=$true;Version='1.0.0-preview.1'}; text='纯数字'},
    @{args=@{PrepareFormal=$true;Version='1.0.0';SkipTests=$true}; text='完整后台检查'},
    @{args=@{PrepareFormal=$true;Version='1.0.0';SkipInstaller=$true}; text='安装包'},
    @{args=@{PrepareFormal=$true;Version='1.0.0';UpdateLock=$true}; text='锁定依赖'}
)) {
    $arguments = $request.args
    $refused = $false
    try { & $build @arguments | Out-Null } catch {
        if (!$_.Exception.Message.Contains($request.text)) { throw }
        $refused = $true
    }
    Check-Scope $refused "build rejects invalid release preparation before packaging ($($request.text))"
}
Write-Output "Build scope: $checks checks passed; desktop mode was parsed but never executed."
