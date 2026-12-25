#!/bin/zsh
# Renders the store images from ../raw:  ./render.sh <output folder> <width> <height>
set -e
here=${0:A:h}; out=${1:?output folder}; w=${2:?width}; h=${3:?height}; mkdir -p $out; out=${out:A}
chrome="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"; tmp=$(mktemp -d)
names=(1-streak 2-live-workout 3-prs 4-friends 5-calories 6-splits 7-how-to 8-recap 9-map)
one() { perl -e 'alarm 45; exec @ARGV' $chrome --headless=new --user-data-dir=$tmp/p$1 --allow-file-access-from-files --hide-scrollbars \
  --force-device-scale-factor=1 --virtual-time-budget=4000 --window-size=$w,$h --screenshot=$out/${names[$1]}.png \
  "file://$here/compose.html?p=$1&z=$(( w / 1206.0 ))&h=$(( h * 1206.0 / w ))" 2>/dev/null || true }
for i in {1..9}; do one $i & (( i % 3 == 0 )) && wait; done; wait
ls $out
