#!/bin/sh
# Builds build/PomoCat.app. Pass --universal for Apple silicon + Intel, --debug-commands for a test build.
set -e
cd "$(dirname "$0")/.."
APP=build/PomoCat.app
FLAGS=""
ARCHS=$(uname -m)
for arg in "$@"; do
  case $arg in
    --universal) ARCHS="arm64 x86_64" ;;
    --debug-commands) FLAGS="-Xswiftc -DPOMO_DEBUG --scratch-path .build/debug-commands"; APP=build/debug/PomoCat.app ;;
    *) echo "Unknown option: $arg" >&2; exit 1 ;;
  esac
done

BINARIES=""
for arch in $ARCHS; do
  swift build -c release --product PomoCat --triple "$arch-apple-macosx14.0" $FLAGS
  BINARIES="$BINARIES $(swift build -c release --triple "$arch-apple-macosx14.0" $FLAGS --show-bin-path)/PomoCat"
done

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
lipo -create $BINARIES -output "$APP/Contents/MacOS/PomoCat"
strip -x "$APP/Contents/MacOS/PomoCat"
cp Resources/Info.plist "$APP/Contents/"
cp cat_sprites/cat_sheet.json cat_sprites/cat_sheet.png Resources/blocked.html \
   Resources/PressStart2P-Regular.ttf Resources/PressStart2P-OFL.txt "$APP/Contents/Resources/"
{ printf 'const SHEET = '; cat cat_sprites/cat_sheet.json; echo ';'; } > "$APP/Contents/Resources/cat_sheet.js"

if [ ! -f build/PomoCat.icns ] || [ scripts/make-icon.swift -nt build/PomoCat.icns ] || [ cat_sprites/cat_sheet.png -nt build/PomoCat.icns ]; then
  swift scripts/make-icon.swift cat_sprites build/PomoCat.iconset
  iconutil -c icns build/PomoCat.iconset -o build/PomoCat.icns
fi
cp build/PomoCat.icns "$APP/Contents/Resources/"
codesign --force --sign - "$APP"
echo "Built $APP"
