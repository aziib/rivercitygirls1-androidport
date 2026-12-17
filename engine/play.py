"""Plays the app on the test emulator by touching the on-screen buttons. play.py "A@3 Down@5 Right@9+2" : button @ second [+ hold seconds], s<second> takes a picture."""
import subprocess,sys,time
A=[r'C:\android-sdk\platform-tools\adb.exe','-s','emulator-5580']
P=dict(A=(1775,755),B=(1627,902),X=(1627,610),Y=(1482,755),Start=(1046,992),L=(130,366),R=(1790,366),ZL=(130,205),ZR=(1790,205)); D=dict(Left=(-150,0),Right=(150,0),Up=(0,-150),Down=(0,150))
t0=time.time(); ps=[]
for w in sys.argv[1].split():
    if w[0]=='s': w='s@'+w[1:]
    b,_,at=w.partition('@'); at,_,hold=at.partition('+'); at=float(at); hold=int(float(hold or .2)*1000); d=t0+at-time.time()
    if d>0: time.sleep(d)
    if b=='s': open(rf'C:\Claude\rcg1-android\build\emu{int(at)}.png','wb').write(subprocess.run(A+['exec-out','screencap','-p'],capture_output=True).stdout); continue
    if b in D: x,y=280,777; a=(x,y,x+D[b][0],y+D[b][1]); cmd=f'input motionevent DOWN {a[0]} {a[1]}; input motionevent MOVE {a[2]} {a[3]}; sleep {hold/1000}; input motionevent UP {a[2]} {a[3]}'
    else: x,y=P[b]; cmd=f'input swipe {x} {y} {x} {y} {hold}'
    ps.append(subprocess.Popen(A+['shell',cmd]))
for p in ps: p.wait()
