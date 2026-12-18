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
