#!/bin/bash
# Prints the screenshots of a UI test into the log (small JPEGs, base64), to look at without a Mac. Used by apple.yml.
RESULT=$1; NAME=$2
rm -rf pictures; mkdir pictures
xcrun xcresulttool export attachments --path "$RESULT" --output-path pictures || exit 0
python3 - "$NAME" <<'PY'
import base64, json, os, subprocess, sys
for test in json.load(open('pictures/manifest.json')):
    for a in test['attachments']:
        name = a['suggestedHumanReadableName'].split('_')[0]
        if not name.startswith(sys.argv[1]): continue
        subprocess.run(['sips', '-s', 'format', 'jpeg', '-s', 'formatOptions', '55', '-Z', '1100', 'pictures/' + a['exportedFileName'], '--out', 'p.jpg'], stdout=subprocess.DEVNULL)
        data = base64.b64encode(open('p.jpg', 'rb').read()).decode()
        print(f'PICTURE {name} {len(data)}')
        for i in range(0, len(data), 4000): print('P|' + data[i:i + 4000])
PY
