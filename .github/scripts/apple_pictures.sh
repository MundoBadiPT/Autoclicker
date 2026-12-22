#!/bin/bash
# Prints the screenshots of a test into the log (small JPEGs, base64), to look at without a Mac. Used by apple.yml.
# They're in pictures/, or in a UI test's result bundle.
if [ -n "$1" ]; then
  rm -rf exported; mkdir -p exported pictures
  xcrun xcresulttool export attachments --path "$1" --output-path exported || exit 0
  python3 - <<'PY'
import json, shutil
for test in json.load(open('exported/manifest.json')):
    for a in test['attachments']:
        name = a['suggestedHumanReadableName'].split('_')[0]
        if name.startswith('phone'): shutil.copy('exported/' + a['exportedFileName'], f'pictures/{name}.png')
PY
fi
for f in pictures/*.png; do
  sips -s format jpeg -s formatOptions 55 -Z 1100 "$f" --out p.jpg >/dev/null || continue
  echo "PICTURE $(basename "$f" .png)"
  base64 -i p.jpg | tr -d '\n' | fold -w 4000 | sed 's/^/P|/'; echo
done
