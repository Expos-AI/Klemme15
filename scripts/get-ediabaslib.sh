#!/usr/bin/env sh
# Fetch EdiabasLib (GPLv3, https://github.com/uholeschak/ediabaslib) into external/ediabaslib.
# Needed for EDIABAS mode, which every build includes. Pinned to a tested commit.
set -e
COMMIT=3ef551e8ad425ee362868ff4bef1b55f15330039
DIR="$(cd "$(dirname "$0")/.." && pwd)/external/ediabaslib"
if [ ! -d "$DIR/.git" ]; then
  git init -q "$DIR"
  git -C "$DIR" remote add origin https://github.com/uholeschak/ediabaslib.git
fi
# GitHub sometimes refuses one request, so try a few times before giving up.
try=1
until git -C "$DIR" fetch -q --depth 1 origin "$COMMIT"; do
  [ "$try" -lt 4 ] || { echo "EdiabasLib could not be downloaded after $try tries"; exit 1; }
  sleep $((try * 10))
  try=$((try + 1))
done
git -C "$DIR" checkout -q FETCH_HEAD
echo "EdiabasLib ready at $DIR ($COMMIT)"
