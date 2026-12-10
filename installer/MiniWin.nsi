; MiniWin - per-user installer (no admin). Built by build.bat (makensis -DVERSION=<version from MiniWin.csproj>).
; /S = silent (used by the app's one-click update): keeps the previous choices and opens MiniWin at the end
Unicode true
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!define APP "MiniWin"
!define EXE "MiniWin.exe"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MiniWin"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${APP} ${VERSION}"
OutFile "..\dist\MiniWin-Setup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\MiniWin"
InstallDirRegKey HKCU "${UNINST_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${APP} ${VERSION} · ElChefZ"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "CompanyName" "ElChefZ"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "MIT License - ElChefZ"

!include "MUI2.nsh"
!define MUI_ICON "..\assets\MiniWin.ico"
!define MUI_UNICON "..\assets\MiniWin.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_COMPONENTSPAGE_NODESC

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "Spanish"

LangString S_APP ${LANG_ENGLISH} "MiniWin (required)"
LangString S_APP ${LANG_PORTUGUESEBR} "MiniWin (obrigatório)"
LangString S_APP ${LANG_SPANISH} "MiniWin (obligatorio)"
LangString S_DESK ${LANG_ENGLISH} "Desktop shortcut"
LangString S_DESK ${LANG_PORTUGUESEBR} "Atalho na área de trabalho"
LangString S_DESK ${LANG_SPANISH} "Acceso directo en el escritorio"
LangString S_AUTO ${LANG_ENGLISH} "Start with Windows"
LangString S_AUTO ${LANG_PORTUGUESEBR} "Iniciar com o Windows"
LangString S_AUTO ${LANG_SPANISH} "Iniciar con Windows"
LangString S_KEEP ${LANG_ENGLISH} "Also delete your MiniWin settings (config.json, layouts)?"
LangString S_KEEP ${LANG_PORTUGUESEBR} "Apagar também suas configurações do MiniWin (config.json, layouts)?"
LangString S_KEEP ${LANG_SPANISH} "¿Borrar también tu configuración de MiniWin (config.json, diseños)?"

LangString S_CP ${LANG_ENGLISH} "Also install CleanPano: PC cleaner (GitHub download)"
LangString S_CP ${LANG_PORTUGUESEBR} "Instalar também o CleanPano: limpador de PC (baixa do GitHub)"
LangString S_CP ${LANG_SPANISH} "Instalar también CleanPano: limpiador de PC (descarga de GitHub)"
LangString S_CWV ${LANG_ENGLISH} "Also install CleanWinVista: dock for Windows 11 (GitHub download)"
LangString S_CWV ${LANG_PORTUGUESEBR} "Instalar também o CleanWinVista: dock para Windows 11 (baixa do GitHub)"
LangString S_CWV ${LANG_SPANISH} "Instalar también CleanWinVista: dock para Windows 11 (descarga de GitHub)"
LangString SibDl ${LANG_ENGLISH} "Downloading from GitHub:"
LangString SibDl ${LANG_PORTUGUESEBR} "Baixando do GitHub:"
LangString SibDl ${LANG_SPANISH} "Descargando de GitHub:"
LangString SibFail ${LANG_ENGLISH} "Could not download"
LangString SibFail ${LANG_PORTUGUESEBR} "Não foi possível baixar o"
LangString SibFail ${LANG_SPANISH} "No se pudo descargar"

; other apps by the same author (CleanPano, CleanWinVista): see siblings.nsh
!define SIB_SELF "MiniWin"
!include "siblings.nsh"

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
  Call SibInit
FunctionEnd

; one-click (silent) update: opens the new version as soon as it finishes
Function .onInstSuccess
  ${If} ${Silent}
    Exec '"$INSTDIR\${EXE}"'
  ${EndIf}
FunctionEnd

; they open after this wizard closes, one at a time
Function .onGUIEnd
  !insertmacro SIB_RUN $SibRun1
  !insertmacro SIB_RUN $SibRun2
FunctionEnd

; closes the running MiniWin properly (gives back the windows and the taskbar)
; and waits for it to really exit (up to ~10 s) before replacing the .exe — also used by the one-click update
!macro CloseMiniWin
  IfFileExists "$INSTDIR\${EXE}" 0 +2
    ExecWait '"$INSTDIR\${EXE}" --exit'
  StrCpy $1 0
  ${Do}
    FindWindow $0 "MiniWinMain"
    ${If} $0 == 0
    ${OrIf} $1 >= 40
      ${Break}
    ${EndIf}
    Sleep 250
    IntOp $1 $1 + 1
  ${Loop}
  Sleep 300
!macroend

Section "!$(S_APP)" SecApp
  SectionIn RO
  !insertmacro CloseMiniWin
  SetOutPath "$INSTDIR"
  File "..\dist\${EXE}"
  File "..\LICENSE"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "Publisher" "ElChefZ"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "URLInfoAbout" "https://github.com/ElChefZ/MiniWin"
  WriteRegStr HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "EstimatedSize" 200
SectionEnd

Section "$(S_DESK)" SecDesk
  ; in the silent update, only recreate the shortcut if it already existed
  ${If} ${Silent}
  ${AndIfNot} ${FileExists} "$DESKTOP\${APP}.lnk"
    Return
  ${EndIf}
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

Section /o "$(S_AUTO)" SecAuto
  WriteRegStr HKCU "${RUN_KEY}" "${APP}" '"$INSTDIR\${EXE}"'
SectionEnd

; optional and unticked: download the latest version from GitHub only if the user ticks them
Section /o "$(S_CP)" SecCP
  !insertmacro SIB_DOWNLOAD "CleanPano" "CleanPano/CleanPano" "CleanPano-Setup" $SibRun1
SectionEnd

Section /o "$(S_CWV)" SecCWV
  !insertmacro SIB_DOWNLOAD "CleanWinVista" "CleanPano/CleanWinVista" "CleanWinVista-Setup" $SibRun2
SectionEnd

; always shown (if the app is already installed, it updates it); CleanPano needs 64-bit Windows and CleanWinVista needs 64-bit Windows 11
Function SibInit
  StrCpy $SibRun1 ""
  StrCpy $SibRun2 ""
  ${IfNot} ${RunningX64}
    !insertmacro SIB_HIDE ${SecCP}
    !insertmacro SIB_HIDE ${SecCWV}
  ${ElseIfNot} ${AtLeastBuild} 22000
    !insertmacro SIB_HIDE ${SecCWV}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  !insertmacro CloseMiniWin
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegValue HKCU "${RUN_KEY}" "${APP}"
  DeleteRegKey HKCU "${UNINST_KEY}"
  IfSilent done
  MessageBox MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION "$(S_KEEP)" IDNO done
    RMDir /r "$APPDATA\MiniWin"
  done:
SectionEnd

Function un.onInit
  !insertmacro MUI_UNGETLANGUAGE
FunctionEnd
