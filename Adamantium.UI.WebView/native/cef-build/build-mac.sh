#!/bin/bash
# Builds our CEF for macOS arm64 from a checkout CEF's automate-git.py fetched, and its minimal distribution: the steps
# automate-git takes - CEF's patches and GN files (gclient_hook), our patches, the build, make_distrib. Official build
# with PGO, proprietary codecs behind the ProprietaryCodecs feature, FFmpeg as a library of its own (libffmpeg.dylib,
# with Chrome's codecs), no OpenH264, no symbols (the minimal distribution carries none). Needs Xcode with its license
# accepted. The FFmpeg without codecs comes after it from ffmpeg-without-codecs-mac.sh, the release archive from pack.sh.
# Usage: build-mac.sh [jobs] - CEF_ROOT is the checkout's root (default ~/Developer/cef); CEF_RESUME=1 continues a build
# that stopped, keeping the patches and the GN files it has. Run it under caffeinate -i so the Mac does not sleep.
set -e
root="${CEF_ROOT:-$HOME/Developer/cef}"
jobs="${1:-10}"
here="$(cd "$(dirname "$0")" && pwd)"
export PATH="$root/depot_tools:$PATH"
export DEPOT_TOOLS_UPDATE=0
# No OpenH264: proprietary_codecs would link its software H.264 encoder into the framework itself.
# The system's malloc stays, as CEF keeps it on Linux (CEF issues #3061, #3095): PartitionAlloc put in as malloc swaps
# the process's malloc zone while .NET's threads allocate, and a free of theirs then traps in Chromium's shim.
export GN_DEFINES="is_official_build=true proprietary_codecs=true ffmpeg_branding=Chrome is_component_ffmpeg=true media_use_openh264=false symbol_level=0 use_partition_alloc_as_malloc=false enable_backup_ref_ptr_support=false"
export CEF_ARCHIVE_FORMAT=tar.bz2
export GN_OUT_CONFIGS=Release_GN_arm64
src="$root/code/chromium/src"

apply_once() {
  if git -C "$1" apply --reverse --check "$2" 2>/dev/null; then
    echo "applied already: $(basename "$2")"
  else
    git -C "$1" apply "$2"
    echo "applied: $(basename "$2")"
  fi
}

echo "== start $(date '+%d.%m %H:%M')"
if [ "$CEF_RESUME" != 1 ]; then
  (cd "$src/cef" && python3 tools/gclient_hook.py)
fi
apply_once "$src" "$here/patches/chromium-proprietary-codecs-gate.patch"
apply_once "$src" "$here/patches/chromium-allowed-components.patch"
apply_once "$src/cef" "$here/patches/cef-make-distrib-ffmpeg.patch"
# FFmpeg a library of its own on a Mac too: neither Chromium nor CEF bundles it there, nor gives a binary the rpath.
apply_once "$src" "$here/patches/chromium-mac-component-ffmpeg.patch"
apply_once "$src/cef" "$here/patches/cef-mac-component-ffmpeg.patch"
echo "== args"
cat "$src/out/Release_GN_arm64/args.gn"
echo "== build $(date '+%d.%m %H:%M') with $jobs jobs"
# cefclient too: make_distrib takes the framework out of cefclient.app on a Mac.
(cd "$src" && autoninja -j "$jobs" -C out/Release_GN_arm64 cefsimple cefclient)
echo "== distrib $(date '+%d.%m %H:%M')"
(cd "$src/cef/tools" && python3 make_distrib.py --output-dir="$src/cef/binary_distrib" --ninja-build --arm64-build \
  --minimal --no-symbols --allow-partial)
echo "== done $(date '+%d.%m %H:%M')"
ls -la "$src/cef/binary_distrib"
