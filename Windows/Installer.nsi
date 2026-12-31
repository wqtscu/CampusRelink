Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "FileFunc.nsh"
!include "Win\COM.nsh"

!define STARTUP "Software\Microsoft\Windows\CurrentVersion\Run"
!define UNINSTALL "Software\Microsoft\Windows\CurrentVersion\Uninstall\LightLink"
!define VERSION "1.0.13"
!ifdef NSIS_WIN32_MAKENSIS
  !define OUTPUT_SEPARATOR "\"
!else
  !define OUTPUT_SEPARATOR "/"
!endif

Name "校园续连"
OutFile "${OUT_DIR}${OUTPUT_SEPARATOR}CampusRelink-Windows-${VERSION}-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\LightLink"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "校园续连"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "校园续连"
VIAddVersionKey /LANG=2052 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=2052 "FileDescription" "校园续连安装程序"
VIAddVersionKey /LANG=2052 "LegalCopyright" "校园续连"
!define MUI_ICON "../Shared/Art/LightLink.ico"
!define MUI_UNICON "../Shared/Art/LightLink.ico"
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "校园续连已安装"
!define MUI_FINISHPAGE_RUN "$INSTDIR\LightLink.exe"
!define MUI_FINISHPAGE_RUN_TEXT "打开校园续连"
!insertmacro MUI_PAGE_FINISH
!define MUI_PAGE_CUSTOMFUNCTION_PRE un.SkipConfirmed
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
  SetShellVarContext current
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONINFORMATION "需要 Windows 10 或 Windows 11。"
    Abort
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_ICONINFORMATION "需要 .NET Framework 4.8 或更高版本。"
    Abort
  ${EndIf}
FunctionEnd

Section "校园续连"
  SetOutPath "$INSTDIR"
  SetOverwrite on
  ClearErrors
  File /oname=LightLink.exe "${OUT_DIR}${OUTPUT_SEPARATOR}CampusRelink.exe"
  ${If} ${Errors}
    MessageBox MB_ICONEXCLAMATION "无法更新文件。请从托盘退出校园续连后重试。"
    Abort
  ${EndIf}
  ReadRegStr $0 HKCU "${UNINSTALL}" "DisplayVersion"
  ${If} $0 == "0.2.0"
    Delete "$INSTDIR\LightLink.exe.config"
    ReadRegStr $1 HKCU "${STARTUP}" "LightLink"
    ${If} $1 == '$\"$INSTDIR\LightLink.exe$\" --background'
      WriteRegStr HKCU "${STARTUP}" "LightLinkCampus" '$\"$INSTDIR\LightLink.exe$\" --background'
      DeleteRegValue HKCU "${STARTUP}" "LightLink"
    ${EndIf}
    Delete "$SMPROGRAMS\轻连\卸载轻连.lnk"
    Delete "$SMPROGRAMS\轻连\轻连.lnk"
    RMDir "$SMPROGRAMS\轻连"
  ${EndIf}
  Delete "$SMPROGRAMS\轻连.lnk"
  Call CheckPreviousShortcut
  ${If} $4 == 1
    Delete "$SMPROGRAMS\银杏连.lnk"
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\校园续连.lnk" "$INSTDIR\LightLink.exe"
  WriteRegStr HKCU "${UNINSTALL}" "DisplayName" "校园续连"
  WriteRegStr HKCU "${UNINSTALL}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL}" "DisplayIcon" "$INSTDIR\LightLink.exe"
  WriteRegStr HKCU "${UNINSTALL}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
SectionEnd

Function un.onInit
  SetShellVarContext current
  ReadRegStr $0 HKCU "${UNINSTALL}" "UninstallString"
  ${If} $0 != '$\"$INSTDIR\Uninstall.exe$\"'
    MessageBox MB_ICONEXCLAMATION "此副本与已登记的安装位置不一致。" /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
FunctionEnd

Function un.SkipConfirmed
  ${GetParameters} $0
  ${If} $0 == "/FROMAPP"
    SetAutoClose true
    Abort
  ${EndIf}
FunctionEnd

; Leave a same-named shortcut alone if its target was changed.
!macro CheckAppShortcut FUNCTION_NAME SHORTCUT
Function ${FUNCTION_NAME}
  StrCpy $4 0
  IfFileExists "$SMPROGRAMS\${SHORTCUT}.lnk" 0 done
  !insertmacro ComHlpr_CreateInProcInstance ${CLSID_ShellLink} ${IID_IShellLink} r0 ""
  ${If} $0 P<> 0
    ${IUnknown::QueryInterface} $0 '("${IID_IPersistFile}",.r1)'
    ${If} $1 P<> 0
      ${IPersistFile::Load} $1 '("$SMPROGRAMS\${SHORTCUT}.lnk",0).r2'
      ${If} $2 = 0
        ${IShellLink::GetPath} $0 '(.r3,${NSIS_MAX_STRLEN},0,4).r2'
        ${If} $2 = 0
        ${AndIf} $3 == "$INSTDIR\LightLink.exe"
          StrCpy $4 1
        ${EndIf}
      ${EndIf}
      ${IUnknown::Release} $1 ""
    ${EndIf}
    ${IUnknown::Release} $0 ""
  ${EndIf}
  done:
FunctionEnd

!macroend
!insertmacro CheckAppShortcut CheckPreviousShortcut "银杏连"
!insertmacro CheckAppShortcut un.CheckShortcut "校园续连"

Section "Uninstall"
  Call un.CheckShortcut
  ; Settings can start the uninstaller while the tray application is running.
  IfFileExists "$INSTDIR\LightLink.exe" 0 removed
  ExecWait '"$INSTDIR\LightLink.exe" --exit-for-uninstall'
  StrCpy $1 0
  retry:
    ClearErrors
    Delete "$INSTDIR\LightLink.exe"
    IfErrors 0 removed
    IntOp $1 $1 + 1
    IntCmp $1 40 locked
    Sleep 125
    Goto retry
  locked:
    MessageBox MB_ICONEXCLAMATION "无法移除正在使用的文件。请从托盘退出校园续连后重试。" /SD IDOK
    SetErrorLevel 1
    Abort
  removed:
  ReadRegStr $0 HKCU "${STARTUP}" "LightLinkCampus"
  ${If} $0 == '$\"$INSTDIR\LightLink.exe$\" --background'
    DeleteRegValue HKCU "${STARTUP}" "LightLinkCampus"
  ${EndIf}
  ${If} $4 == 1
    Delete "$SMPROGRAMS\校园续连.lnk"
  ${EndIf}
  Delete "$INSTDIR\Uninstall.exe"
  DeleteRegKey HKCU "${UNINSTALL}"
  RMDir "$INSTDIR"
SectionEnd
