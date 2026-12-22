#!/bin/sh
# Builds PomoCat, puts it in /Applications, and adds a shortcut to the Desktop.
set -e
cd "$(dirname "$0")/.."
if ! xcode-select -p >/dev/null 2>&1; then
  echo "This needs Apple's free Command Line Tools. Run: xcode-select --install" >&2
  exit 1
fi
scripts/build-app.sh
pkill -f '^/Applications/PomoCat.app/Contents/MacOS/PomoCat' || true
rm -rf /Applications/PomoCat.app
ditto build/PomoCat.app /Applications/PomoCat.app
if [ ! -e "$HOME/Desktop/PomoCat.app" ] && [ ! -L "$HOME/Desktop/PomoCat.app" ]; then
  ln -s /Applications/PomoCat.app "$HOME/Desktop/PomoCat.app"
fi
echo "Installed. Double-click PomoCat on your Desktop."
