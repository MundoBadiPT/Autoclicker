python3 -m pip install -q --break-system-packages pillow
adb shell wm size 1080x2280; adb shell wm density 420; sleep 3
P=com.mundobadipt.autoclicker
adb install -r TapTarget.apk; adb install -r Autoclicker-Android.apk; adb shell am start -W -n $P/.MainActivity; sleep 4
cat > film.py <<'PY'
import time, base64, io, subprocess, threading
from PIL import Image
src=open('.github/scripts/android_taps.py').read().split("print('== taps")[0].replace("    # The Start button.","    if NOSTART: return [], 0\n    # The Start button."); exec(src)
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
run(1,**S); scroll_to('Play on the beat'); hit('Play on the beat',2)
q=prefs(); ok(q.get('seqBeat') and q['beatMs']==125 and q['beatSteps']==8 and [s.get('beat') for s in q['spots']]==['x','..x','....x','......x'],'laid out from the waits: %s %s %s'%(q.get('beatMs'),q.get('beatSteps'),[s.get('beat') for s in q['spots']]))
scroll_to('BOXES IN A PATTERN'); hit('16',2); ok(prefs().get('beatSteps')==16,'16 boxes: %s'%prefs().get('beatSteps'))
G=dict(S,seqBeat=True,beatMs=130,beatSteps=16,beatSong='AAAB')
for sp,b in zip(G['spots'],['x...x...x...x/x.x.x','..x---....x---/......x---','....x.......x/....x','......x.......x/........x---x---']): sp['beat']=b
run(1,**G); p=scroll_to('Fill')
if p and p[1]<H*60//100: sh('input swipe %d %d %d %d 900'%(W-40,H*40//100,W-40,H*40//100+H*62//100-p[1])); time.sleep(1)
time.sleep(1); b=box('Beat grid'); left=30*DPI//160; cw=(b[2]-b[0]-left)/16; rh=(b[3]-b[1])/4; print('grid',b); cell=lambda r,c:(int(b[0]+left+(c+.5)*cw),int(b[1]+(r+.5)*rh))
shot('b4'); tap(*cell(0,1)); x,y=cell(0,9); x2,_=cell(0,11); sh('input swipe %d %d %d %d 500'%(x,y,x2,y)); time.sleep(1.5); tap(*cell(2,4)); shot('b5')
v=[s.get('beat') for s in prefs()['spots']]; ok(v[0].split('/')[0]=='xx..x...xx--x' or v[0].split('/')[0]=='xx..x...xx--x..','a tap and a drag on the grid: '+v[0]); ok(v[2].split('/')[0]=='............x','a tap on a box takes it away: '+v[2])
x,y=cell(1,7); sh('input swipe %d %d %d %d 500'%(x,y,x,y-500)); time.sleep(1); ok([s.get('beat') for s in prefs()['spots']]==v,'scrolling over the grid changes nothing')
c=adb('logcat','-d','-b','crash'); print('FAIL crash '+c[:3000] if 'Process: '+P in c else 'ok   no crash')
PY
python3 film.py
