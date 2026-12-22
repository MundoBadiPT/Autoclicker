#!/usr/bin/env python3
"""Films what Google Play wants to see about Accessibility (the consent screen, a no, a yes, and what it's for), and takes
the pictures for the store page. Run by google-play.yml on an emulator, with the Google Play version (APP is its id).
The files go to play-out/."""
import io, os, subprocess, sys, time
import xml.etree.ElementTree as ET
from PIL import Image
from android_device import *

OUT = 'play-out'
os.makedirs(OUT, exist_ok=True)
dp = lambda n: n * DPI // 160


def find(*texts):
    """The middle of the first thing on the screen with one of these texts. Only while the accessibility service is off:
    uiautomator switches it off for a moment."""
    for _ in range(6):
        sh('uiautomator dump /sdcard/ui.xml')
        try: root = ET.fromstring(adb('exec-out', 'cat', '/sdcard/ui.xml'))
        except ET.ParseError: time.sleep(1); continue
        for want in texts:
            for n in root.iter('node'):
                if want.lower() in (n.get('text', '').lower(), n.get('content-desc', '').lower()):
                    a, b, c, d = map(int, re.findall(r'\d+', n.get('bounds')))
                    return (a + c) // 2, (b + d) // 2
        time.sleep(1)
    print('     not on the screen:', texts, '- there is:', [n.get('text') for n in root.iter('node') if n.get('text')])
    return None


def press(*texts):
    at = find(*texts)
    check(at is not None, 'found "%s"' % texts[0])
    if at: sh('input tap %d %d' % at)
    time.sleep(1.5)


def shot(name):
    png = subprocess.run(['adb', 'exec-out', 'screencap', '-p'], capture_output=True).stdout
    im = Image.open(io.BytesIO(png)).convert('RGB')
    im.save('%s/%s.png' % (OUT, name))
    print('     picture', name, im.size)
    return im


def show_counter():
    sh('am force-stop com.mundobadipt.target')
    sh('am start -W -n com.mundobadipt.target/.Target --ez counter true')


def open_app(tab=None):
    sh('am start -W -n %s/%s.MainActivity%s' % (P, C, '' if tab is None else ' --ei tab %d' % tab))
    wait_for(lambda: P + '/' in focus())
    time.sleep(2)


adb('root'); time.sleep(3); adb('wait-for-device')
# a quiet status bar: a full battery, a round time and no notifications
sh('settings put global sysui_demo_allowed 1')
for c in ('enter', 'clock -e hhmm 1000', 'battery -e level 100 -e plugged false', 'network -e wifi show -e level 4 -e fully true', 'notifications -e visible false'):
    sh('am broadcast -a com.android.systemui.demo -e command ' + c)
print('== screen %dx%d, %d dpi' % (W, H, DPI))

# ---------- the video ----------
sh('am force-stop ' + P); sh('pm clear ' + P)
show_counter(); time.sleep(1)
sh('input keyevent KEYCODE_HOME'); time.sleep(2)
film = subprocess.Popen(['adb', 'shell', 'screenrecord --time-limit 175 --bit-rate 6000000 /sdcard/play.mp4'])
began = time.time()
marks = []
def mark(what): marks.append('%.1f %s' % (time.time() - began, what)); print('    ', marks[-1])
time.sleep(2)
mark('open'); open_app()
mark('disclosure'); shot('consent'); time.sleep(5)
mark('no'); press('No thanks'); time.sleep(2)
check(find('Open Accessibility') is not None, 'after a no the app is there, with Accessibility off')
mark('ask again'); press('Open Accessibility')
check(find('I agree') is not None, 'Open Accessibility asks again after a no')
time.sleep(3)
mark('yes'); press('I agree')
check(P + '/' not in focus(), 'a yes opens the Accessibility settings: ' + focus())
time.sleep(2)
mark('settings'); press('Autoclicker')
time.sleep(1)
press('Use Autoclicker', 'Use service', 'Off'); time.sleep(2)
shot('android-asks')
press('Allow'); time.sleep(2)
if not wait_for(bound, 5):
    print('     switching it on from the settings did not work, so by command'); service_on()
check(bound(), 'the service is on')
for _ in range(4):
    if P + '/' in focus(): break
    sh('input keyevent BACK'); time.sleep(1.2)
if P + '/' not in focus(): open_app()
time.sleep(2)
mark('ready')
# the counter app is behind it: pressing Start hides Autoclicker and shows what is behind
show_counter(); time.sleep(1); open_app()
since = uptime()
mark('start'); sh('input tap %d %d' % (W // 2, H - dp(120)))
time.sleep(12)
check(len([t for t in got_taps() if t[0] > since]) > 20, 'taps for the person')
mark('volume down'); volume_down(); time.sleep(1)
n = len(got_taps()); time.sleep(2)
check(len(got_taps()) == n, 'Volume Down stops it')
mark('end')
sh('pkill -2 screenrecord'); film.wait(20); time.sleep(2)
adb('pull', '/sdcard/play.mp4', OUT + '/play.mp4')
open(OUT + '/marks.txt', 'w').write('\n'.join(marks) + '\n')

# ---------- the pictures ----------
cx, cy = W // 2, H // 2
spots = [{'x': cx, 'y': cy, 'wait': 200, 'name': 'Big button', 'times': 5},
         {'x': W // 5, 'y': H // 3, 'wait': 400, 'name': 'Collect', 'every': 2},
         {'x': W * 4 // 5, 'y': H * 7 // 10, 'wait': 300, 'name': 'Scroll', 'slide': True, 'x2': W * 4 // 5, 'y2': H * 45 // 100, 'press': 400},
         {'x': W // 5, 'y': H * 7 // 10, 'name': 'Refresh', 'when': 3, 'clock': 30}]
steps = [{'k': 0, 'x': cx, 'y': cy, 'ms': 30, 't': 3}, {'k': 4, 'ms': 800, 't': 1}, {'k': 3, 'x': cx, 'y': H * 3 // 4, 'x2': cx, 'y2': H // 4, 'ms': 300, 't': 1},
         {'k': 2, 'x': W // 4, 'y': H // 2, 'ms': 600, 't': 1}, {'k': 5, 'ms': 0, 't': 1}]
base = {'startDelay': 0, 'consent': True, 'vibrate': False, 'interval': 100, 'clickX': cx, 'clickY': cy, 'totalTaps': 1284, 'spots': spots, 'seqRounds': 20, 'seqStop': 1,
        'seqs': [{'name': 'Daily round'}], 'macros': [{'name': 'Open and collect', 'repeat': 10, 'gap': 500, 'steps': steps}],
        'pics': [{'name': 'Start button', 'file': 'a.png', 'capW': W, 'capH': H}, {'name': 'Next arrow', 'file': 'b.png', 'capW': W, 'capH': H}]}


def fresh(**more):
    sh('am force-stop ' + P); sh('timeout 20 am wait-for-broadcast-idle')
    settings(dict(base, **more)); service_on(); show_counter()


from PIL import ImageDraw
for name, color, shape in (('a', '#22C55E', [(35, 25), (35, 95), (95, 60)]), ('b', '#F59E0B', [(25, 45), (65, 45), (65, 25), (100, 60), (65, 95), (65, 75), (25, 75)])):
    im = Image.new('RGB', (120, 120), color); ImageDraw.Draw(im).polygon(shape, fill='white'); im.save(name + '.png')
    sh('mkdir -p %s/files/pictures' % D); adb('push', name + '.png', D + '/files/pictures/%s.png' % name)
sh('chown -R %s %s/files; restorecon -R %s' % (sh('stat -c %u:%g ' + D).strip(), D, D))

for nr, (mode, name) in enumerate([(0, 'run-click'), (1, 'run-sequence')]):
    fresh(mode=mode, panelX=W - dp(96), panelY=H // 9)
    open_app(mode); sh('input tap %d %d' % (W // 2, H - dp(120)))
    time.sleep(7); shot(name)
for i, name in enumerate(['click', 'sequence', 'macro', 'picture', 'settings']):
    fresh(mode=min(i, 3)); open_app(i); time.sleep(1.5); shot('tab-' + name)
for theme in (3, 8): fresh(mode=0, theme=theme); open_app(0); time.sleep(1.5); shot('theme-%d' % theme)

crash = adb('logcat', '-d', '-b', 'crash')
if 'Process: ' + P in crash: print(crash); failed.append('crash')
if failed: print('::error::Google Play check: ' + '; '.join(failed)); sys.exit(1)
