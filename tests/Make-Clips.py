"""Generate deterministic Windows integration fixtures. Requires a full FFmpeg build on PATH."""
import math
import struct
import subprocess
import sys
import tempfile
import wave
from pathlib import Path

out = Path(sys.argv[1] if len(sys.argv) > 1 else 'Clips').resolve()
out.mkdir(parents=True, exist_ok=True)
def encode(*args):
    subprocess.run(['ffmpeg', '-y', '-v', 'error', *map(str, args)], check=True)

with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    for name, hz in [('one',440), ('two',733), ('three',1199), ('wrong',270)]:
        rate, count = 48000, 43200
        pcm = bytearray()
        for i in range(count):
            tone = hz
            if name == 'one' and i < 5760: tone = 993
            if name == 'one' and i >= count-6720: tone = 1541
            v = int(11800 * math.sin(2*math.pi*tone*i/rate))
            pcm.extend(struct.pack('<hh',v,v))
        with wave.open(str(tmp / (name+'.wav')), 'wb') as wav:
            wav.setparams((2,2,rate,count,'NONE','uncompressed'))
            wav.writeframes(pcm)
    encode('-i',tmp/'one.wav','-c:a','libmp3lame','-b:a','160k',out/'01 Voice sample.mp3')
    encode('-f','lavfi','-i','color=c=teal:s=48x48:r=12:d=0.9','-i',tmp/'two.wav','-c:v','mpeg4','-c:a','aac','-shortest',out/'02 Video sample.mp4')
    encode('-f','lavfi','-i','color=c=navy:s=48x48:r=12:d=0.9','-i',tmp/'wrong.wav','-i',tmp/'three.wav','-map','0:v:0','-map','1:a:0','-map','2:a:0','-c:v','mpeg4','-c:a','flac','-disposition:a:0','0','-disposition:a:1','default',out/'03 Multitrack sample.mkv')
    encode('-f','lavfi','-i','color=s=16x16:r=5:d=0.4','-an','-c:v','mpeg4',out/'04 Silent video.mp4')
    (out/'05 Renamed clip.bin').write_bytes((out/'01 Voice sample.mp3').read_bytes())
    (out/'07 눈꽃 & 夜の声.mp3').write_bytes((out/'01 Voice sample.mp3').read_bytes())
    encode('-f','lavfi','-i','sine=frequency=1750:duration=14','-c:a','flac',out/'06 Controls.flac')
