#!/bin/bash
set -e
cd "$(dirname "$0")"
API=/usr/lib/mono/4.8-api
REFS="-noconfig -nostdlib -r:$API/Accessibility.dll -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll"
mkdir -p out
VER=$(grep -oP 'Version = "\K[0-9.]+' src/Common/AppInfo.cs)
NOTES=""
[ -f "release-notes/v$VER.md" ] && NOTES="-resource:release-notes/v$VER.md,notes.md"
# every version's notes, for the in-app changelog
for f in release-notes/v*.md; do NOTES="$NOTES -resource:$f,changelog-$(basename "$f")"; done
mcs $REFS -target:winexe -platform:anycpu -optimize+ -unsafe -nowarn:414 \
  -win32res:res/app.res \
  -resource:res/found.wav,found.wav -resource:res/done.wav,done.wav $NOTES \
  -r:$API/Microsoft.VisualBasic.dll -r:$API/System.Web.Extensions.dll \
  -r:$API/System.IO.Compression.dll -r:$API/System.IO.Compression.FileSystem.dll -out:out/Autoclicker.exe src/Common/*.cs src/App/*.cs
# optional code signing (CI sets SIGN when the signing secrets exist): sign the app before the installer embeds it
[ -n "${SIGN:-}" ] && "$SIGN" out/Autoclicker.exe
mcs $REFS -target:winexe -platform:anycpu -optimize+ -unsafe \
  -win32res:res/setup.res \
  -resource:out/Autoclicker.exe,Autoclicker.exe \
  "-out:out/Autoclicker Setup.exe" src/Common/*.cs src/Setup/*.cs
[ -n "${SIGN:-}" ] && "$SIGN" "out/Autoclicker Setup.exe"
# Autoclicker Lite: a separate, tiny app. It shares only the exact waits (Nap) with the full one.
mcs $REFS -target:winexe -platform:anycpu -optimize+ \
  -win32res:res/lite.res -out:out/Autoclicker-Lite.exe src/App/Nap.cs src/Lite/*.cs
[ -n "${SIGN:-}" ] && "$SIGN" out/Autoclicker-Lite.exe
ls -la out
