#!/bin/zsh
# Renders the App Store header:  ./render-header.sh [output file] [query, e.g. safe=1]
set -e
here=${0:A:h}; out=${1:-$here/../app-store/header-5244x2950.png}; out=${out:A}
chrome="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"; tmp=$(mktemp -d)
perl -e 'alarm 60; exec @ARGV' $chrome --headless=new --user-data-dir=$tmp --allow-file-access-from-files --hide-scrollbars \
  --force-device-scale-factor=1 --virtual-time-budget=4000 --window-size=5244,2950 --screenshot=$out "file://$here/header.html?$2" 2>/dev/null || true
sips -g pixelWidth -g pixelHeight -g hasAlpha $out
