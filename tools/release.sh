#!/bin/bash
# Publishes a new version: GitHub Actions builds it and creates the release with the installer.
# 1. Raise the version in src/Common/AppInfo.cs, res/app.rc and res/setup.rc
# 2. Write release-notes/vX.Y.Z.md (optional)
# 3. Commit, then run: tools/release.sh
set -e
cd "$(dirname "$0")/.."
VER=$(grep -oP 'Version = "\K[0-9.]+' src/Common/AppInfo.cs)
git tag "v$VER"
git push origin main "v$VER"
echo "Pushed v$VER. GitHub Actions is building and publishing the release."
