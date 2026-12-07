; Other apps by the same author: optional, unticked, downloaded from GitHub Releases at install time (nothing bundled).
; The .nsi that includes this file defines SIB_SELF (this app's name) and the LangStrings SibDl / SibFail.
; Define SIB_DEELEVATE when the installer runs as administrator: the others open without elevation (through Explorer).
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"
ReserveFile "sibling.ps1"
Var SibRun1
Var SibRun2

; Downloads the latest release installer to %TEMP%. OUTVAR = path of the .exe, or "" if it failed (warns and carries on).
!macro SIB_DOWNLOAD NAME REPO PREFIX OUTVAR
  InitPluginsDir
  File "/oname=$PLUGINSDIR\sibling.ps1" "sibling.ps1"
  CreateDirectory "$TEMP\${SIB_SELF}-setup"
  StrCpy ${OUTVAR} "$TEMP\${SIB_SELF}-setup\${PREFIX}.exe"
  Delete "${OUTVAR}"
  DetailPrint "$(SibDl) ${NAME}..."
  nsExec::Exec /TIMEOUT=900000 '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\sibling.ps1" -Repo "${REPO}" -Prefix "${PREFIX}" -Dest "${OUTVAR}"'
  Pop $0
  ${If} $0 != 0
  ${OrIfNot} ${FileExists} "${OUTVAR}"
    StrCpy ${OUTVAR} ""
    DetailPrint "$(SibFail) ${NAME} ($0)"
    MessageBox MB_OK|MB_ICONEXCLAMATION "$(SibFail) ${NAME}.$\n$\ngithub.com/${REPO}" /SD IDOK
  ${EndIf}
!macroend

; Opens the downloaded installer with its own screens (never silent). Call it in .onGUIEnd.
!macro SIB_RUN VAR
  ${If} ${VAR} != ""
  ${AndIf} ${FileExists} "${VAR}"
    !ifdef SIB_DEELEVATE
      Exec '"$WINDIR\explorer.exe" "${VAR}"'
      Sleep 1500
    !else
      ExecShellWait "open" "${VAR}"
    !endif
  ${EndIf}
!macroend

; Removes the option from the list (already installed or incompatible Windows).
!macro SIB_HIDE SEC
  SectionSetFlags ${SEC} 0
  SectionSetText ${SEC} ""
!macroend
