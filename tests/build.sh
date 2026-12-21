#!/bin/bash
# Builds the app's code together with the checks in this folder into out/checks.exe (needs mono-mcs, see build.sh).
set -e
cd "$(dirname "$0")/.."
API=/usr/lib/mono/4.8-api
REFS="-noconfig -nostdlib"
for r in Accessibility mscorlib System System.Core System.Drawing System.Windows.Forms Microsoft.VisualBasic System.Web.Extensions System.IO.Compression System.IO.Compression.FileSystem; do REFS="$REFS -r:$API/$r.dll"; done
mkdir -p out
mcs $REFS -target:exe -platform:anycpu -unsafe -debug -nowarn:414,649,1635,1690,1702 -main:AC.Checks \
  -resource:res/app.ico,app.ico -resource:res/app.png,app.png -resource:res/found.wav,found.wav -resource:res/done.wav,done.wav \
  -out:out/checks.exe src/Common/*.cs src/App/*.cs tests/*.cs > out/checks.log 2>&1 || { cat out/checks.log; exit 1; }
