#!/usr/bin/env bash
# Downloads the CEF build the bindings are generated for and stages its runtime under runtimes/<rid>/native/cef.
# Our build (native/cef-build) from AdamantiumUI's releases, checked against the SHA-256 written here - H.264 and AAC
# behind the ProprietaryCodecs feature, FFmpeg without them. A second argument puts an FFmpeg with them (ffmpeg.dll,
# libffmpeg.so or libffmpeg.dylib of our build) in its place; WebView then turns the feature on. Its license, FFmpeg's
# and Chromium's credits are staged beside.
# Usage:  native/fetch-cef.sh [linux-x64|osx-arm64|win-x64] [FFmpeg with codecs]
set -euo pipefail

# The release the repository builds against: the whole file, trimmed, as the build reads it too
# (build/Adamantium.UI.WebView.CefRelease.targets).
release="$(tr -d '\r' < "$(dirname "$0")/cef-release.txt" | sed 's/^[[:space:]]*//; s/[[:space:]]*$//')"
rid="${1:-linux-x64}"
codecs="${2:-}"
case "$rid" in
  win-x64) platform=windows64; sha256=148c5a94a1ab0f75019ce9105fbd9d154027c983ca78ffc2f810079446f8ddd6; ffmpeg=ffmpeg.dll ;;
  linux-x64) platform=linux64; sha256=d1685756daf0988d7c304d43de2bc96ab2a63fb49e6c215b1ed590d83d789c59; ffmpeg=libffmpeg.so ;;
  # In the framework's Libraries, where its rpath finds it.
  osx-arm64) platform=macosarm64; sha256=6b3e251003ec597824709fbd3f8d3980448f4b41480a45c0c2a2a8595e682a3b
    ffmpeg="Chromium Embedded Framework.framework/Libraries/libffmpeg.dylib" ;;
  *) echo "Unknown runtime identifier '$rid'." >&2; exit 1 ;;
esac
if [ -n "$codecs" ] && [ ! -f "$codecs" ]; then
  echo "No FFmpeg at $codecs." >&2
  exit 1
fi

native="$(cd "$(dirname "$0")" && pwd)"
project="$(dirname "$native")"
name="$release-$platform"
url="https://github.com/AdamantiumStudio/AdamantiumUI/releases/download/$release/$name.tar.bz2"
work="$native/download"
archive="$work/$name.tar.bz2"
mkdir -p "$work"

if [ ! -f "$archive" ]; then
  echo "Downloading $name"
  curl -fL -o "$archive.part" "$url"
  mv "$archive.part" "$archive"
fi

actual="$(sha256sum "$archive" 2>/dev/null || shasum -a 256 "$archive")"
actual="${actual%% *}"
if [ "$actual" != "$sha256" ]; then
  rm -rf "$archive" "$work/$name"
  echo "The checksum of $name is $actual, this script says $sha256 - removed it, run again." >&2
  exit 1
fi

# Unpacked aside and renamed when complete, so an interrupted run is never taken for a finished one.
if [ ! -d "$work/$name" ]; then
  rm -rf "$work/unpacking"
  mkdir -p "$work/unpacking"
  tar -xjf "$archive" -C "$work/unpacking"
  mv "$work/unpacking/$name" "$work/$name"
  rm -rf "$work/unpacking"
fi

# Which release is staged, beside the cef folder: the build refuses a CEF of another release, or one staged before the
# mark was written. Taken away first and written last, so a run cut short leaves no mark.
release_mark="$project/runtimes/$rid/native/cef-release.txt"
rm -f "$release_mark"

stage="$project/runtimes/$rid/native/cef"
rm -rf "$stage"
mkdir -p "$stage"
cp -R "$work/$name/Release/." "$stage/"
[ -d "$work/$name/Resources" ] && cp -R "$work/$name/Resources/." "$stage/"
cp "$work/$name/LICENSE.txt" "$stage/"
[ -f "$work/$name/CREDITS.html" ] && cp "$work/$name/CREDITS.html" "$stage/"
rm -f "$stage"/*.lib "$stage"/bootstrap*.exe
cp "$work/$name/FFMPEG.txt" "$stage/"
# Beside the cef folder, not in it, so no application takes it: the runtime package refuses to pack this FFmpeg.
codecs_mark="$project/runtimes/$rid/native/ffmpeg-with-codecs.txt"
rm -f "$codecs_mark"
if [ -n "$codecs" ]; then
  cp "$codecs" "$stage/$ffmpeg"
  echo "$codecs" > "$codecs_mark"
  echo "FFmpeg with H.264 and AAC from $codecs"
fi
echo "$release" > "$release_mark"
echo "OK: CEF $release -> $stage"
