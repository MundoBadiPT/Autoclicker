#!/bin/bash
# Builds the checks of Autoclicker Lite into out/litechecks.exe (needs mono-mcs). They run on Windows, next to the real Lite exe.
set -e
cd "$(dirname "$0")/../.."
API=/usr/lib/mono/4.8-api
REFS="-noconfig -nostdlib"
for r in Accessibility mscorlib System System.Core System.Drawing System.Windows.Forms; do REFS="$REFS -r:$API/$r.dll"; done
mkdir -p out
mcs $REFS -target:exe -platform:anycpu -debug -nowarn:649 -main:AC.Lite.LiteChecks -win32manifest:res/app.manifest -out:out/litechecks.exe \
  src/App/Nap.cs src/Lite/*.cs tests/lite/*.cs
