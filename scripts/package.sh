#!/bin/sh
# Makes build/PomoCat.zip for a GitHub release. Runs on Apple silicon and Intel.
set -e
cd "$(dirname "$0")/.."
scripts/build-app.sh --universal
rm -f build/PomoCat.zip
ditto -c -k --keepParent build/PomoCat.app build/PomoCat.zip
echo "Made build/PomoCat.zip"
