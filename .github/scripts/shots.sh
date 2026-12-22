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
sh('am force-stop '+P); show_target(True); wait_for(lambda: 'com.mundobadipt.target' in focus()); time.sleep(2)
im=cap(); size=W//6; x=round(W*.6)-size//2
ys=[y for y in range(0,H) if im.getpixel((x+4,y))[0]>240 and im.getpixel((x+4,y))[2]<90]; im.crop((x,ys[0],x+size,ys[-1])).save('b.png')
sh('mkdir -p %s/files/pictures'%D); adb('push','b.png',D+'/files/pictures/b.png'); sh('chown -R %s %s/files; restorecon -R %s'%(sh('stat -c %u:%g '+D).strip(),D,D))
pics=[{'name':'Chest','file':'b.png','capW':W,'capH':H,'off':True}]
Y=H*85//100
S=dict(mode=1,seqStop=2,seqSecs=60,seqOrder=0,pressMs=30,pics=pics,seqs=[{'name':'Chest hunt'},{'name':'Daily bonus','spots':[{'x':1,'y':1}]}],panelX=0,panelY=H//5,spots=[
 {'x':0,'y':0,'name':'The chest','look':1,'pic':'b.png','wait':250,'waitMax':450},
 {'x':W//4,'y':Y,'name':'Left thumb','wait':150,'times':2},{'x':W*3//4,'y':Y,'together':True,'name':'Right thumb'},
 {'x':W//2,'y':H*78//100,'name':'Skill','when':3,'clock':2,'wait':50},
 {'x':W//4,'y':H//2,'x2':W*3//4,'y2':H//2,'slide':True,'name':'Swipe the field','every':3,'wait':300,'press':250},
 {'x':W//2,'y':H*93//100,'name':'Collect','when':2,'wait':500}])
NOSTART=True
run(1,**S); shot('s1'); swipe(); shot('s2'); swipe(); swipe(); shot('s3')
run(1,**S); hit('The chest'); swipe(5); shot('s4'); swipe(5); shot('s5'); 
run(1,**S); swipe(6); hit('Skill'); swipe(5); shot('s6'); swipe(5); shot('s6b')
DONE=(900,281)
run(1,**S); tap(285,805); shot('s7'); tap(W//2,H*36//100,2); shot('s8'); tap(W//2,H//2); tap(*DONE,s=2); shot('s9'); tap(W//3,H*7//10); tap(W*2//3,H*7//10); shot('s10'); tap(*DONE,s=4); shot('s11'); swipe(5); shot('s12')
# rehearse
run(1,**S); since=uptime(); tap(795,805,2.0)
t=threading.Thread(target=lambda: sh('screenrecord --time-limit 5 --bit-rate 4000000 --size 720x1280 /sdcard/r.mp4')); t.start(); time.sleep(1); shot('r1'); time.sleep(.4); shot('r2'); t.join(); adb('pull','/sdcard/r.mp4','r.mp4'); out('a_vclick',open('r.mp4','rb').read())
n=len([t for t in got_taps() if t[0]>since]); print(('ok   ' if n==0 else 'FAIL ')+'a rehearsal taps nothing: %d'%n)
print('ok   prefs '+re.sub(r'&quot;','"',sh('cat %s/shared_prefs/autoclicker.xml'%D))[:1500])
NOSTART=False
t=threading.Thread(target=lambda: run(7,button=True,**S)); t.start()
time.sleep(9); wait_for(lambda: 'com.mundobadipt.target' in focus(),20)
sh('screenrecord --time-limit 7 --bit-rate 4000000 --size 720x1280 /sdcard/v.mp4'); t.join(); adb('pull','/sdcard/v.mp4','v.mp4'); out('a_vseq',open('v.mp4','rb').read()); shot('film_end')
sh('input keyevent 25'); time.sleep(1); sh('am start -W -n %s/.MainActivity'%P); time.sleep(2); swipe(5); shot('after')
c=adb('logcat','-d','-b','crash'); print('FAIL crash '+c[:3000] if 'Process: '+P in c else 'ok   no crash')
PY
python3 film.py
