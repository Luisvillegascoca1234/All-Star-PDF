Target x86-unicode
RequestExecutionLevel user

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"

!define APP_ID "All-Star-PDF-${ARCH}"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}"
!if "${ARCH}" == "x86"
  !define APP_NAME "All-Star PDF (32 bits)"
!else
  !define APP_NAME "All-Star PDF"
!endif

Name "${APP_NAME}"
OutFile "${SETUP_EXE}"
InstallDir "$LOCALAPPDATA\Programs\${APP_NAME}"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
SetCompressor /SOLID zlib
CRCCheck force
BrandingText "All-Star PDF"

VIProductVersion "${VERSION_FILE}"
VIAddVersionKey /LANG=3082 "ProductName" "All-Star PDF"
VIAddVersionKey /LANG=3082 "FileDescription" "Instalador de ${APP_NAME}"
VIAddVersionKey /LANG=3082 "FileVersion" "${VERSION_TEXT}"
VIAddVersionKey /LANG=3082 "ProductVersion" "${VERSION_TEXT}"
VIAddVersionKey /LANG=3082 "CompanyName" "All-Star PDF"
VIAddVersionKey /LANG=3082 "LegalCopyright" "All-Star PDF"

!define MUI_ICON "AllStarPdf.ico"
!define MUI_UNICON "AllStarPdf.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\All-Star PDF.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Spanish"

!macro SetupMutex
  System::Call 'kernel32::CreateMutexW(p 0, i 0, w "Local\${APP_ID}-Setup") p .r0 ?e'
  Pop $1
  ${If} $0 == 0
  ${OrIf} $1 == 183
    MessageBox MB_ICONEXCLAMATION|MB_OK "Ya hay otra instalación o desinstalación en curso." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
!macroend

!macro CheckAppClosed
  ${If} ${FileExists} "$INSTDIR\All-Star PDF.exe"
    ClearErrors
    FileOpen $0 "$INSTDIR\All-Star PDF.exe" a
    ${If} ${Errors}
      MessageBox MB_ICONEXCLAMATION|MB_OK "Cierra All-Star PDF e inténtalo de nuevo." /SD IDOK
      SetErrorLevel 2
      Abort
    ${EndIf}
    FileClose $0
  ${EndIf}
!macroend

!macro NormalizeInstallDirectory badPath
  System::Call 'kernel32::GetFullPathNameW(w "$INSTDIR", i ${NSIS_MAX_STRLEN}, w .r1, p 0) i .r0'
  ${If} $0 <= 3
  ${OrIf} $0 >= ${NSIS_MAX_STRLEN}
    Goto ${badPath}
  ${EndIf}
  StrCpy $2 $1 1 -1
  ${If} $2 == "\"
    StrCpy $1 $1 -1
  ${EndIf}
  StrCpy $INSTDIR $1
!macroend

Function .onInit
  SetShellVarContext current
  SetRegView 32
  !insertmacro SetupMutex
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP|MB_OK "All-Star PDF requiere Windows 10 o Windows 11." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
!if "${ARCH}" == "x64"
  ${IfNot} ${IsNativeAMD64}
    MessageBox MB_ICONSTOP|MB_OK "Este instalador requiere un procesador Intel o AMD y Windows de 64 bits." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
!endif
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_ICONSTOP|MB_OK "Instala Microsoft .NET Framework 4.8 y después vuelve a abrir este instalador." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
FunctionEnd

Function CheckInstallDirectory
  !insertmacro NormalizeInstallDirectory directoryInvalid
  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  ${If} $1 != ""
  ${AndIf} $INSTDIR != $1
    MessageBox MB_ICONSTOP|MB_OK "Ya hay una instalación de esta edición en otra carpeta. Usa la ubicación registrada o desinstálala primero." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}

  IfFileExists "$INSTDIR\.all-star-pdf" inspectMarker
  ClearErrors
  FindFirst $1 $2 "$INSTDIR\*"
  IfErrors directoryReady
  ${DoWhile} $2 != ""
    ${If} $2 != "."
    ${AndIf} $2 != ".."
      FindClose $1
      Goto directoryInvalid
    ${EndIf}
    FindNext $1 $2
    ${If} ${Errors}
      ${ExitDo}
    ${EndIf}
  ${Loop}
  FindClose $1
  Goto directoryReady

inspectMarker:
  ClearErrors
  FileOpen $1 "$INSTDIR\.all-star-pdf" r
  IfErrors directoryInvalid
  FileRead $1 $2
  FileClose $1
  StrCmp $2 "${APP_ID}" directoryReady

directoryInvalid:
  MessageBox MB_ICONSTOP|MB_OK "La carpeta de destino ya contiene archivos de otra instalación o del usuario." /SD IDOK
  SetErrorLevel 2
  Abort

directoryReady:
  ClearErrors
FunctionEnd

Section "All-Star PDF" SEC_APP
  Call CheckInstallDirectory
  !insertmacro CheckAppClosed
  ClearErrors
  SetOutPath "$INSTDIR"
  IfErrors installFailed
  FileOpen $0 "$INSTDIR\.all-star-pdf" w
  IfErrors installFailed
  FileWrite $0 "${APP_ID}"
  FileClose $0
  IfErrors installFailed
  File /r "${PAYLOAD}\*"
  IfErrors installFailed
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Desinstalar.exe"
  IfErrors installFailed
  CreateShortCut "$SMPROGRAMS\${APP_NAME}.lnk" "$INSTDIR\All-Star PDF.exe"
  IfErrors installFailed

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION_TEXT}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "All-Star PDF"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\All-Star PDF.exe,0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Desinstalar.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Desinstalar.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  SectionGetSize ${SEC_APP} $0
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" $0
  IfErrors installFailed
  Goto installDone

installFailed:
  MessageBox MB_ICONSTOP|MB_OK "No se pudo completar la instalación. Comprueba el espacio disponible y los permisos de la carpeta." /SD IDOK
  SetErrorLevel 2
  Abort
installDone:
SectionEnd

Function un.onInit
  SetShellVarContext current
  SetRegView 32
  !insertmacro SetupMutex
  !insertmacro NormalizeInstallDirectory invalidUninstallDirectory
  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $INSTDIR $1 0 invalidUninstallDirectory
  ClearErrors
  FileOpen $1 "$INSTDIR\.all-star-pdf" r
  IfErrors invalidUninstallDirectory
  FileRead $1 $2
  FileClose $1
  StrCmp $2 "${APP_ID}" verifiedUninstallDirectory

invalidUninstallDirectory:
  MessageBox MB_ICONSTOP|MB_OK "No se pudo verificar la carpeta registrada de esta instalación." /SD IDOK
  SetErrorLevel 2
  Abort

verifiedUninstallDirectory:
FunctionEnd

Section "Uninstall"
  !insertmacro CheckAppClosed
  ClearErrors
  !include "${REMOVE_FILES}"
  IfErrors uninstallFailed
  Delete "$SMPROGRAMS\${APP_NAME}.lnk"
  IfErrors uninstallFailed
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  IfErrors uninstallFailed
  Delete "$INSTDIR\.all-star-pdf"
  Delete "$INSTDIR\Desinstalar.exe"
  !include "${REMOVE_DIRS}"
  RMDir "$INSTDIR"
  Goto uninstallDone

uninstallFailed:
  MessageBox MB_ICONSTOP|MB_OK "No se pudieron quitar todos los archivos. Cierra All-Star PDF e inténtalo de nuevo." /SD IDOK
  SetErrorLevel 2
  Abort
uninstallDone:
SectionEnd
