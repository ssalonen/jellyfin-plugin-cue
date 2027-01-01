#!/usr/bin/env bash
set -euo pipefail
tools=$(mktemp -d)
trap 'rm -rf "$tools"' EXIT
fetch() {
  curl -fsSL --retry 3 "$1" -o "$tools/package.tar.xz"
  echo "$2  $tools/package.tar.xz" | sha256sum --check
  tar -xJf "$tools/package.tar.xz" -C "$tools"
}
fetch https://repo.jellyfin.org/files/server/linux/stable/v12.4/amd64/jellyfin_12.4-amd64.tar.xz \
  29831bfda5699018d1d3058085c6b837fb31da34b5eab3c98259aa12da80375f
fetch https://github.com/jellyfin/jellyfin-ffmpeg/releases/download/v8.1.4-1/jellyfin-ffmpeg_8.1.4-1_portable_linux64-gpl.tar.xz \
  76c57d490b07fdcba9b36f1537350a7dae02fc3680a11563b113e8a3057f3d55
export JELLYFIN="$tools/jellyfin/jellyfin"
FFMPEG=$(find "$tools" -name ffmpeg -type f -print -quit)
export FFMPEG
python3 tests/e2e.py
python3 tests/catalog.py
