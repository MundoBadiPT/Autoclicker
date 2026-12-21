P=com.mundobadipt.autoclicker
adb install -r TapTarget.apk; adb install -r Autoclicker-Android.apk; adb shell am start -W -n $P/.MainActivity; sleep 3
cat > dbg.py <<'PY'
import time
import subprocess
src=open('.github/scripts/android_taps.py').read().split("print('== taps")[0]; exec(src)
print('ok  ', input_device('ABS_MT_POSITION_X')); print('ok  ', input_device('KEY_VOLUMEDOWN')[0])
print('ok  devices', [ (d.split()[1], d.split('name:')[1].split('\n')[0]) for d in sh('getevent -pl').split('add device')[1:]])
def log(): return [l.split('): ')[-1].split('TapTarget: ')[-1] for l in adb('logcat','-d','-s','TapTarget').splitlines() if 'TapTarget' in l]
sh('am start -W -n com.mundobadipt.target/.Target'); time.sleep(2); adb('logcat','-c')
finger(200,400); time.sleep(1); print('ok  idle finger', log())
for name,go in [('finger',lambda: finger(44*DPI//160,H//5+64*DPI//160)),('input tap',lambda: sh('input tap %d %d'%(44*DPI//160,H//5+64*DPI//160)))]:
    run(1,mode=0,interval=10,pressMs=10); adb('logcat','-c'); go(); time.sleep(1); l=log(); print('ok  ',name,len(l),[x for x in l if 'cancel' in x][:5], l[:3], l[-3:])
    run(1,mode=0,interval=1000,pressMs=10); adb('logcat','-c'); go(); time.sleep(3); l=log(); print('ok  slow',name,len(l),l)
    print('ok  ', [x for x in sh('dumpsys window windows').splitlines() if 'autoclicker' in x and 'Window #' in x][:5])
PY
python3 dbg.py
adb shell dumpsys accessibility | grep -E 'label=|services' | cut -c1-200 | sed 's/^/ok  /'
