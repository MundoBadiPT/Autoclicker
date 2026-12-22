P=com.mundobadipt.autoclicker
adb install -r Autoclicker-Android.apk
adb install -r TapTarget.apk
adb shell am start -W -n $P/.MainActivity
sleep 5
python3 -m pip install -q --break-system-packages pillow
python3 .github/scripts/slide.py
