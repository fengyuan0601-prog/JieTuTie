function Get-PlatformTestMode {
    param([switch]$SyntheticOnly,[switch]$DesktopValidation,[switch]$SkipTests)
    if($SyntheticOnly -and $DesktopValidation){throw '不能同时选择 SyntheticOnly 和 DesktopValidation。'}
    if($SkipTests -and $DesktopValidation){throw '跳过测试时不能声明 DesktopValidation。'}
    if($DesktopValidation){return '--desktop'}
    return '--synthetic'
}
