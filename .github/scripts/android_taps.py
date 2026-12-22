#!/usr/bin/env python3
"""Real taps on an emulator: runs Click and Sequence mode over a test app that logs every touch it gets.
Used by android_smoke.sh (which installs Pillow for it). The emulator needs root (the google_apis images have it)."""
import json, os, re, subprocess, sys, time
from xml.sax.saxutils import escape, unescape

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


def show_target(button=False):
    sh('am force-stop com.mundobadipt.target')
    sh('am start -W -n com.mundobadipt.target/.Target --ez button ' + str(button).lower())


def service_on():
    for _ in range(3):   # Android sometimes needs a second try to start a service that was just stopped
        sh("settings put secure enabled_accessibility_services '\"\"'")
        wait_for(lambda: not bound(), 5)
        time.sleep(1)
        sh('settings put secure enabled_accessibility_services %s/%s.ClickService' % (P, P))
        sh('settings put secure accessibility_enabled 1')
        if wait_for(bound, 10): return
    print('     The accessibility service did not start')


def run(secs, button=False, **data):
    """Starts the app with these settings, presses Start over the test app, and returns the taps it got.
    button: the test app shows a button that moves each time it's tapped."""
    sh('am force-stop ' + P)
    # Android switches the accessibility service off when it hears about the force-stop. A slow emulator can hear it
    # seconds later, in the middle of the run.
    sh('timeout 20 am wait-for-broadcast-idle')
    base = {'startDelay': 0, 'autoUpdate': False, 'seenIntro': True, 'showSpots': True, 'clickX': W // 2, 'clickY': H // 2,
            'panelX': 0, 'panelY': H // 5}
    base.update(data)
    with open('prefs.xml', 'w') as f:
        f.write("<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n<string name=\"data\">" + escape(json.dumps(base)) + '</string>\n</map>\n')
    owner = sh('stat -c %u:%g ' + D).strip()
    sh('mkdir -p %s/shared_prefs' % D)
    adb('push', 'prefs.xml', D + '/shared_prefs/autoclicker.xml')
    sh('chown -R %s %s/shared_prefs; restorecon -R %s' % (owner, D, D))
    service_on()
    show_target(button)
    wait_for(lambda: 'com.mundobadipt.target' in focus())
    sh('am start -W -n %s/.MainActivity' % P)
    wait_for(lambda: P in focus())
    time.sleep(1.5)   # until it's drawn
    # The Start button. Starting a run hides the app; right after an install, a slow emulator may still show the app's
    # start picture, and then the press is lost.
    for again in range(3):
        since = uptime()
        sh('input tap %d %d' % (W // 2, H - 120 * DPI // 160))
        if wait_for(lambda: P + '/' not in focus(), 4): break
        print('     Start did nothing yet (%s, service %s)' % (focus().strip(), 'on' if bound() else 'off'))
        if not bound(): service_on()
    time.sleep(1)
    c = cpu_ms()
    time.sleep(max(0, secs - 1))
    used = (cpu_ms() - c) / max(1, secs - 1) / 10
    time.sleep(2)
    taps = [t for t in got_taps() if t[0] > since]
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
    g = W // 8   # the panel is at the left side
    x, y, w, h = W * 2 // 5, H // 2, 3 * g + 1, 2 * g + 1
    taps, _ = run(6, mode=0, interval=60, pressMs=10, stopMode=1, stopCount=24, useArea=True, areaX=x, areaY=y, areaW=w, areaH=h, areaPath=2, areaGap=g,
                  breaks=True, breakAfter=6, breakMs=500)
    want = [(x + g * (c if r % 2 == 0 else 3 - c), y + g * r) for r in range(3) for c in range(4)] * 2
    got = [(t[1], t[2]) for t in taps]
    check(len(got) == 24 and all(abs(a[0] - b[0]) <= 1 and abs(a[1] - b[1]) <= 1 for a, b in zip(got, want)), 'zigzag through an area: %s' % got[:13])
    rests = [i + 1 for i, (a, b) in enumerate(zip(taps, taps[1:])) if b[0] - a[0] > 400]
    check(rests == [6, 12, 18], 'a break after every 6 taps: %s' % rests)
    spots = [{'x': W // 2, 'y': H // 3 + 100 * i, 'wait': 40, 'times': 2 if i == 1 else 1, 'every': 2 if i == 2 else 1, 'press': 150 if i == 0 else 0} for i in range(3)]
    taps, _ = run(4, mode=1, pressMs=10, spots=spots, seqRounds=4, seqGap=300, seqOrder=2)
    got = ''.join(str(round((t[2] - H // 3) / 100) + 1) for t in taps)
    check(got == '1223' + '221' + '1223' + '221', 'a sequence there and back, spot 3 every 2 rounds: ' + got)
    check(all((t[3] >= 120) == (g == '1') for t, g in zip(taps, got)), 'spot 1 has its own press time: %s' % [t[3] for t in taps])
    # Sequence: a start, an end, and a spot on its own clock
    def seen(taps): return ''.join(str(round((t[2] - H // 3) / 60) + 1) for t in taps)
    at = lambda i, **more: dict({'x': W * 3 // 4, 'y': H // 3 + 60 * (i - 1), 'wait': 100}, **more)
    taps, _ = run(6, mode=1, pressMs=10, seqRounds=30, spots=[at(4, when=2), at(2), at(3, when=3, clock=1), at(1, when=1)])
    got = seen(taps); clock = [t[0] for t, g in zip(taps, got) if g == '3']
    check(got[:1] == '1' and got[-1:] == '4' and (got.count('1'), got.count('2'), got.count('4')) == (1, 30, 1), 'a start, 30 rounds and an end: ' + got)
    check(3 <= len(clock) <= 4 and all(900 < b - a < 1150 for a, b in zip(clock, clock[1:])), 'a spot on its own clock: %s' % [b - a for a, b in zip(clock, clock[1:])])
    # two fingers at the same moment, then a slide
    taps, _ = run(4, mode=1, pressMs=60, seqRounds=8, spots=[at(1), at(3, together=True), at(5, slide=True, x2=W // 2, y2=H // 4, press=200)])
    got = seen(taps); times = {g: [t[0] for t, h in zip(taps, got) if g == h] for g in '135'}
    check([len(times[g]) for g in '135'] == [8, 8, 8] and all(abs(a - b) <= 8 for a, b in zip(times['1'], times['3'])), 'two fingers at the same moment: ' + got)
    ends = [t[4:6] for t, g in zip(taps, got) if g == '5']
    check(all(abs(x - W // 2) <= 4 and abs(y - H // 4) <= 4 for x, y in ends), 'a slide ends where it should: %s' % ends)
    # the beat grid: a finger that stays down while others tap, everything on its step, three rounds long
    step, lines = 125, {'1': 'x---....x---', '3': '..x..x...x', '5': 'x.x.x.x.x.x.x.x'}
    taps, _ = run(9, mode=1, pressMs=30, seqRounds=3, seqBeat=True, beatMs=step, beatSong='A', spots=[at(int(g), beat=b) for g, b in lines.items()])
    got = seen(taps); times = {g: [t for t, h in zip(taps, got) if g == h] for g in lines}
    want = {g: [(r * 16 + i) * step for r in range(3) for i, c in enumerate(b) if c == 'x'] for g, b in lines.items()}
    check({g: len(v) for g, v in times.items()} == {g: len(v) for g, v in want.items()}, 'the beat grid plays everything: %s' % {g: len(v) for g, v in times.items()})
    if taps:
        first = min(t[0] for t in taps)
        off = sorted(abs(t[0] - first - w) for g in lines for t, w in zip(sorted(times[g]), want[g]))
        print('     off the beat: half of them %d ms at most, the worst %d ms' % (off[len(off) // 2], off[-1]))
        check(off[len(off) * 8 // 10] <= 40, 'and on the beat: %s' % off)
        check(all(420 <= t[3] <= 560 for t in times['1']), 'a finger stays down for four steps: %s' % [t[3] for t in times['1']])
    if int(sh('getprop ro.build.version.sdk')) >= 30:
        # a button that moves: found by its picture, wherever it is
        import io
        from PIL import Image
        sh('am force-stop ' + P); show_target(True)
        wait_for(lambda: 'com.mundobadipt.target' in focus()); time.sleep(2)
        im = Image.open(io.BytesIO(subprocess.run(['adb', 'exec-out', 'screencap', '-p'], capture_output=True).stdout)).convert('RGB')
        yellow = [(x, y) for y in range(0, H, 2) for x in range(0, W, 2) if im.getpixel((x, y))[0] > 240 and 150 < im.getpixel((x, y))[1] < 220 and im.getpixel((x, y))[2] < 90]
        box = (min(p[0] for p in yellow), min(p[1] for p in yellow), max(p[0] for p in yellow), max(p[1] for p in yellow))
        im.crop(box).save('button.png')
        sh('mkdir -p %s/files/pictures' % D)
        adb('push', 'button.png', D + '/files/pictures/button.png')
        sh('chown -R %s %s/files; restorecon -R %s' % (sh('stat -c %u:%g ' + D).strip(), D, D))
        pics = [{'name': 'Button', 'file': 'button.png', 'capW': W, 'capH': H, 'off': True}]
        find = {'x': 5, 'y': 5, 'wait': 700, 'look': 1, 'pic': 'button.png'}
        taps, _ = run(9, button=True, mode=1, pressMs=20, seqRounds=6, pics=pics, spots=[find])
        places = [(.6, .3), (.8, .55), (.55, .7), (.8, .35), (.6, .3), (.8, .55)]
        near = [abs(t[1] - W * x) < W / 10 and abs(t[2] - H * y) < H / 10 for t, (x, y) in zip(taps, places)]
        check(len(taps) == 6 and all(near), 'follows a button that moves: %s' % [t[1:3] for t in taps])
        # it isn't there: the spot is left out, and the one on its own clock goes on meanwhile
        taps, _ = run(8, mode=1, pressMs=20, seqRounds=2, pics=pics, spots=[dict(find, lookMs=2500), at(2, when=3, clock=1), at(3)])
        got = seen(taps)
        check(got.count('3') == 2 and 5 <= got.count('2') <= 7, 'looks in vain while a clock goes on: ' + got)
        taps, _ = run(4, mode=1, pressMs=20, seqRounds=3, pics=pics, spots=[at(1, look=2, pic='button.png', lookMs=0), at(2, look=3, pic='button.png', lookMs=0)])
        check(seen(taps) == '222', 'only if it is there, only if it is not: ' + seen(taps))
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
    # A stop right before the first tap: the countdown is over, the run hasn't begun. All in one go on the phone, to be on time.
    run(0, mode=0, interval=10, pressMs=10)
    volume_down(); time.sleep(1)
    sh('am force-stop ' + P); sh('timeout 20 am wait-for-broadcast-idle')
    prefs = json.loads(unescape(re.search(r'<string name="data">(.*?)</string>', sh('cat %s/shared_prefs/autoclicker.xml' % D), re.S)[1], {'&quot;': '"'}))
    prefs['startDelay'] = 1
    with open('prefs.xml', 'w') as f:
        f.write("<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n<string name=\"data\">" + escape(json.dumps(prefs)) + '</string>\n</map>\n')
    owner = sh('stat -c %u:%g ' + D).strip()
    adb('push', 'prefs.xml', D + '/shared_prefs/autoclicker.xml')
    sh('chown -R %s %s/shared_prefs; restorecon -R %s' % (owner, D, D))
    service_on(); show_target()
    sh('am start -W -n %s/.MainActivity' % P)
    wait_for(lambda: P in focus()); time.sleep(2)
    dev, _ = input_device('KEY_VOLUMEDOWN')
    sh('input tap %d %d; sleep 1.15; %s' % (W // 2, H - 120 * DPI // 160, ' ; '.join('sendevent %s %s' % (dev, e) for e in ('1 114 1', '0 0 0', '1 114 0', '0 0 0'))))
    check(still_taps() == 0, 'Volume Down stops a run that is about to begin')

    # Nothing may stay behind: many runs and turned screens, then the memory again
    def held():
        volume_down()   # a tap that a slow phone missed would leave a run (and its spots) on
        sh('kill -10 $(pidof %s)' % P); time.sleep(2)   # has Android clean up the app's memory
        m = sh('dumpsys meminfo ' + P)
        num = lambda what: int((re.search(what + r':?\s+(\d+)', m) or [0, 0])[1])
        return {'MB': num('TOTAL PSS') / 1024 or num('TOTAL') / 1024, 'graphics MB': num('Graphics') / 1024, 'windows': num('ViewRootImpl'), 'screens': num('Activities'), 'services': num('AppContexts')}

    looks = int(sh('getprop ro.build.version.sdk')) >= 30
    more = dict(pics=[dict(pics[0], off=False)], picScan=0) if looks else {}
    run(1, mode=3 if looks else 0, interval=10, pressMs=10, **more)
    play = (44 * DPI // 160, H // 5 + 64 * DPI // 160)
    def rounds(n):
        for i in range(n): sh('input tap %d %d; sleep 0.%d; input tap %d %d; sleep 0.2' % (*play, 6 + i % 3, *play))   # stops at every moment of a look
    def turns(n):
        sh('settings put system accelerometer_rotation 0; am start -W -n %s/.MainActivity' % P)
        for i in range(n): sh('settings put system user_rotation %d; sleep 1' % (1 - i % 2))
        sh('settings put system user_rotation 0; input keyevent KEYCODE_HOME; sleep 1')
    volume_down(); rounds(8); volume_down(); turns(4)
    a = held(); rounds(30); volume_down(); turns(10); b = held()   # a run left on would tap the app's own buttons while it's open
    print('     before 30 runs and 10 turns: %s\n     after: %s' % (a, b))
    check(b['MB'] - a['MB'] < 12, 'memory stays the same: %+.1f MB' % (b['MB'] - a['MB']))
    if b['windows'] > a['windows']: print('     taps still going: %d\n%s' % (still_taps(), sh("dumpsys window windows | grep -A5 'Window{.*%s'" % P)))
    check(b['windows'] <= a['windows'] and b['screens'] <= max(1, a['screens']), 'no windows or screens stay behind')
crash = adb('logcat', '-d', '-b', 'crash')
if 'Process: ' + P in crash: print(crash); failed.append('crash')
if failed: print('::error::Tap test: ' + '; '.join(failed)); sys.exit(1)
print('The taps are right.')
