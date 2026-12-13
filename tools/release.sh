#!/bin/bash
# Builds Autoclicker and publishes a GitHub release with the installer attached.
# Usage: tools/release.sh "Short notes about this version"
# The version comes from src/Common/AppInfo.cs (also update res/app.rc and res/setup.rc).
set -e
cd "$(dirname "$0")/.."
VER=$(grep -oP 'Version = "\K[0-9.]+' src/Common/AppInfo.cs)
for r in app setup; do (cd res && x86_64-w64-mingw32-windres --preprocessor=../tools/nopp.sh -i $r.rc -O res -o $r.res); done
./build.sh
cp "out/Autoclicker Setup.exe" out/Autoclicker-Setup.exe
gh release create "v$VER" out/Autoclicker-Setup.exe --title "Autoclicker $VER" --notes "${1:-Bug fixes and improvements.}"
