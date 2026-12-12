Unicode true
RequestExecutionLevel user
SetCompressor zlib
ManifestDPIAware true
CRCCheck on
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "Ownership.nsh"
!ifndef APP_VERSION
!error "APP_VERSION is required; run scripts/build.ps1."
!endif
!ifndef APP_NUMERIC_VERSION
!error "APP_NUMERIC_VERSION is required; run scripts/build.ps1."
!endif
!ifndef PUBLISH_DIR
!error "PUBLISH_DIR is required; run scripts/build.ps1."
!endif
!ifndef APP_OUTPUT
!error "APP_OUTPUT is required."
!endif
!ifndef UNINSTALL_FILES
!error "UNINSTALL_FILES is required."
!endif
Name "截图钉 ${APP_VERSION}"
OutFile "${APP_OUTPUT}"
InstallDir "E:\Codex\Programs\JieTuTie"
InstallDirRegKey HKCU "Software\IDEORIN\JieTuTie" "InstallLocation"
BrandingText "一念开物 · IDEORIN"
; System UI face instead of the bitmap SimSun default, so Chinese and version digits read evenly (VM Q12).
SetFont "Microsoft YaHei UI" 9
!define MUI_ICON "..\assets\icons\jietuding\jietuding.ico"
!define MUI_UNICON "..\assets\icons\jietuding\jietuding.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEFINISHPAGE_BITMAP "art\welcome.bmp"
!define MUI_WELCOMEPAGE_TITLE "安装截图钉 ${APP_VERSION}"
!define MUI_FINISHPAGE_TITLE "截图钉已就绪"
!define MUI_FINISHPAGE_TEXT "默认按 Ctrl+Alt+A 开始截图。关闭主窗口后截图钉驻留在托盘，可从托盘菜单退出。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\JieTuTie.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动截图钉"
!ifdef PREPARE_FORMAL
!define MUI_WELCOMEPAGE_TEXT "截图、标注、贴图和本地文字识别，都在本机完成。$\r$\n$\r$\n默认安装到 E 盘；没有 E 盘时安装到当前用户的程序目录。无需管理员权限，配置保存在安装目录的 data 文件夹。$\r$\n$\r$\n升级前请从托盘退出正在运行的截图钉。"
!else
!define MUI_WELCOMEPAGE_TEXT "安装截图钉预览版：截图、标注、贴图和本地文字识别。$\r$\n$\r$\n默认安装到 E 盘；没有 E 盘时安装到当前用户的程序目录。不需要管理员权限。配置保存在程序旁的 data 目录，不设置开机启动。$\r$\n$\r$\n升级前请从托盘退出正在运行的截图钉。此版本尚未完成完整 Windows 验收矩阵。"
!endif
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
VIProductVersion "${APP_NUMERIC_VERSION}"
VIAddVersionKey /LANG=2052 "ProductName" "截图钉"
VIAddVersionKey /LANG=2052 "FileDescription" "截图钉用户级安装程序"
VIAddVersionKey /LANG=2052 "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "FileVersion" "${APP_NUMERIC_VERSION}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "一念开物 · IDEORIN；应用代码 GPL-3.0-or-later"

Function .onInit
    SetShellVarContext current
    ; The E: default fits the maintainer layout; a machine without E: falls back to the per-user program folder (VM Q15).
    ${If} $INSTDIR == "E:\Codex\Programs\JieTuTie"
        ; Only a fixed disk counts: an optical or removable E: (the QA guest mounts its media there) must not become the target.
        System::Call 'kernel32::GetDriveTypeW(w "E:\") i .r0'
        ${If} $0 != 3
            StrCpy $INSTDIR "$LOCALAPPDATA\Programs\JieTuTie"
        ${EndIf}
    ${EndIf}
FunctionEnd
Function .onVerifyInstDir
    StrLen $0 $INSTDIR
    ${If} $0 < 5
        Abort
    ${EndIf}
    ${If} $INSTDIR == $WINDIR
        Abort
    ${EndIf}
FunctionEnd

Section "截图钉" SEC_MAIN
    SetShellVarContext current
    SetOutPath "$INSTDIR"
    SetOverwrite on
    File /r "${PUBLISH_DIR}\*"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    ReadRegStr $0 HKCU "Software\IDEORIN\JieTuTie" "InstallLocation"
    ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "UninstallString"
    !insertmacro IsJieTuTieInstallationOwner "$INSTDIR" "$0" "$1" $2
    ${If} $2 == 1
        Delete "$SMPROGRAMS\截图贴\截图贴.lnk"
        Delete "$SMPROGRAMS\截图贴\卸载截图贴.lnk"
        RMDir "$SMPROGRAMS\截图贴"
    ${EndIf}
    CreateDirectory "$SMPROGRAMS\截图钉"
    CreateShortcut "$SMPROGRAMS\截图钉\截图钉.lnk" "$INSTDIR\JieTuTie.exe" "" "$INSTDIR\jietutie.ico"
    CreateShortcut "$SMPROGRAMS\截图钉\卸载截图钉.lnk" "$INSTDIR\Uninstall.exe"
    WriteRegStr HKCU "Software\IDEORIN\JieTuTie" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "DisplayName" "截图钉 ${APP_VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "Publisher" "一念开物 · IDEORIN"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "DisplayIcon" "$INSTDIR\JieTuTie.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "NoModify" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "NoRepair" 1
SectionEnd

Section "Uninstall"
    SetShellVarContext current
    ReadRegStr $0 HKCU "Software\IDEORIN\JieTuTie" "InstallLocation"
    ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie" "UninstallString"
    !insertmacro IsJieTuTieInstallationOwner "$INSTDIR" "$0" "$1" $2
    ; Remove only the startup entry owned by this installation.
    ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "JieTuTie"
    StrCpy $1 '$\"$INSTDIR\JieTuTie.exe$\"'
    ${If} $0 == $1
        DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "JieTuTie"
    ${EndIf}
    !include "${UNINSTALL_FILES}"
    Delete "$INSTDIR\Uninstall.exe"
    ${If} $2 == 1
        Delete "$SMPROGRAMS\截图钉\截图钉.lnk"
        Delete "$SMPROGRAMS\截图钉\卸载截图钉.lnk"
        RMDir "$SMPROGRAMS\截图钉"
        DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\JieTuTie"
        DeleteRegKey HKCU "Software\IDEORIN\JieTuTie"
    ${EndIf}
    ; Only known package files and empty folders are deleted. User data and saved pictures remain.
    RMDir "$INSTDIR"
SectionEnd
