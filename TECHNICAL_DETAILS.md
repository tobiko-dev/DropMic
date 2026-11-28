# how DropMic works

DropMic opens a local file, decodes its audio, and streams it into a Windows playback endpoint paired with a recording endpoint

your call, game, or recorder opens that recording endpoint as its microphone

## pick a microphone

| | personal Windows install | custom driver development kit |
|---|---|---|
| download | [DropMic-Setup-x64.exe](https://github.com/tobiko-dev/DropMic/releases/download/v0.1.0/DropMic-Setup-x64.exe) | [DropMic-Developer-x64.zip](https://github.com/tobiko-dev/DropMic/releases/download/v0.1.0/DropMic-Developer-x64.zip) |
| in DropMic | **Virtual Audio Cable** | **DropMic driver** |
| in the receiving app, on English Windows | **Line 1 (Virtual Audio Cable)** | **Microphone (DropMic Audio)** |
| where it runs | Windows 11 on Intel or AMD x64 | an x64 Windows 11 driver-test PC that trusts the matching development certificate |

[SHA-256 checksums for both downloads](releases/v0.1.0/SHA256SUMS)

for the personal install, choose **Set up VAC Lite…** and approve the original vendor installer once, then choose **Check microphone** if the player is still waiting

the DropMic installer is unsigned, and the bundled VAC Lite driver has a Microsoft Windows Hardware Compatibility Publisher signature

DropMic verifies the original VAC Lite 4.71 ZIP before opening setup, and the vendor licenses Lite for personal, noncommercial home use

for commercial use, the player can use Line 1 from a business-licensed VAC installation

[Virtual Audio Cable license](https://vac.muzychenko.net/en/license.txt)

the developer ZIP includes the independent WaveRT driver, a public development certificate, a lab installer, source, and an independent recording check

on a configured driver-test PC, run `DropMic-Native-Lab-Setup-x64.exe` and select the microphone name shown in the player

the custom driver needs a Microsoft release signature before it can load under ordinary Windows driver policy

its installer uses the Windows device installation APIs and leaves certificate trust and boot policy to the machine administrator

[Microsoft driver signing requirements](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-requirements--windows-vista-and-later-)

## dropping files and choosing a soundtrack

- drop files on the window or the app shortcut, or use **Browse…** to select several at once
- the first file starts immediately and the rest play in the order Explorer supplies them
- FFprobe reads the contents even when the extension is unfamiliar
- for a video with several soundtracks, DropMic picks the track marked as default, then falls back to the first audio track
- FFmpeg streams stereo 48 kHz, 16-bit PCM through a bounded buffer, so a long video can start playing while the rest of its soundtrack is still being decoded
- **Pause** holds the position and sends silence, **Resume** continues, and **Stop** silences playback and clears the queue
- the volume slider changes the level sent to the receiver
- another shortcut launch hands its files to the running player through a named pipe restricted to the current Windows user and session, and each request has an ID so a retry can be acknowledged without queuing the same files twice

the shipped decoder reads local files and pipes and the player opens only the selected virtual audio route

## inside the custom driver

the PortCls / WaveRT driver exposes a render pin and a capture pin, both using stereo PCM16 at 48 kHz, and the shared Windows audio engine can negotiate other client formats

`AudioTimeline` stores 8,192 stereo frames by absolute frame time, derived from the Windows performance counter

the capture callback reads 1,920 frames behind the writer, giving the two device callbacks 40 ms of separation

a slot contains silence if its timestamp belongs to a different pass through the buffer, and each receiver reads independently

the player's meter measures the audio it submits

to check what another app receives, open the recording endpoint separately

## the Windows recording check

a separate WASAPI recorder listened during real Windows file drops and shortcut launches

the final player passed with the custom driver on a test-signed Windows 11 boot and with VAC 4.71's evaluation driver on a normal Windows 11 boot

the bundled Lite archive and driver signature were checked separately

| input | what showed up in the recording |
|---|---|
| MP3 | the 440 Hz tone and its start and end markers |
| MP4 | the 733 Hz soundtrack after the MP3 |
| two-track MKV | the 1,199 Hz default soundtrack, with zero matching windows for the 270 Hz alternate track during playback |
| playback controls | silence before playback, during pause and after stop, with the pending clip cleared |

for the README comparison, DropMic played a 1,750 Hz FLAC and a different Windows process recorded Line 1 at 48 kHz stereo

the WAV is a two-second excerpt from that recording, converted to 16-bit PCM

the plot uses the left channel at the same amplitude scale for both traces and aligns a rising zero crossing so the wave shapes are easy to compare

[full validation notes](tests/Validation.txt)

## build it

use a Visual Studio 2022 x64 developer shell with the Windows 11 SDK and WDK 10.0.26100, a .NET SDK with NuGet restore, and NSIS 3 on `PATH`

to rebuild the personal installer, the installed app's `Media`, `Microphone`, and `Source` folders contain the exact three inputs this script expects

```powershell
$installed = Join-Path $env:LOCALAPPDATA 'Programs\DropMic'
.\tools\Build-Player.ps1 -MediaDirectory "$installed\Media" -VacArchive "$installed\Microphone\vac471lite.zip" -FfmpegSource "$installed\Source\ffmpeg-8.1.3.tar.xz"
```

the installer is written to `out\DropMic-Setup-x64.exe`

for the custom driver, build the kernel package first, complete signing for your target system, then pass the completed package to the native installer builder, using the `-Development` switch for a lab build

```powershell
.\tools\Build-Driver.ps1
# after the SYS, INF and signed catalog are together in out\driver-package
.\tools\Build-Windows.ps1 -DriverPackage .\out\driver-package -MediaDirectory "$installed\Media" -Development
```

both packaging scripts write the same output filename, so copy the first installer somewhere else if you're building both editions

to rebuild the media tools, unpack the FFmpeg 8.1.3 source from the personal install or the developer ZIP, then from its extracted source directory run [`build-media.sh`](tools/build-media.sh) with llvm-mingw on `PATH`

## run the checks

compile [`TimelineTest.cpp`](tests/TimelineTest.cpp) with a C++17 compiler to check silence, wraparound, frame boundaries and independent reads

```sh
c++ -std=c++17 tests/TimelineTest.cpp -o timeline-test
./timeline-test
```

the [buffer check](tools/check-buffer/ClipTests.csproj) runs with the .NET 10 SDK on any supported host and exercises ring-buffer wraparound, odd-sized decoder writes, EOF silence, cancellation and gain

```sh
dotnet run --project tools/check-buffer/ClipTests.csproj -c Release
```

to repeat the media-probe checks as well, pass the media-tools directory containing `ffprobe.exe` and the `CaptureCheck/Clips` directory from the kit after `--`

on Windows, build `tests/DropMicCheck.csproj` in Release and copy its output beside the installed player files in a writable test directory

generate the fixtures with a full FFmpeg installation on `PATH` or use `CaptureCheck/Clips` from the developer ZIP

close any open DropMic window first so the recording check can drive its own copy

```powershell
dotnet build .\tests\DropMicCheck.csproj -c Release
# in the test directory containing DropMic.exe and DropMicCheck.exe
.\DropMicCheck.exe --vac
```

omit `--vac` for the custom driver, use `--media-only` to check decoding, or `--capture-only` with the existing fixtures to repeat the microphone recording check

to regenerate the clips, run `python tests/Make-Clips.py <test-directory>/Clips` from the checkout

## if you can't hear it

- **the mic is missing** · reopen the receiver's input list after device setup and choose **Check microphone** in DropMic to retry held files
- **other Windows sounds come through too** · choose your usual headphones or speakers as the default Windows playback device, and keep the virtual line selected as the microphone in the receiving app
- **the file plays but music cuts in and out on a call** · check the receiver's noise suppression or music settings and compare with a local recording
- **a video has no soundtrack** · it needs a decodable audio track, and a video-only file reports an error in the player

## source and notices

| path | what's there |
|---|---|
| `app/` | WinForms player, file intake, media decoder, queue and WASAPI output |
| `driver/` and `shared/` | native virtual microphone and its clocked stereo buffer |
| `setup/` and `tools/` | installers, device helper and build scripts |
| `tests/` | fixture generator, recording check, timeline test and validation notes |
| `Notices/` | component versions, upstream authors and licenses |

the driver sources derived from Microsoft's Simple Audio Sample carry the Microsoft Public License

NAudio, FFmpeg and Virtual Audio Cable retain their respective licenses

[component credits and exact upstream revisions](Notices/Components.txt)
