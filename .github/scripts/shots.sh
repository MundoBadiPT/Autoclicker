python3 -m pip install -q --break-system-packages pillow
adb shell wm size 1080x2280; adb shell wm density 420; sleep 3
P=com.mundobadipt.autoclicker
curl -sLo rel.apk https://github.com/MundoBadiPT/Autoclicker/releases/download/android-v1.5.0/Autoclicker-Android.apk
adb install -r TapTarget.apk; adb install -r rel.apk; adb shell am start -W -n $P/.MainActivity; sleep 4
cat > film.py <<'PY'
import time, base64, io, subprocess
from PIL import Image
NOSTART=False
src=open('.github/scripts/android_taps.py').read().split("print('== taps")[0].replace("    since = uptime()\n    sh('input","    if NOSTART: return [], 0\n    since = uptime()\n    sh('input"); exec(src)
def out(n,b):
    t=base64.b64encode(b).decode()
    for i in range(0,len(t),30000): print('D:%s:%s'%(n,t[i:i+30000]))
def shot(n):
    im=Image.open(io.BytesIO(subprocess.run(['adb','exec-out','screencap','-p'],capture_output=True).stdout)).convert('RGB'); im=im.resize((720,1520),Image.LANCZOS); b=io.BytesIO(); im.save(b,'JPEG',quality=88); out(n,b.getvalue())
def swipe(k=5): sh('input swipe %d %d %d %d 600'%(W//2,H*62//100,W//2,H*(62-k*10)//100)); time.sleep(1.2)
print('ok  ',W,H,DPI)
c=lambda k: 135*k+67
A=dict(mode=0,useArea=True,areaX=c(2),areaY=c(6),areaW=135*5+1,areaH=135*7+1,areaPath=2,areaGap=135,interval=80,pressMs=20,breaks=True,breakAfter=24,breakMs=500,panelX=0,panelY=H//5)
S=dict(mode=1,seqRounds=0,seqGap=400,seqOrder=2,pressMs=20,spots=[{'x':c(4),'y':c(5),'wait':120},{'x':c(6),'y':c(7),'wait':120,'times':2},{'x':c(6),'y':c(10),'wait':120},{'x':c(4),'y':c(12),'wait':120,'press':300},{'x':c(3),'y':c(8),'wait':300,'every':3}])
NOSTART=True
run(1,**A); shot('a_click1'); swipe(); shot('a_click2')
run(1,**S); shot('a_seq1'); sh('input tap %d %d'%(W//2,H*46//100)); time.sleep(1); shot('a_seq2'); swipe(5); shot('a_seq3'); swipe(5); shot('a_seq4')
NOSTART=False
import threading
for n,d in (('a_vclick',A),('a_vseq',S)):
    t=threading.Thread(target=lambda: run(5,**d)); t.start()
    time.sleep(9); wait_for(lambda: 'com.mundobadipt.target' in focus(),20)
    sh('screenrecord --time-limit 5 --bit-rate 4000000 --size 720x1520 /sdcard/v.mp4'); t.join(); adb('pull','/sdcard/v.mp4','v.mp4'); out(n,open('v.mp4','rb').read()); shot(n+'_s')
PY
python3 film.py
