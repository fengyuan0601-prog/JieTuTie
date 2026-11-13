!ifndef JIETUTIE_OWNERSHIP_INCLUDED
!define JIETUTIE_OWNERSHIP_INCLUDED
!include "LogicLib.nsh"

; Pure string/path policy shared with the silent, registry-free policy probe.
; RESULT must not be $R0..$R7. No registry, file deletion or shortcut operations here.
; Require both registrations to agree before removing shared product registrations.
!macro IsJieTuTieInstallationOwner OWN_DIR REGISTERED_DIR UNINSTALL_COMMAND RESULT
    Push $R0
    Push $R1
    Push $R2
    Push $R3
    Push $R4
    Push $R5
    Push $R6
    Push $R7
    StrCpy $R0 "${OWN_DIR}"
    StrCpy $R1 "${REGISTERED_DIR}"
    StrCpy $R2 "${UNINSTALL_COMMAND}"
    StrCpy ${RESULT} 0
    ${If} $R0 != ""
    ${AndIf} $R1 != ""
        StrLen $R5 $R2
        StrCpy $R6 $R2 1
        StrCpy $R7 $R2 1 -1
        ${If} $R5 > 2
        ${AndIf} $R6 == '$\"'
        ${AndIf} $R7 == '$\"'
            StrCpy $R2 $R2 -1 1
            GetFullPathName $R3 "$R0\JieTuTie.exe"
            GetFullPathName $R4 "$R1\JieTuTie.exe"
            ${If} $R3 != ""
            ${AndIf} $R3 == $R4
                GetFullPathName $R5 "$R0\Uninstall.exe"
                GetFullPathName $R6 "$R2"
                ${If} $R5 != ""
                ${AndIf} $R5 == $R6
                    StrCpy ${RESULT} 1
                ${EndIf}
            ${EndIf}
        ${EndIf}
    ${EndIf}
    Pop $R7
    Pop $R6
    Pop $R5
    Pop $R4
    Pop $R3
    Pop $R2
    Pop $R1
    Pop $R0
!macroend
!endif
