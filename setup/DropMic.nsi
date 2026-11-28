Unicode True
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!ifndef PAYLOAD
!error "Set PAYLOAD to the prepared release directory."
!endif
!ifndef OUTPUT
!define OUTPUT "DropMic-Setup-x64.exe"
!endif
Name "DropMic"
OutFile "${OUTPUT}"
RequestExecutionLevel admin
InstallDir "$PROGRAMFILES64\DropMic"
ShowInstDetails show
ShowUninstDetails show
SetCompressor /SOLID lzma
!ifdef DEVBUILD
!define MUI_WELCOMEPAGE_TEXT "This developer build contains the DropMic player and a development-signed Windows microphone driver. It is for a configured Windows driver test machine. An ordinary Windows 11 installation requires a Microsoft release-signed driver."
!endif
!define MUI_FINISHPAGE_TEXT "Open DropMic from Start. In your chat or recording app, select Microphone (DropMic Audio) as the input device. Drop an audio or video file into DropMic to begin."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "DropMic requires x64 Windows 11." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section "DropMic"
  SetShellVarContext all
  SetRegView 64
  InitPluginsDir
  SetOutPath "$PLUGINSDIR\driver"
  File "${PAYLOAD}/Driver/DropMicAudio.inf"
  File "${PAYLOAD}/Driver/DropMicAudio.sys"
  File "${PAYLOAD}/Driver/DropMicAudio.cat"
  File "${PAYLOAD}/DropMicDevice.exe"
  DetailPrint "Installing DropMic Microphone"
  nsExec::ExecToStack '"$PLUGINSDIR\driver\DropMicDevice.exe" install "$PLUGINSDIR\driver\DropMicAudio.inf"'
  Pop $0
  Pop $1
  ${If} $0 == 3010
    SetRebootFlag true
  ${ElseIf} $0 != 0
    MessageBox MB_ICONSTOP "Windows could not start the DropMic driver.$\r$\n$\r$\n$1$\r$\nA stock Windows installation requires a Microsoft release-signed driver. Developer builds require a configured Windows driver test machine." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  SetOutPath "$INSTDIR"
  File "${PAYLOAD}/DropMic.exe"
  File "${PAYLOAD}/DropMic.exe.config"
  File "${PAYLOAD}/NAudio.Core.dll"
  File "${PAYLOAD}/NAudio.Wasapi.dll"
  File "${PAYLOAD}/DropMicDevice.exe"
  SetOutPath "$INSTDIR\Media"
  File "${PAYLOAD}/Media/ffmpeg.exe"
  File "${PAYLOAD}/Media/ffprobe.exe"
  SetOutPath "$INSTDIR\Notices"
  File /r "${PAYLOAD}/Notices/*"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\DropMic.lnk" "$INSTDIR\DropMic.exe"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMic" "DisplayName" "DropMic"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMic" "DisplayVersion" "0.1.0"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMic" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  SetRegView 64
  nsExec::ExecToStack '"$INSTDIR\DropMicDevice.exe" remove'
  Pop $0
  Pop $1
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "Windows could not remove the DropMic device.$\r$\n$1" /SD IDOK
    Abort
  ${EndIf}
  Delete "$SMPROGRAMS\DropMic.lnk"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\DropMic"
  Delete "$INSTDIR\DropMic.exe"
  Delete "$INSTDIR\DropMic.exe.config"
  Delete "$INSTDIR\DropMicDevice.exe"
  Delete "$INSTDIR\NAudio.Core.dll"
  Delete "$INSTDIR\NAudio.Wasapi.dll"
  Delete "$INSTDIR\Media\ffmpeg.exe"
  Delete "$INSTDIR\Media\ffprobe.exe"
  RMDir "$INSTDIR\Media"
  Delete "$INSTDIR\Notices\FFmpeg-LGPL.txt"
  Delete "$INSTDIR\Notices\Microsoft-MS-PL.txt"
  Delete "$INSTDIR\Notices\NAudio-MIT.txt"
  Delete "$INSTDIR\Notices\Components.txt"
  RMDir "$INSTDIR\Notices"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
