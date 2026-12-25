; One-file installer for GpuLog. Run build/publish.ps1 first.
; The service already knows how to install itself, so this unpacks the two
; programs to a temp folder and runs "GpuLogService.exe --install".
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\GpuLog"

Name "GpuLog"
OutFile "..\artifacts\GpuLog-Setup.exe"
InstallDir "$PROGRAMFILES64\GpuLog"
RequestExecutionLevel admin
SetCompressor /SOLID lzma

!define MUI_ICON "..\src\GpuLog.Viewer\Assets\gpulog.ico"
!define MUI_UNICON "..\src\GpuLog.Viewer\Assets\gpulog.ico"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Open GpuLog"
!define MUI_FINISHPAGE_RUN_FUNCTION OpenViewer

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "GpuLog needs 64-bit Windows 10 or newer."
    Abort
  ${EndIf}
FunctionEnd

Function OpenViewer
  ; Go through Explorer so the window does not run as administrator.
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\GpuLog.exe"'
FunctionEnd

Section "Install"
  ; An open window would keep GpuLog.exe locked during an upgrade.
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM GpuLog.exe'
  Pop $0

  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "..\artifacts\win-x64\GpuLog.exe"
  File "..\artifacts\win-x64\GpuLogService.exe"

  DetailPrint "Installing the GpuLog service..."
  ExecWait '"$PLUGINSDIR\GpuLogService.exe" --install' $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "GpuLog could not be installed. See C:\ProgramData\GpuLog\install.log." /SD IDOK
    Abort
  ${EndIf}

  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  SetRegView 64
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayName" "GpuLog"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\GpuLog.exe"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "Publisher" "Raminel Nunez"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoRepair" 1
  ; Leave the temp folder so it can be cleaned up.
  SetOutPath "$TEMP"
SectionEnd

Section "Uninstall"
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM GpuLog.exe'
  Pop $0
  ; Removes the service and shortcut, then deletes the folder a few seconds later.
  ExecWait '"$INSTDIR\GpuLogService.exe" --uninstall' $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "GpuLog could not be removed. See C:\ProgramData\GpuLog\install.log." /SD IDOK
    Abort
  ${EndIf}
  SetRegView 64
  DeleteRegKey HKLM "${UNINSTALL_KEY}"
SectionEnd
