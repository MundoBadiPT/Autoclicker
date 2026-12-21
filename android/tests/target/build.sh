#!/bin/bash
# Builds the tiny app the emulator test taps on: tests/target/build.sh OUT.apk
set -e
cd "$(dirname "$0")"
SDK=${ANDROID_HOME:-$ANDROID_SDK_ROOT}
T=$(ls -d "$SDK"/build-tools/* | sort -V | tail -1)
P=$(ls -d "$SDK"/platforms/android-* | grep -E 'android-[0-9]+$' | sort -V | tail -1)/android.jar
W=$(mktemp -d)
javac -nowarn -source 11 -target 11 -classpath "$P" -d "$W" Target.java
"$T/d8" --min-api 24 --lib "$P" --output "$W" $(find "$W" -name '*.class')
"$T/aapt2" link -o "$W/t.apk" -I "$P" --manifest AndroidManifest.xml
(cd "$W" && zip -q t.apk classes.dex)
"$T/zipalign" 4 "$W/t.apk" "$W/a.apk"
"$T/apksigner" sign --ks ../../keys/autoclicker.jks --ks-pass pass:autoclicker --key-pass pass:autoclicker --out "$W/s.apk" "$W/a.apk"
cd - >/dev/null
cp "$W/s.apk" "$1"
