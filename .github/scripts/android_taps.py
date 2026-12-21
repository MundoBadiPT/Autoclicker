#!/usr/bin/env python3
"""Real taps on an emulator: runs Click and Sequence mode over a test app that logs every touch it gets.
Used by android_smoke.sh. The emulator needs root (the google_apis images have it)."""
import json, os, re, subprocess, sys, time
from xml.sax.saxutils import escape

P = 'com.mundobadipt.autoclicker'
D = '/data/data/' + P
failed = []


def adb(*a, ok=True):
    r = subprocess.run(['adb', *a], capture_output=True, text=True)
    if ok and r.returncode: print('adb', *a, '->', r.stderr.strip())
    return r.stdout.replace('\r', '')


def sh(cmd): return adb('shell', cmd)


def check(ok, what):
    print(('ok   ' if ok else 'FAIL ') + what)
    if not ok: failed.append(what)


W, H = map(int, re.findall(r'(\d+)x(\d+)', sh('wm size'))[-1])
DPI = int(re.findall(r'\d+', sh('wm density'))[-1])


def cpu_ms():
    pid = sh('pidof ' + P).strip()
    f = sh('cat /proc/%s/stat' % pid).rsplit(')', 1)[1].split()
    return (int(f[11]) + int(f[12])) * 10


<<<<<<< HEAD
=======
def input_device(has):
    """The input device that has this, and the text getevent prints about it. Newer emulators have one touch
    device for every screen: the one ending in _1 belongs to the main screen."""
    found = [d for d in sh('getevent -pl').split('add device')[1:] if has in d]
    found.sort(key=lambda d: 'multi_touch_1"' not in d)
    if found: return re.search(r'/dev/input/event\d+', found[0])[0], found[0]
    print('no input device with ' + has); return None, ''


def volume_down():
    dev, _ = input_device('KEY_VOLUMEDOWN')
    if dev: sh(' ; '.join('sendevent %s %s' % (dev, e) for e in ('1 114 1', '0 0 0', '1 114 0', '0 0 0')))


def finger(x, y):
    dev, d = input_device('ABS_MT_POSITION_X')
    if not dev: return
    top = [int(re.search(a + r'.*max (\d+)', d)[1]) for a in ('ABS_MT_POSITION_X', 'ABS_MT_POSITION_Y')]
    down = ['3 47 0', '3 57 7', '3 53 %d' % (x * top[0] // W), '3 54 %d' % (y * top[1] // H), '3 58 50'] + ['1 330 1'] * ('BTN_TOUCH' in d) + ['0 0 0']
    up = ['3 47 0', '3 57 4294967295'] + ['1 330 0'] * ('BTN_TOUCH' in d) + ['0 0 0']
    sh(' ; '.join('sendevent %s %s' % (dev, e) for e in down) + ' ; sleep 0.15 ; ' + ' ; '.join('sendevent %s %s' % (dev, e) for e in up))


def focus(): return ' '.join(l for l in sh('dumpsys window').splitlines() if 'mCurrentFocus' in l)


def uptime(): return int(float(sh('cat /proc/uptime').split()[0]) * 1000)


def bound(): return 'Service[label=Autoclicker' in sh('dumpsys accessibility')


def wait_for(ready, secs=20):
    end = time.time() + secs
    while time.time() < end:
        if ready(): return True
        time.sleep(0.5)
    return False


def got_taps():
    return [tuple(map(int, l.split('tap ')[1].split())) for l in adb('logcat', '-d', '-s', 'TapTarget').splitlines() if ' tap ' in l]


>>>>>>> origin/main
def run(secs, **data):
    """Starts the app with these settings, presses Start over the test app, and returns the taps it got."""
    sh('am force-stop ' + P)
    base = {'startDelay': 0, 'autoUpdate': False, 'seenIntro': True, 'showSpots': True, 'clickX': W // 2, 'clickY': H // 2,
            'panelX': 0, 'panelY': H // 5}
    base.update(data)
    with open('prefs.xml', 'w') as f:
        f.write("<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n<string name=\"data\">" + escape(json.dumps(base)) + '</string>\n</map>\n')
    owner = sh('stat -c %u:%g ' + D).strip()
    sh('mkdir -p %s/shared_prefs' % D)
    adb('push', 'prefs.xml', D + '/shared_prefs/autoclicker.xml')
    sh('chown -R %s %s/shared_prefs; restorecon -R %s' % (owner, D, D))
<<<<<<< HEAD
    sh("settings put secure enabled_accessibility_services '\"\"'")
    time.sleep(1)
    sh('settings put secure enabled_accessibility_services %s/%s.ClickService' % (P, P))
    sh('settings put secure accessibility_enabled 1')
    time.sleep(2)
    sh('am start -W -n com.mundobadipt.target/.Target')
    time.sleep(1)
    sh('am start -W -n %s/.MainActivity' % P)
    time.sleep(3)
    adb('logcat', '-c')
=======
    for _ in range(3):   # Android sometimes needs a second try to start a service that was just stopped
        sh("settings put secure enabled_accessibility_services '\"\"'")
        wait_for(lambda: not bound(), 5)
        time.sleep(1)
        sh('settings put secure enabled_accessibility_services %s/%s.ClickService' % (P, P))
        sh('settings put secure accessibility_enabled 1')
        if wait_for(bound, 10): break
    sh('am start -W -n com.mundobadipt.target/.Target')
    wait_for(lambda: 'com.mundobadipt.target' in focus())
    sh('am start -W -n %s/.MainActivity' % P)
    wait_for(lambda: P in focus())
    time.sleep(1.5)   # until it's drawn
    since = uptime()
>>>>>>> origin/main
    sh('input tap %d %d' % (W // 2, H - 120 * DPI // 160))   # the Start button
    time.sleep(1.5)
    c = cpu_ms()
    time.sleep(max(0, secs - 1))
    used = (cpu_ms() - c) / max(1, secs - 1) / 10
    time.sleep(2)
<<<<<<< HEAD
    taps = [tuple(map(int, l.split('tap ')[1].split())) for l in adb('logcat', '-d', '-s', 'TapTarget').splitlines() if ' tap ' in l]
=======
    taps = [t for t in got_taps() if t[0] > since]
>>>>>>> origin/main
    return taps, used


def speed(name, taps, used, want):
    gaps = sorted(b[0] - a[0] for a, b in zip(taps, taps[1:]))
    if len(gaps) < 10: check(False, name + ': only %d taps' % len(taps)); return
    rate = (len(taps) - 1) * 1000 / (taps[-1][0] - taps[0][0])
    print('     %s: %d taps, %.1f a second (asked %.1f), gaps %d to %d ms, processor %.1f%%' % (name, len(taps), rate, want, gaps[0], gaps[-1], used))
    # Emulators on shared machines hiccup, so this only catches a speed that is clearly wrong.
    if not os.environ.get('ONLY_MEASURE'): check(0.85 * want <= rate <= 1.05 * want, name + ' keeps its speed')


adb('root'); time.sleep(3); adb('wait-for-device')
print('== taps, screen %dx%d' % (W, H))
speed('10 a second', *run(8, mode=0, interval=100, pressMs=20, stopMode=2, stopSecs=8), 10)
speed('20 a second', *run(8, mode=0, interval=50, pressMs=20, stopMode=2, stopSecs=8), 20)
speed('50 a second', *run(8, mode=0, interval=10, pressMs=10, stopMode=2, stopSecs=8), 50)
if not os.environ.get('ONLY_MEASURE'):
    taps, _ = run(4, mode=0, interval=20, pressMs=10, stopMode=1, stopCount=33)
    check(len(taps) == 33, 'stops after exactly 33 taps: %d' % len(taps))
<<<<<<< HEAD
    x, y, w, h = W // 2, H // 2, 301, 201
    taps, _ = run(6, mode=0, interval=60, pressMs=10, stopMode=1, stopCount=24, useArea=True, areaX=x, areaY=y, areaW=w, areaH=h, areaPath=2, areaGap=100,
                  breaks=True, breakAfter=6, breakMs=500)
    want = [(x + 100 * (c if r % 2 == 0 else 3 - c), y + 100 * r) for r in range(3) for c in range(4)] * 2
=======
    g = W // 8   # the panel is at the left side
    x, y, w, h = W * 2 // 5, H // 2, 3 * g + 1, 2 * g + 1
    taps, _ = run(6, mode=0, interval=60, pressMs=10, stopMode=1, stopCount=24, useArea=True, areaX=x, areaY=y, areaW=w, areaH=h, areaPath=2, areaGap=g,
                  breaks=True, breakAfter=6, breakMs=500)
    want = [(x + g * (c if r % 2 == 0 else 3 - c), y + g * r) for r in range(3) for c in range(4)] * 2
>>>>>>> origin/main
    got = [(t[1], t[2]) for t in taps]
    check(len(got) == 24 and all(abs(a[0] - b[0]) <= 1 and abs(a[1] - b[1]) <= 1 for a, b in zip(got, want)), 'zigzag through an area: %s' % got[:13])
    rests = [i + 1 for i, (a, b) in enumerate(zip(taps, taps[1:])) if b[0] - a[0] > 400]
    check(rests == [6, 12, 18], 'a break after every 6 taps: %s' % rests)
    spots = [{'x': W // 2, 'y': H // 3 + 100 * i, 'wait': 40, 'times': 2 if i == 1 else 1, 'every': 2 if i == 2 else 1, 'press': 150 if i == 0 else 0} for i in range(3)]
    taps, _ = run(4, mode=1, pressMs=10, spots=spots, seqRounds=4, seqGap=300, seqOrder=2)
    got = ''.join(str(round((t[2] - H // 3) / 100) + 1) for t in taps)
    check(got == '1223' + '221' + '1223' + '221', 'a sequence there and back, spot 3 every 2 rounds: ' + got)
    check(all((t[3] >= 120) == (g == '1') for t, g in zip(taps, got)), 'spot 1 has its own press time: %s' % [t[3] for t in taps])
<<<<<<< HEAD
    # Volume Down stops a fast run
    run(1, mode=0, interval=10, pressMs=10)
    sh('input keyevent KEYCODE_VOLUME_DOWN'); time.sleep(1); adb('logcat', '-c'); time.sleep(1.5)
    left = adb('logcat', '-d', '-s', 'TapTarget').count(' tap ')
    if left:   # keys sent by adb skip the volume filter on some Android versions: use the panel's own button
        sh('input tap %d %d' % (40 * DPI // 160, H // 5 + 70 * DPI // 160)); time.sleep(1); adb('logcat', '-c'); time.sleep(1.5)
        left = adb('logcat', '-d', '-s', 'TapTarget').count(' tap ')
    check(left == 0, 'stops during fast taps')
=======
    # Stopping a fast run, with presses that come from the (emulated) hardware like a real finger's
    def still_taps():
        time.sleep(1); since = uptime(); time.sleep(1.5)
        return len([t for t in got_taps() if t[0] > since])
    run(1, mode=0, interval=10, pressMs=10)
    check(still_taps() > 20, 'a run without an end goes on')
    volume_down()
    check(still_taps() == 0, 'Volume Down stops fast taps')
    run(1, mode=0, interval=10, pressMs=10)
    finger(44 * DPI // 160, H // 5 + 64 * DPI // 160)
    check(still_taps() == 0, 'touching the stop button stops fast taps')
>>>>>>> origin/main
crash = adb('logcat', '-d', '-b', 'crash')
if 'Process: ' + P in crash: print(crash); failed.append('crash')
if failed: print('::error::Tap test: ' + '; '.join(failed)); sys.exit(1)
print('The taps are right.')
