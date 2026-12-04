; Outros apps do mesmo autor: opcionais, desmarcados, baixados do GitHub Releases na hora (nada embutido).
; O .nsi que inclui este arquivo define SIB_SELF (nome deste app) e as LangStrings SibDl / SibFail.
; Defina SIB_DEELEVATE quando o instalador roda como administrador: os outros abrem sem elevacao (via Explorer).
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"
ReserveFile "sibling.ps1"
Var SibRun1
Var SibRun2

; Baixa o instalador da ultima release para %TEMP%. OUTVAR = caminho do .exe, ou "" se falhou (avisa e segue).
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

; Abre o instalador baixado, com a tela dele (nunca silencioso). Chamar em .onGUIEnd.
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

; Tira a opcao da lista (ja instalado ou Windows incompativel).
!macro SIB_HIDE SEC
  SectionSetFlags ${SEC} 0
  SectionSetText ${SEC} ""
!macroend
