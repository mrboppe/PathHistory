Unicode true
RequestExecutionLevel user
SetCompressor /SOLID zlib
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "${DeleteList}"

Name "PathHistory"
OutFile "${SetupPath}"
InstallDir "$LOCALAPPDATA\Programs\PathHistory"
InstallDirRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PathHistory" "InstallLocation"
VIProductVersion "${Version}.0"
VIAddVersionKey "ProductName" "PathHistory"
VIAddVersionKey "CompanyName" "PathHistory"
VIAddVersionKey "FileDescription" "PathHistory per-user installer"
VIAddVersionKey "FileVersion" "${Version}"
VIAddVersionKey "ProductVersion" "${Version}"
VIAddVersionKey "LegalCopyright" "PathHistory"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\PathHistory.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PathHistory"
!define WEBVIEW_KEY "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "PathHistory requires a 64-bit version of Windows."
    Abort
  ${EndIf}
  !if "${Runtime}" == "win-arm64"
    ${IfNot} ${IsNativeARM64}
      MessageBox MB_OK|MB_ICONSTOP "This installer requires Windows on ARM64."
      Abort
    ${EndIf}
  !endif
  Call RequireClosed
FunctionEnd

Function RequireClosed
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\PathHistory.Desktop") p.r0'
  ${If} $0 != 0
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_OK|MB_ICONSTOP "Exit PathHistory from its system tray menu, then run setup again."
    Abort
  ${EndIf}
FunctionEnd

Function EnsureWebView
  SetRegView 32
  ReadRegStr $0 HKLM "${WEBVIEW_KEY}" "pv"
  ReadRegStr $1 HKCU "${WEBVIEW_KEY}" "pv"
  ${If} $0 != ""
  ${AndIf} $0 != "0.0.0.0"
    Return
  ${EndIf}
  ${If} $1 != ""
  ${AndIf} $1 != "0.0.0.0"
    Return
  ${EndIf}
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "/oname=MicrosoftEdgeWebView2Setup.exe" "${Bootstrapper}"
  ExecWait '"$PLUGINSDIR\MicrosoftEdgeWebView2Setup.exe" /silent /install' $0
  ReadRegStr $0 HKLM "${WEBVIEW_KEY}" "pv"
  ReadRegStr $1 HKCU "${WEBVIEW_KEY}" "pv"
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    ${If} $1 == ""
    ${OrIf} $1 == "0.0.0.0"
      MessageBox MB_OK|MB_ICONSTOP "Microsoft Edge WebView2 Runtime could not be installed. Install the Evergreen Runtime and run setup again."
      Abort
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "PathHistory" Main
  SectionIn RO
  Call RequireClosed
  Call EnsureWebView
  SetOutPath "$INSTDIR"
  File /r "${PublishDir}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateDirectory "$SMPROGRAMS\PathHistory"
  CreateShortcut "$SMPROGRAMS\PathHistory\PathHistory.lnk" "$INSTDIR\PathHistory.exe"
  CreateShortcut "$SMPROGRAMS\PathHistory\Uninstall PathHistory.lnk" "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "PathHistory"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${Version}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\PathHistory.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section /o "Desktop shortcut" Shortcut
  CreateShortcut "$DESKTOP\PathHistory.lnk" "$INSTDIR\PathHistory.exe"
SectionEnd

Section /o "Start PathHistory when I sign in" Startup
  ExecWait '"$INSTDIR\PathHistory.exe" --enable-startup'
SectionEnd

Function un.onInit
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\PathHistory.Desktop") p.r0'
  ${If} $0 != 0
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_OK|MB_ICONSTOP "Exit PathHistory from its system tray menu, then run uninstall again."
    Abort
  ${EndIf}
FunctionEnd

Section "Uninstall"
  DeleteRegValue HKCU "${RUN_KEY}" "PathHistory"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  Delete "$DESKTOP\PathHistory.lnk"
  Delete "$SMPROGRAMS\PathHistory\PathHistory.lnk"
  Delete "$SMPROGRAMS\PathHistory\Uninstall PathHistory.lnk"
  RMDir "$SMPROGRAMS\PathHistory"
  !insertmacro RemovePublishedFiles
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  IfSilent KeepData
  IfFileExists "$LOCALAPPDATA\PathHistory\history.db" 0 KeepData
  MessageBox MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION "Remove PathHistory's locally stored history and settings?" IDNO KeepData
  RMDir /r "$LOCALAPPDATA\PathHistory"
  KeepData:
SectionEnd
