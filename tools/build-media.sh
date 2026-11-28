#!/bin/sh
# Build the two local media tools from the unmodified FFmpeg 8.1.3 source tree.
# Run inside that tree with llvm-mingw's bin directory on PATH.
set -eu
codecs=$(sed -n '/\/\* audio codecs \*\//,/\/\* subtitles \*\//p' libavcodec/allcodecs.c | sed -n 's/.* ff_\([a-z0-9_]*\)_decoder;.*/\1/p' | paste -sd, -)
./configure --target-os=mingw32 --arch=x86_64 --enable-cross-compile --cross-prefix=x86_64-w64-mingw32- --cc=x86_64-w64-mingw32-clang --cxx=x86_64-w64-mingw32-clang++ --disable-everything --disable-autodetect --disable-network --disable-debug --disable-doc --disable-x86asm --disable-ffplay --disable-avdevice --enable-small --enable-protocol=file,pipe --enable-demuxers --enable-parsers --enable-decoder="$codecs" --enable-encoder=pcm_s16le --enable-muxer=pcm_s16le --enable-filter=aresample,aformat,anull --disable-iconv
make -j"${JOBS:-4}" ffmpeg.exe ffprobe.exe
x86_64-w64-mingw32-strip ffmpeg.exe ffprobe.exe
