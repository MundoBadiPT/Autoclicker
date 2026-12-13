#!/bin/bash
# Publishing is automatic: push to main with a new version number (src/Common/AppInfo.cs,
# res/app.rc, res/setup.rc) and GitHub Actions builds and releases it.
set -e
cd "$(dirname "$0")/.."
git push origin main
