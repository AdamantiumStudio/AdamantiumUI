#!/bin/bash
# Builds the FFmpeg without H.264 and AAC (Chromium's branding) for a macOS build of build-mac.sh: only the ffmpeg
# library, in an out folder of its own with the main build's arguments but Chromium's FFmpeg - it exports what the
# framework takes from the one with codecs and stands in for it as a file.
# Usage: ffmpeg-without-codecs-mac.sh [jobs] - CEF_ROOT as for build-mac.sh.
set -e
root="${CEF_ROOT:-$HOME/Developer/cef}"
jobs="${1:-10}"
export PATH="$root/depot_tools:$PATH"
export DEPOT_TOOLS_UPDATE=0
src="$root/code/chromium/src"
out="$src/out/Release_GN_arm64_FreeCodecs"
mkdir -p "$out"
grep -vE '^(ffmpeg_branding|proprietary_codecs)' "$src/out/Release_GN_arm64/args.gn" > "$out/args.gn"
printf 'ffmpeg_branding="Chromium"\nproprietary_codecs=false\n' >> "$out/args.gn"
cd "$src"
gn gen "$out"
autoninja -j "$jobs" -C "$out" third_party/ffmpeg
ls -la "$out/libffmpeg.dylib"
