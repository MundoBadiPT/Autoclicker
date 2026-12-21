P=com.mundobadipt.autoclicker
python3 -m pip install -q --break-system-packages pillow
bash android/tests/target/build.sh $PWD/TapTarget.apk; adb install -r TapTarget.apk
curl -sLo old.apk https://github.com/MundoBadiPT/Autoclicker/releases/download/android-v1.4.0/Autoclicker-Android.apk; ls -l old.apk Autoclicker-Android.apk
adb install -r old.apk; adb shell am start -W -n $P/.MainActivity; sleep 4
echo "ok   BEFORE"; ONLY_MEASURE=1 python3 .github/scripts/android_taps.py
adb install -r Autoclicker-Android.apk
echo "ok   AFTER"; ONLY_MEASURE=1 python3 .github/scripts/android_taps.py
shot() { adb exec-out screencap -p > s.png; python3 - "$1" <<'PY'
import sys,base64,io
from PIL import Image
im=Image.open('s.png').convert('RGB'); im.thumbnail((700,1100)); b=io.BytesIO(); im.save(b,'JPEG',quality=70); t=base64.b64encode(b.getvalue()).decode()
for i in range(0,len(t),4000): print('D:'+sys.argv[1]+':'+t[i:i+4000])
PY
}
cat > shots.py <<'PY'
import sys; sys.path.insert(0,'.github/scripts')
import importlib.util,subprocess,time,os
src=open('.github/scripts/android_taps.py').read().split("adb('root')")[0]; exec(src)
adb('root'); time.sleep(2); adb('wait-for-device')
def shot(n): subprocess.run(['bash','-c','source shotfn.sh; shot '+n])
A=dict(useArea=True,areaX=300,areaY=900,areaW=500,areaH=400,areaPath=2,areaGap=100,breaks=True,interval=40,pressMs=10)
S=[{'x':300,'y':900,'wait':40,'times':2,'every':3,'press':150},{'x':600,'y':900,'wait':40}]
def swipe(): sh('input swipe %d %d %d %d 300'%(W//2,H*6//10,W//2,H*2//10)); time.sleep(1)
run(1,mode=0,**A); shot('arearun')
sh('am start -W -n %s/.MainActivity'%P); time.sleep(2); shot('click1'); swipe(); shot('click2'); 
run(1,mode=1,spots=S,seqRounds=1,seqOrder=1); shot('seqrun'); sh('am start -W -n %s/.MainActivity'%P); time.sleep(2); shot('seq1'); sh('input tap %d %d'%(W//2,H*45//100)); time.sleep(1); shot('seq2'); swipe(); shot('seq3')
run(1,mode=0,useArea=True,startDelay=30); sh('am start -W -n %s/.MainActivity'%P); time.sleep(1); shot('noarea')
PY
declare -f shot > shotfn.sh
python3 shots.py
