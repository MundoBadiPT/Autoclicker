#!/usr/bin/env python3
"""Real taps on an emulator: runs Click and Sequence mode over a test app that logs every touch it gets.
Used by android_smoke.sh (which installs Pillow for it). The emulator needs root (the google_apis images have it)."""
import os, subprocess, sys, time
from android_device import *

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
crash = adb('logcat', '-d', '-b', 'crash')
if 'Process: ' + P in crash: print(crash); failed.append('crash')
if failed: print('::error::Tap test: ' + '; '.join(failed)); sys.exit(1)
print('The taps are right.')
