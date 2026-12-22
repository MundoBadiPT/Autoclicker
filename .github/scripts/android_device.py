"""The app on an emulator (with root: the google_apis images have it): settings, taps and keys. For android_taps.py and play_store.py."""
import json, os, re, subprocess, time
from xml.sax.saxutils import escape

P = os.environ.get('APP', 'com.mundobadipt.autoclicker')   # the app's id; the Google Play version has another one
C = 'com.mundobadipt.autoclicker'                          # where its classes are, in both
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
        sh('settings put secure enabled_accessibility_services %s/%s.ClickService' % (P, C))
        sh('settings put secure accessibility_enabled 1')
        if wait_for(bound, 10): return
    print('     The accessibility service did not start')


def settings(data):
    """Puts these settings on the phone, where the app keeps them. Only while the app isn't running."""
    with open('prefs.xml', 'w') as f:
        f.write("<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n<string name=\"data\">" + escape(json.dumps(data)) + '</string>\n</map>\n')
    owner = sh('stat -c %u:%g ' + D).strip()
    sh('mkdir -p %s/shared_prefs' % D)
    adb('push', 'prefs.xml', D + '/shared_prefs/autoclicker.xml')
    sh('chown -R %s %s/shared_prefs; restorecon -R %s' % (owner, D, D))


def run(secs, button=False, **data):
    """Starts the app with these settings, presses Start over the test app, and returns the taps it got.
    button: the test app shows a button that moves each time it's tapped."""
    sh('am force-stop ' + P)
    # Android switches the accessibility service off when it hears about the force-stop. A slow emulator can hear it
    # seconds later, in the middle of the run.
    sh('timeout 20 am wait-for-broadcast-idle')
    base = {'startDelay': 0, 'autoUpdate': False, 'seenIntro': True, 'consent': True, 'showSpots': True, 'clickX': W // 2, 'clickY': H // 2,
            'panelX': 0, 'panelY': H // 5}
    base.update(data)
    settings(base)
    service_on()
    show_target(button)
    wait_for(lambda: 'com.mundobadipt.target' in focus())
    sh('am start -W -n %s/%s.MainActivity' % (P, C))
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
