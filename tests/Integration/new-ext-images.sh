#!/usr/bin/env bash
set -euo pipefail

output="${1:?Ausgabeverzeichnis fehlt}"
mkdir -p "$output"
work="$(mktemp -d)"
manifest="$output/manifest-ext.json"
entries=()

for fs in ext2 ext3 ext4; do
  source="$work/$fs"
  mkdir -p "$source/DOCS"
  head -c 300000 /dev/urandom > "$source/KEEP1.bin"
  head -c 70000 /dev/urandom > "$source/DOCS/inner.bin"
  head -c 100 /dev/urandom > "$source/tiny.bin"
  image="$output/test-$fs.img"
  rm -f "$image"
  truncate -s 64M "$image"
  mke2fs -q -t "$fs" -L DRTEST -d "$source" "$image"
  e2fsck -fn "$image"
  for relative in KEEP1.bin DOCS/inner.bin tiny.bin; do
    size=$(stat -c %s "$source/$relative")
    hash=$(sha256sum "$source/$relative" | cut -d' ' -f1 | tr 'a-f' 'A-F')
    entries+=("{\"fs\":\"$fs\",\"path\":\"/$relative\",\"size\":$size,\"sha256\":\"$hash\",\"deleted\":false}")
  done
done

(IFS=,; echo "[${entries[*]}]") > "$manifest"
cat "$manifest"
