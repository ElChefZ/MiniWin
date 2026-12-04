; MiniWin - instalador por usuario (sem admin). Build: makensis -DVERSION=0.21.0 installer/MiniWin.nsi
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

; outros apps do mesmo autor (CleanPano, CleanWinVista): ver siblings.nsh
!define SIB_SELF "MiniWin"
!include "siblings.nsh"

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
  Call SibInit
FunctionEnd

; abrem depois que este assistente fecha, um de cada vez
Function .onGUIEnd
  !insertmacro SIB_RUN $SibRun1
  !insertmacro SIB_RUN $SibRun2
FunctionEnd

; fecha o MiniWin aberto do jeito certo (devolve as janelas e a barra de tarefas)
!macro CloseMiniWin
  IfFileExists "$INSTDIR\${EXE}" 0 +3
    ExecWait '"$INSTDIR\${EXE}" --exit'
    Sleep 500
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
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

Section /o "$(S_AUTO)" SecAuto
  WriteRegStr HKCU "${RUN_KEY}" "${APP}" '"$INSTDIR\${EXE}"'
SectionEnd

; opcionais e desmarcados: baixam a última versão do GitHub só se o usuário marcar
Section /o "$(S_CP)" SecCP
  !insertmacro SIB_DOWNLOAD "CleanPano" "CleanPano/CleanPano" "CleanPano-Setup" $SibRun1
SectionEnd

Section /o "$(S_CWV)" SecCWV
  !insertmacro SIB_DOWNLOAD "CleanWinVista" "CleanPano/CleanWinVista" "CleanWinVista-Setup" $SibRun2
SectionEnd

; aparecem sempre (se o app já estiver instalado, serve para atualizar); CleanPano pede Windows 64 bits e o CleanWinVista, Windows 11 64 bits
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
