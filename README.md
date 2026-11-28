# <img src="assets/dropmic.png" width="36" height="36" alt=""> DropMic

drop a song or a video here and it plays through the mic your game, call, or recorder is listening to

**[download DropMic for Windows 11 x64](https://github.com/tobiko-dev/DropMic/releases/download/v0.1.0/DropMic-Setup-x64.exe)**

![DropMic playing a FLAC through its own microphone, with an MP3 queued to play next](assets/screenshots/playing-with-queue.png)

*shown here with DropMic's own driver*

## your first clip

1. open the installer, start DropMic and choose **Set up VAC Lite…** once
2. in Discord, OBS, or your game, pick **Line 1 (Virtual Audio Cable)** as your mic and keep your usual headphones or speakers as your Windows output
3. drop an MP3, MP4, MKV, or another file with audio into the window, then drop another whenever you want to queue it up

**Pause** holds your place and **Stop** clears the queue too

## what the other app hears

the top line is the file, the bottom one is what a separate Windows recorder picked up from the mic

![four milliseconds of the original test tone and the recording from Line 1, shown at the same scale](assets/demo/waveforms.png)

[try the test file](https://raw.githubusercontent.com/tobiko-dev/DropMic/main/assets/demo/test-tone.flac) · [hear two seconds from the mic](https://raw.githubusercontent.com/tobiko-dev/DropMic/main/assets/demo/microphone-sample.wav)

VAC Lite is for personal, noncommercial home use

[setup, the custom driver, and technical details](TECHNICAL_DETAILS.md)
