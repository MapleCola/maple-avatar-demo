"""Run offline, via the actual packaged arm64 simulation engine. See BUILD.md."""
import ctypes as C, time, json, statistics as st
from pathlib import Path
from collections import Counter
import sys
res=Path(sys.argv[1]).resolve()/'Contents'/'Resources'
rt=res/'Runtime'; core=(Path(sys.argv[2]).resolve() if len(sys.argv)>2 and not sys.argv[2].startswith("--") else res/'Core')/'PetCore'
fx=C.CDLL(str(rt/'host/fxr/8.0.34/libhostfxr.dylib'))
v=C.c_void_p;i=C.c_int;p=C.c_char_p;d=C.c_double
class Args(C.Structure):
 _fields_=[('size',C.c_size_t),('host_path',p),('dotnet_root',p)]
host=Args(C.sizeof(Args),bytes(res.parent/'MacOS'/'MapleAvatar'),bytes(rt))
ctx=v();load=v();call=v()
assert fx.hostfxr_initialize_for_runtime_config(bytes(core.with_suffix('.runtimeconfig.json')),C.byref(host),C.byref(ctx))>=0
assert fx.hostfxr_get_runtime_delegate(ctx,5,C.byref(load))==0
fx.hostfxr_close(ctx)
assert C.CFUNCTYPE(i,p,p,p,v,v,C.POINTER(v))(load.value)(bytes(core.with_suffix('.dll')),b'Avatar.Mac, PetCore',b'Dispatch',v(-1),None,C.byref(call))==0
api=C.CFUNCTYPE(i,i,C.POINTER(d),i,v,i)(call.value)
def send(op,nums):
 r=api(op,(d*len(nums))(*nums),len(nums),None,0)
 assert r>0,(r,op)
def snap():
 buf=C.create_string_buffer(65536)
 n=api(5,None,0,buf,len(buf));assert n>0
 return json.loads(buf.raw[:n])
def check_settings():
 from tempfile import TemporaryDirectory
 from itertools import product
 def verify(w,j,l):
  state=snap()
  assert state['saved'] and len(state['people'])==2
  assert [(p['walk'],p['jump'],p['life']) for p in state['people']]==[(w,j,l),(4-w,4-j,4-l)]
 with TemporaryDirectory(prefix='pet-options-') as folder:
  path=bytes(Path(folder)/'options.json')
  def reopen():
   assert api(1,(d*1)(2),1,path,len(path))>0
  reopen()
  try:
   def both(fps):
    assert [p['fps'] for p in snap()['people']]==[fps,fps]
   both(8)
   for fps in (4,6,8,10,12):
    send(23,[fps]);both(fps)
    send(13,[1]);send(6,[1,1,125,100,19,1,4,4,1,2,0,3]);both(fps)
    send(11,[-1]);assert snap()['people'][0]['fps']==fps
    send(11,[-2]);both(fps)
    send(15,[]);reopen();both(fps)
   assert api(23,(d*1)(7),1,None,0)<0
   both(12)
   send(15,[])
   saved=json.loads(Path(path.decode()).read_text())
   for entry in saved['Options'].values(): entry['FramesPerSecond']=19
   for wrong in (None,0,20,6.4,'five',{},[]):
    saved['MotionFps']=wrong
    Path(path.decode()).write_text(json.dumps(saved))
    reopen();both(8)
    assert snap()['people'][1]['speed']==125 and snap()['saved']
    send(15,[])
   del saved['MotionFps']
   Path(path.decode()).write_text(json.dumps(saved))
   reopen();both(8)
   assert snap()['people'][1]['life']==3
   send(23,[6])
   print('PASS shared tempo: 5 rates, solo/pair, older or damaged preferences and restart')
   for w,j,l in product(range(5),repeat=3):
    send(6,[0,0,100,100,10,1,w,j,0,1,0,l])
    send(6,[1,1,100,100,10,1,4-w,4-j,0,1,0,4-l])
    verify(w,j,l)
    send(15,[]);reopen();verify(w,j,l)
    send(6,[0,0,100,100,10,1,w,j,0,1,0]) # older calls preserve lifestyle
    verify(w,j,l);both(6)
  finally:send(15,[])
 print('PASS 125 settings on two samples, including save, reopen and the older call')
if '--settings' in sys.argv:
 check_settings()
 sys.exit()
def area(windows,inspector=0):
 send(2,[0,inspector,1,len(windows),0,0,0,0,0,39,1800,1056,0,0,1800,1169]+[n for a in windows for n in a])
lake=[(19,0,432,691,936,386)]
panel=[(14,0,533,254,734,570)]
pair=[(17,0,148,590,712,460),(19,0,1000,338,680,625)]
def init(n=2):
 send(1,[n]);area([])
 frame=(d*64)()
 for k in range(180):
  frame[0]=1000
  assert api(3,frame,64,None,0)>0
  if frame[56]==0 and frame[0]>0 and (n==1 or frame[24]>0):break
  time.sleep(.002)
 assert frame[0]>0 and (n==1 or frame[24]>0) and frame[57]==0
 return frame,snap()
def run(scene,seconds=240,n=2,adjust=None):
 f,s=init(n)
 assert all(x['walk']==4 and x['jump']==4 and x.get('life',4)==4 and x['loaded']>=14 for x in s['people']),s
 changes=[[],[]]; seats=[[],[]]; moves=[[],[]]; meets=[]
 windows={'changing':lake,'video':panel,'open':lake,'empty':[],'pair':pair}[scene]
 area(windows,14)
 prior=[(-1,-1,-1),(-1,-1,-1)]
 was=[0,0];t0=[0.,0.];counts=Counter();priorvis=[-1,-1]
 if adjust is not None:
  for idx,trait in enumerate(adjust[:2]):send(6,[idx,trait,100,100,10,1,4,4,adjust[2],1,6,4])
 for k in range(1,seconds*40+1):
  if scene=='video' and k==201:area(lake,14)
  if scene=='changing' and k%800==0:area([lake,pair,[],panel][k//800%4])
  t=k/40;f[0]=1000+t
  r=api(3,f,64,None,0)
  assert r>0 and f[57]==0
  if f[54]>len(meets):meets.append([t,f[53],f[55]])
  for idx in range(n):
   b=idx*24
   if not f[b]:continue
   a=int(f[b+20]);m=int(f[b+18]);ground=int(f[b+21]);seat=int(f[b+16])
   # Confirm a rendered gesture or hop, not only the decision.
   visible=8 if a==8 and m==7 else a if f[b+19] and a in (6,7) else -1
   if visible>=0 and priorvis[idx]!=visible:counts[visible]+=1
   priorvis[idx]=visible
   last=prior[idx]
   if (a,m,ground)!=last:
    if a>=0 and last[0]!=a:changes[idx].append((t,a,ground))
    if m in (3,8) and m!=last[1]:moves[idx].append([t,m,ground,int(f[b+10]),int(f[b+1])])
    prior[idx]=(a,m,ground)
   if m==8 and f[b+10]:moves[idx][-1][3]=int(f[b+10])
   if seat!=was[idx]:
    if seat:t0[idx]=t
    else:seats[idx].append((t0[idx],t))
    was[idx]=seat
 for j in range(n):
  if was[j]:seats[j].append((t0[j],seconds))
 send(15,[])
 return (changes,seats,moves,meets,[int(f[k]) for k in (53,54,55)],counts)
def trans(seq):
 return [(a,b) for a,b in zip(seq,seq[1:])]

def stats(scene,seconds,trials):
 rows=[]
 for z in range(trials):
  rows.append(run(scene,seconds,2,[z%3,(z//3)%3,(z//9)%3]))
 out={'scene':scene,'seconds':seconds,'pairs':trials}
 routes=[];shows=[];onset=[];actions=Counter();lead=both=ov=0; altern=[]; rail=[]; pauses=[]; repeats=[]; typ=[];trips=[];first=[];complete=[];timing=[]
 loops={k:[0,0] for k in range(1,7)}
 early=0;vis=Counter();paired=0;series=[];streak=[];nearby=[]
 for c,ss,mm,g,stats,counts in rows:
  vis.update(counts)
  if all(mm):paired+=1
  if all(ss):
   early+=int(abs(ss[0][0][0]-ss[1][0][0])<=1)
   nearby.extend(abs(x[0]-y[0])<=1 for x in ss[0] for y in ss[1] if abs(x[0]-y[0])<=10)
  both+=int(all(s and s[0][0]<=6 for s in ss))
  ov+=int(all(ss) and max(s[0][0] for s in ss)<=6 and max(s[0][0] for s in ss)<min(s[0][1] for s in ss))
  if all(mm):lead+=int(mm[0][0][0]<mm[1][0][0])
  for seq,seats,moves in zip(c,ss,mm):
   if seats:onset.append(seats[0][0])
   if seq:first.append(seq[0][1])
   if moves:
    shows.append(len(moves))
    rs=''.join('J' if r[1]==3 else ['C','R','L'][r[3]] for r in moves)
    routes.append(rs)
    if len(rs)>=4:series.append(rs[:4])
    for j in range(len(rs)-7):streak.append(rs[j:j+4]==rs[j+4:j+8])
    asc=[a=='J' for a in rs]
    cl=[a for a in rs if a in 'RL']
    rail.extend(a!=b for a,b in trans(cl))
    altern.extend(a!=b for a,b in trans(asc))
    typ.extend(rs)
    if len(asc)>=4:trips.append(tuple(asc[:4]))
    timing.extend(b[0]-a[0] for a,b in trans(moves))
   arr=[a for t,a,g in seq]
   pauses.extend(arr)
   actions.update(arr)
   for j in range(len(arr)-7):repeats.append(arr[j:j+4]==arr[j+4:j+8])
   for length,count in loops.items():
    for j in range(len(arr)+1-2*length):
     count[0]+=int(arr[j:j+length]==arr[j+length:j+length*2])
     count[1]+=1
   complete.append(len(seats))
 out.update(both6=both,overlap6=ov,firsts=dict(Counter(first)),seated=len(onset),seatMed=st.median(onset) if onset else None,seatMax=max(onset,default=None),sitN=sum(complete),mintLeads=lead,ascensions=dict(Counter(typ)),alt=[sum(altern),len(altern)],railAlt=[sum(rail),len(rail)],route4=len(set(trips)),pauses=dict(actions),repeat4=[sum(repeats),len(repeats)],firstRoute=routes[:2],greetings=[sum(r[4][i] for r in rows) for i in range(3)])
 out.update(loops=loops,firstWithin1s=early,seatP90=sorted(onset)[(len(onset)*9-1)//10] if onset else None,paired=paired,rendered=dict(vis),ascent4=dict(Counter(series)),ascentRepeat4=[sum(streak),len(streak)],seatPairsWithin1Of10=[sum(nearby),len(nearby)])
 print(json.dumps(out),flush=True)
if '--mirror' in sys.argv:
 original=pair
 eq=[(17,0,148,590,712,460),(19,0,940,590,712,460)]
 cases=[('pair',original),('mirrored',[(k,m,1800-x-w,y,w,h) for k,m,x,y,w,h in original]),('equal',eq),('reverse',original[::-1]),('equalReverse',eq[::-1])]
 if '--more' in sys.argv:cases=cases[3:]
 for label,windows in cases:
  pair=windows
  first=Counter()
  for trial in range(90):
   result=run('pair',45,2,[trial%3,(trial//3)%3,(trial//9)%3])
   a,b=result[2]
   first['none' if not a and not b else 'mint' if not b or (a and a[0][0]<b[0][0]) else 'purple' if not a or b[0][0]<a[0][0] else 'tie']+=1
  print(json.dumps(dict(scene=label,first=dict(first))),flush=True)
 sys.exit()
for case in ['video','open','empty','pair']:stats(case,240,36)
for case in ['open','changing']:stats(case,600,9)
