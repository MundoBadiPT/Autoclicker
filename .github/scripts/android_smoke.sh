#!/bin/bash
# Run by android-smoke.yml inside the emulator runner.
P=com.mundobadipt.autoclicker
adb install -r Autoclicker-Android.apk
adb logcat -c
adb shell am start -W -n $P/.MainActivity
sleep 6
echo "== pid after start: $(adb shell pidof $P)"
# open every tab (tabs sit in a row at the bottom)
W=$(adb shell wm size | grep -o '[0-9]*x[0-9]*' | tail -1); SW=${W%x*}; SH=${W#*x}
for i in 0 1 2 3 4; do adb shell input tap $((SW * (2 * i + 1) / 10)) $((SH - SH / 20)); sleep 2; done
echo "== pid after tabs: $(adb shell pidof $P)"
adb shell settings put secure enabled_accessibility_services $P/$P.ClickService
adb shell settings put secure accessibility_enabled 1
sleep 4
adb shell am start -W -n $P/.MainActivity
sleep 6
echo "== pid with service on: $(adb shell pidof $P)"
adb shell screencap -p /sdcard/s.png && adb pull /sdcard/s.png screen.png >/dev/null
echo "== crashes"
adb logcat -d -b crash
echo "== AndroidRuntime / app"
adb logcat -d | grep -E "AndroidRuntime|FATAL|$P|ClickService" | head -150
# Fail when the app crashed or isn't running.
if adb logcat -d -b crash | grep -q "Process: $P"; then echo "::error::Autoclicker crashed (see the log above)"; exit 1; fi
if [ -z "$(adb shell pidof $P)" ]; then echo "::error::Autoclicker isn't running"; exit 1; fi
echo "No crash."

# Reactions (Android 11+): a macro that only waits, with one reaction. Its picture is cut out of the home screen, so the
# only way a tap can be counted is: screenshot, picture found, reaction ran. Needs root (the emulator images have it).
[ "$(adb shell getprop ro.build.version.sdk | tr -d '\r')" -ge 30 ] || exit 0
snap() { adb exec-out screencap -p > z.png; python3 -c "from PIL import Image; Image.open('z.png').convert('RGB').save('z.jpg',quality=60)"; echo "IMG $1 $(base64 -w0 z.jpg)"; }
echo "== reactions"
adb root; sleep 3; adb wait-for-device
D=/data/data/$P
adb shell am force-stop $P
adb shell input keyevent KEYCODE_HOME; sleep 4
adb exec-out screencap -p > home.png
python3 -m pip install -q --break-system-packages pillow
python3 - <<'PY'
import json
from PIL import Image
from xml.sax.saxutils import escape
im = Image.open('home.png').convert('RGB'); W, H = im.size
# the busiest box in the bottom third (above the system buttons): an icon of the dock
B = max(32, W // 9); step = max(4, B // 4)
best = max(((x, y) for y in range(H * 2 // 3, H * 92 // 100 - B, step) for x in range(step, W - B - step, step)),
           key=lambda p: len(set(im.crop((p[0], p[1], p[0] + B, p[1] + B)).resize((32, 32)).getdata())))
im.crop((*best, best[0] + B, best[1] + B)).save('pic.png')
print('picture at', best, 'of', (W, H))
data = {'mode': 2, 'startDelay': 0, 'autoUpdate': False, 'seenIntro': True, 'totalTaps': 0,
        'pics': [{'name': 'Icon', 'file': 'pic.png', 'capW': W, 'capH': H, 'off': True}],
        'macros': [{'name': 'Smoke', 'repeat': 1, 'steps': [{'k': 4, 'ms': 10000, 't': 1}], 'watch': 500,
                    'whens': [{'pic': 'pic.png', 'act': 0, 'rest': 500}]}]}
open('prefs.xml', 'w').write("<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n<string name=\"data\">" + escape(json.dumps(data)) + "</string>\n</map>\n")
PY
[ -s pic.png ] && [ -s prefs.xml ] || { echo "::error::Couldn't set up the reaction test"; exit 1; }
O=$(adb shell stat -c %u:%g $D | tr -d '\r')
adb shell mkdir -p $D/files/pictures $D/shared_prefs
adb push pic.png $D/files/pictures/pic.png; adb push prefs.xml $D/shared_prefs/autoclicker.xml
adb shell "chown -R $O $D/files $D/shared_prefs; restorecon -R $D"
adb shell settings put secure enabled_accessibility_services '""'; sleep 1
adb shell settings put secure enabled_accessibility_services $P/$P.ClickService
adb shell settings put secure accessibility_enabled 1
sleep 4
adb shell am start -W -n $P/.MainActivity; sleep 5
snap before; adb shell dumpsys accessibility | grep -iE 'enabled services|bound services|crashed|Binding' ; adb shell cat $D/shared_prefs/autoclicker.xml | head -c 900; adb shell ls -lZ $D/shared_prefs $D/files/pictures
DPI=$(adb shell wm density | grep -o '[0-9]*' | tail -1)
adb shell input tap $((SW / 2)) $((SH - 120 * DPI / 160))   # the Start button
echo tapped at $SW $SH $DPI; sleep 1; snap after1; sleep 4; snap after5; sleep 10; snap end; adb shell cat $D/shared_prefs/autoclicker.xml | head -c 900
TAPS=$(adb shell cat $D/shared_prefs/autoclicker.xml | grep -o 'totalTaps&quot;:[0-9]*' | grep -o '[0-9]*$')
echo "taps by the reaction: ${TAPS:-none}"
adb logcat -d -b crash
if adb logcat -d -b crash | grep -q "Process: $P"; then echo "::error::Autoclicker crashed in a run with a reaction"; exit 1; fi
if [ "${TAPS:-0}" -lt 1 ]; then echo "::error::The reaction never tapped its picture"; exit 1; fi
echo "The reaction works."

echo "== ui"
adb shell am force-stop $P; sleep 1
adb shell settings put secure enabled_accessibility_services '""'
adb shell am start -W -n $P/.MainActivity; sleep 4
for i in 1 2 3 4 5 6 7 8; do adb shell input swipe 300 440 300 240 600; sleep 1; snap ui$i; done
ui() { adb shell uiautomator dump /sdcard/u.xml >/dev/null; adb shell cat /sdcard/u.xml | python3 -c "
import re,sys
m=re.search(r'text=\"[^\"]*'+re.escape(sys.argv[1])+r'[^\"]*\"[^>]*bounds=\"\[(\d+),(\d+)\]\[(\d+),(\d+)\]', sys.stdin.read())
print((int(m[1])+int(m[3]))//2,(int(m[2])+int(m[4]))//2) if m else print('0 0')" "$1"; }
back() { for i in 1 2 3 4 5 6 7 8 9; do p=$(ui "$1"); [ "$p" != "0 0" ] && [ ${p#* } -lt 480 ] && break; adb shell input swipe 300 $2 300 $3 400; sleep 1; done; echo "$1 at $p"; }
back "When I see Icon" 260 400; adb shell input tap $p; sleep 1; snap open1
back "Play a macro" 400 260; adb shell input tap $p; sleep 1; snap open2
back "Pick a macro" 400 260; adb shell input tap $p; sleep 1; snap dlg1; adb shell input keyevent KEYCODE_BACK; sleep 1
back "Start over" 400 260; adb shell input tap $p; sleep 1; snap open3
back "+  When I see" 400 260; adb shell input tap $p; sleep 1; snap dlg2
adb logcat -d -b crash | grep -A15 "Process: $P" && exit 1
echo "UI ok"
