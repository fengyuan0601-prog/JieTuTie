; Headless path-policy harness. It does not install, uninstall, read/write registry,
; create shortcuts, launch applications, access clipboard, or delete any files.
Unicode true
RequestExecutionLevel user
SilentInstall silent
AutoCloseWindow true
!include "..\installer\Ownership.nsh"
!ifndef FIXTURE_DIR
!error "FIXTURE_DIR required"
!endif
!ifndef PROBE_OUTPUT
!error "PROBE_OUTPUT required"
!endif
OutFile "${PROBE_OUTPUT}"
Name "JieTuTie isolated ownership policy probe"

!macro Expect CASE OWN REGISTERED COMMAND EXPECTED
    !insertmacro IsJieTuTieInstallationOwner "${OWN}" "${REGISTERED}" "${COMMAND}" $2
    FileWrite $9 "${CASE}:$2$\r$\n"
    ${If} $2 != ${EXPECTED}
        IntOp $8 $8 + 1
    ${EndIf}
!macroend

Section
    FileOpen $9 "${FIXTURE_DIR}\results.txt" w
    IfErrors failed
    StrCpy $8 0
    StrCpy $R0 "scratch-preservation-marker"
    !insertmacro Expect matching "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 1
    !insertmacro Expect other-vendor "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\安装B" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 0
    !insertmacro Expect other-uninstaller "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\安装B\Uninstall.exe$\"' 0
    !insertmacro Expect empty-own "" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 0
    !insertmacro Expect empty-vendor "${FIXTURE_DIR}\自身 安装A" "" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 0
    !insertmacro Expect empty-command "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" "" 0
    !insertmacro Expect unquoted "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A\Uninstall.exe" 0
    !insertmacro Expect appended-arguments "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\" /S' 0
    !insertmacro Expect case-insensitive "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装a" '$\"${FIXTURE_DIR}\自身 安装a\UNINSTALL.EXE$\"' 1
    !insertmacro Expect trailing-separator "${FIXTURE_DIR}\自身 安装A\" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 1
    !insertmacro Expect normalized-dots "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\安装B\..\自身 安装A\." '$\"${FIXTURE_DIR}\自身 安装A\.\Uninstall.exe$\"' 1
    !insertmacro Expect quoted-empty "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"$\"' 0
    !insertmacro Expect prefix-is-not-owner "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A-extra" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe$\"' 0
    !insertmacro Expect wrong-executable "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\JieTuTie.exe$\"' 0
    !insertmacro Expect missing-ending-quote "${FIXTURE_DIR}\自身 安装A" "${FIXTURE_DIR}\自身 安装A" '$\"${FIXTURE_DIR}\自身 安装A\Uninstall.exe' 0
    ${If} $R0 == "scratch-preservation-marker"
        FileWrite $9 "scratch-register-preserved:1$\r$\n"
    ${Else}
        IntOp $8 $8 + 1
    ${EndIf}
    FileClose $9
    SetErrorLevel $8
    Quit
failed:
    SetErrorLevel 99
SectionEnd
