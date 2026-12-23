#!/bin/bash
# Puts a release's files on the "downloads" branch, where the app's updater finds them when a network can't reach
# GitHub's download server. The branch is one commit without history, so old versions don't pile up in the repository.
# Usage: tools/mirror.sh v2.1.0 folder-with-the-released-files
set -e
TAG=$1; DIR=$(cd "$2" && pwd)
cd "$(dirname "$0")/.."
export GIT_INDEX_FILE; GIT_INDEX_FILE=$(mktemp -u)
trap 'rm -f "$GIT_INDEX_FILE"' EXIT
add() { git update-index --add --cacheinfo "100644,$(git hash-object -w --stdin),$1"; }
for f in Autoclicker-Setup.exe Autoclicker-Portable.exe; do add "$f" < "$DIR/$f"; done
echo "The files of Autoclicker $TAG, the same as on the Releases page. The app's updater uses them when GitHub's download server can't be reached. Made by tools/mirror.sh, don't edit." | add README.md
export GIT_AUTHOR_NAME=github-actions GIT_AUTHOR_EMAIL=41898282+github-actions[bot]@users.noreply.github.com
export GIT_COMMITTER_NAME=$GIT_AUTHOR_NAME GIT_COMMITTER_EMAIL=$GIT_AUTHOR_EMAIL
git push --force origin "$(git commit-tree "$(git write-tree)" -m "Autoclicker $TAG"):refs/heads/downloads"
