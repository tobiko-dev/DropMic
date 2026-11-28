Unicode True
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
Name "DropMic"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\DropMic"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 16
ShowInstDetails nevershow
!define MUI_ICON "${PAYLOAD}/DropMic.ico"
!define MUI_WELCOMEPAGE_TITLE "Install DropMic"
!define MUI_WELCOMEPAGE_TEXT "Send an audio or video file to a microphone input on this PC. DropMic will appear in Start.$\r$\n$\r$\nFor a personal home PC, open DropMic and select Set up VAC Lite to install the signed microphone once."
!define MUI_FINISHPAGE_RUN "$INSTDIR\DropMic.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open DropMic"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "DropMic requires x64 Windows."
    Abort
  ${EndIf}
FunctionEnd

Section "DropMic"
  SetShellVarContext current
  SetRegView 64
  SetOutPath "$INSTDIR"
  File "${PAYLOAD}/DropMic.exe"
  File "${PAYLOAD}/DropMic.exe.config"
  File "${PAYLOAD}/NAudio.Core.dll"
  File "${PAYLOAD}/NAudio.Wasapi.dll"
  File "${PAYLOAD}/QuickStart.txt"
  SetOutPath "$INSTDIR\Media"
  File "${PAYLOAD}/Media/ffmpeg.exe"
  File "${PAYLOAD}/Media/ffprobe.exe"
  SetOutPath "$INSTDIR\Microphone"
  File "${PAYLOAD}/Microphone/vac471lite.zip"
  SetOutPath "$INSTDIR\Notices"
  File /r "${PAYLOAD}/Notices/*"
  SetOutPath "$INSTDIR\Source"
  File "${PAYLOAD}/Source/ffmpeg-8.1.3.tar.xz"
  File "${PAYLOAD}/Source/build-media.sh"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\DropMic.lnk" "$INSTDIR\DropMic.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMicPlayer" "DisplayName" "DropMic"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMicPlayer" "DisplayVersion" "0.1.0"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMicPlayer" "DisplayIcon" '"$INSTDIR\DropMic.exe"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMicPlayer" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  SetRegView 64
  Delete "$SMPROGRAMS\DropMic.lnk"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMicPlayer"
  DeleteRegValue HKCU "Software\DropMic" "Microphone"
  DeleteRegKey /ifempty HKCU "Software\DropMic"
  Delete "$INSTDIR\DropMic.exe"
  Delete "$INSTDIR\DropMic.exe.config"
  Delete "$INSTDIR\NAudio.Core.dll"
  Delete "$INSTDIR\NAudio.Wasapi.dll"
  Delete "$INSTDIR\QuickStart.txt"
  Delete "$INSTDIR\Media\ffmpeg.exe"
  Delete "$INSTDIR\Media\ffprobe.exe"
  RMDir "$INSTDIR\Media"
  Delete "$INSTDIR\Microphone\vac471lite.zip"
  RMDir "$INSTDIR\Microphone"
  Delete "$INSTDIR\Source\ffmpeg-8.1.3.tar.xz"
  Delete "$INSTDIR\Source\build-media.sh"
  RMDir "$INSTDIR\Source"
  Delete "$INSTDIR\Notices\Components.txt"
  Delete "$INSTDIR\Notices\FFmpeg-LGPL.txt"
  Delete "$INSTDIR\Notices\Microsoft-MS-PL.txt"
  Delete "$INSTDIR\Notices\NAudio-MIT.txt"
  RMDir "$INSTDIR\Notices"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
