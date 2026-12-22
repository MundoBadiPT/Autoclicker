python3 -m pip install -q --break-system-packages pillow
adb shell wm size 1080x2280; adb shell wm density 420; sleep 3
P=com.mundobadipt.autoclicker
adb install -r TapTarget.apk; adb install -r Autoclicker-Android.apk; adb shell am start -W -n $P/.MainActivity; sleep 4
cat > film.py <<'PY'
import time, base64, io, subprocess, threading
from PIL import Image
NOSTART=False
src=open('.github/scripts/android_taps.py').read().split("print('== taps")[0].replace("    since = uptime()\n    sh('input","    if NOSTART: return [], 0\n    since = uptime()\n    sh('input"); exec(src)
def out(n,b):
    t=base64.b64encode(b).decode()
    for i in range(0,len(t),30000): print('D:%s:%s'%(n,t[i:i+30000]))
def cap(): return Image.open(io.BytesIO(subprocess.run(['adb','exec-out','screencap','-p'],capture_output=True).stdout)).convert('RGB')
def shot(n): im=cap().resize((720,1280),Image.LANCZOS); b=io.BytesIO(); im.save(b,'JPEG',quality=88); out(n,b.getvalue())
def swipe(k=5): sh('input swipe %d %d %d %d 600'%(W//2,H*70//100,W//2,H*(70-k*10)//100)); time.sleep(1.2)
def tap(x,y,s=1.2): sh('input tap %d %d'%(x,y)); time.sleep(s)
def dump():
    sh('uiautomator dump /sdcard/u.xml'); return sh('cat /sdcard/u.xml')
def find(t):
    for m in re.finditer(r'text="([^"]*)"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"',dump()):
        if t in m[1]: return (int(m[2])+int(m[4]))//2,(int(m[3])+int(m[5]))//2
    print('FAIL no '+t); return None
def hit(t,s=1.2):
    p=find(t)
    if p: tap(*p,s)
print('ok  ',W,H,DPI)
def scroll_to(t,n=12):
    for i in range(n):
        p=find(t,True)
        if p and H*12//100<p[1]<H*70//100: return p
        sh('input swipe %d %d %d %d 700'%(W-40,H*60//100,W-40,H*38//100)); time.sleep(1)
    print('FAIL no '+t); return None
def find(t,quiet=False):
    for m in re.finditer(r'(?:text|content-desc)="([^"]*)"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"',dump()):
        if t in m[1] or t in m[0].split('bounds')[0]: return (int(m[2])+int(m[4]))//2,(int(m[3])+int(m[5]))//2
    if not quiet: print('FAIL no '+t)
    return None
def box(t):
    for m in re.finditer(r'<node[^>]*>',dump()):
        if 'content-desc="%s"'%t in m[0]: return [int(v) for v in re.search(r'bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"',m[0]).groups()]
    print('FAIL no box '+t); return [0,0,W,H]
def prefs(): return json.loads(re.search(r'<string name="data">(.*?)</string>',sh('cat %s/shared_prefs/autoclicker.xml'%D),re.S)[1].replace('&quot;','"').replace('&amp;','&'))
def ok(c,t): print(('ok   ' if c else 'FAIL ')+t)
Y=H*80//100
S=dict(mode=1,seqStop=2,seqSecs=60,seqOrder=0,pressMs=30,theme=13,panelX=0,panelY=H//5,spots=[
 {'x':W//5,'y':Y,'name':'Left thumb','wait':250},{'x':W*2//5,'y':Y,'name':'Up','wait':250},{'x':W*3//5,'y':Y,'name':'Down','wait':250},{'x':W*4//5,'y':Y,'name':'Right thumb','wait':250}])
NOSTART=True
run(1,**S); scroll_to('Play on the beat'); shot('b1'); hit('Play on the beat',2)
q=prefs(); ok(q.get('seqBeat') and q['beatMs']==125 and q['beatSteps']==8 and [s.get('beat') for s in q['spots']]==['x','..x','....x','......x'],'laid out from the waits: %s %s %s'%(q.get('beatMs'),q.get('beatSteps'),[s.get('beat') for s in q['spots']]))
shot('b2'); p=scroll_to('Boxes in a pattern'); shot('b3'); hit('16',2)
G=dict(S,seqBeat=True,beatMs=130,beatSteps=16,beatSong='AAAB')
for sp,b in zip(G['spots'],['x...x...x...x/x.x.x','..x---....x---/......x---','....x.......x/....x','......x.......x/........x---x---']): sp['beat']=b
run(1,**G); scroll_to('Beat grid'); time.sleep(1); b=box('Beat grid'); left=30*DPI//160; cw=(b[2]-b[0]-left)/16; rh=(b[3]-b[1])/4; cell=lambda r,c:(int(b[0]+left+(c+.5)*cw),int(b[1]+(r+.5)*rh))
shot('b4'); tap(*cell(0,1)); x,y=cell(0,9); x2,_=cell(0,11); sh('input swipe %d %d %d %d 500'%(x,y,x2,y)); time.sleep(1.5); tap(*cell(2,4)); shot('b5')
v=[s.get('beat') for s in prefs()['spots']]; ok(v[0].split('/')[0]=='xx..x...xx--x' or v[0].split('/')[0]=='xx..x...xx--x..','a tap and a drag on the grid: '+v[0]); ok(v[2].split('/')[0]=='............x','a tap on a box takes it away: '+v[2])
x,y=cell(1,7); sh('input swipe %d %d %d %d 500'%(x,y,x,y-500)); time.sleep(1); ok([s.get('beat') for s in prefs()['spots']]==v,'scrolling over the grid changes nothing')
run(1,**G); scroll_to('Tap it in'); hit('Tap it in',1); b=box('Pads'); shot('b6')
for k in range(6): sh('input tap %d %d'%(b[0]+(b[2]-b[0])*(1+2*(k%2))//4,b[1]+(b[3]-b[1])*(1+2*(k//2%2))//4)); time.sleep(.3)
sh('input swipe %d %d %d %d 900'%(b[0]+80,b[1]+80,b[0]+81,b[1]+80)); shot('b7'); hit('Done',2); v2=[s.get('beat') for s in prefs()['spots']]; ok(v2!=[s['beat'] for s in G['spots']],'the pads put taps on the grid: %s'%v2)
scroll_to('Fill'); hit('Fill'); shot('b8'); hit('A groove',2); shot('b9')
run(1,**G); hit('Ready-made'); swipe(3); shot('b10')
run(1,**G); scroll_to('Rounds'); shot('b11')
NOSTART=False
taps,_=run(6,**G); print('ok   a run: %d taps'%len(taps)); shot('b12')
sh('input keyevent 25'); time.sleep(1)
t=threading.Thread(target=lambda: run(9,**G)); t.start()
time.sleep(8); wait_for(lambda: 'com.mundobadipt.target' in focus(),20)
sh('screenrecord --time-limit 7 --bit-rate 4000000 --size 720x1280 /sdcard/v.mp4'); t.join(); adb('pull','/sdcard/v.mp4','v.mp4'); out('a_vseq',open('v.mp4','rb').read())
c=adb('logcat','-d','-b','crash'); print('FAIL crash '+c[:3000] if 'Process: '+P in c else 'ok   no crash')
PY
python3 film.py
