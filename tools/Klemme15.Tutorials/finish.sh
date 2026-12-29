#!/usr/bin/env bash
# Makes the website's files from the recordings: finish.sh <recorded folder> <output folder>
# Each lesson gets a small video without sound, a poster (a frame near its end) and its steps.
set -euo pipefail
raw="$1"; out="$2"; mkdir -p "$out"
one() {
  id=$(basename "$1" .mp4)
  ffmpeg -v error -y -i "$1" -an -r 20 -c:v libx264 -preset veryslow -tune animation -crf 28 -g 100 -pix_fmt yuv420p -movflags +faststart "$out/$id.mp4"
  length=$(ffprobe -v error -show_entries format=duration -of csv=p=0 "$1")
  ffmpeg -v error -y -ss "$(awk "BEGIN{print $length * 0.6}")" -i "$1" -frames:v 1 -vf scale=960:-2:flags=lanczos -q:v 5 "$out/$id.jpg"
  cp "$raw/$id.json" "$out/$id.json"
}
export -f one; export raw out
find "$raw" -name '*.mp4' -print0 | xargs -0 -P 2 -I{} bash -euo pipefail -c 'one "$1"' _ {}
