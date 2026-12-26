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
 def defaults():
  state=snap()
  assert state['saved'] and all(t['high'] and [t[k] for k in ('walk','jump','life','climb')]==[3]*4 for t in state['people'])
 def stored(path,w,j,l,c):
  doc=json.loads(Path(path.decode()).read_text())
  assert len(doc['Options'])==2 and len(doc['Traits'])==2
  values=[1,2,3,0,5,4]
  for profile,data in doc['Options'].items():
   index=doc['Traits'][profile]
   assert index in [0,1] and doc['Speeds'][profile]==[100,115][index]
   baseline=(w,j,l,c)
   expected=[values[(5-x if index else x)] for x in baseline]
   assert [data[k] for k in ('Walking','Jumping','Lifestyle','Climbing')]==expected
   assert data['HighJump']==bool(index)
 def verify(w,j,l,c):
  state=snap()
  assert state['saved'] and len(state['people'])==2
  assert [p['high'] for p in state['people']]==[False,True]
  assert [(p['walk'],p['jump'],p['life'],p['climb']) for p in state['people']]==[(w,j,l,c),(5-w,5-j,5-l,5-c)]
 with TemporaryDirectory(prefix='pet-options-') as folder:
  path=bytes(Path(folder)/'options.json')
  def reopen():
   assert api(1,(d*1)(2),1,path,len(path))>0
  reopen()
  try:
   assert snap()['rememberNewKey'] and not snap()['busy']
   send(29,[0]);send(15,[]);reopen()
   assert not snap()['rememberNewKey'] and snap()['saved']
   send(29,[1]);send(15,[]);reopen()
   assert snap()['rememberNewKey'] and not snap()['busy']
   assert api(29,(d*1)(2),1,None,0)<0
   assert snap()['autoUpdate'] is False
   for enabled in (True,False):
    send(55,[int(enabled)]);send(15,[]);reopen()
    assert snap()['autoUpdate'] is enabled and snap()['saved'] and snap()['rememberNewKey']
   assert api(55,(d*1)(2),1,None,0)<0 and not snap()['autoUpdate']
   print('PASS startup update opt-in, persistence, opt-out and invalid input')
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
   saved['Badges']={k:7 for k in saved['Options']}
   Path(path.decode()).write_text(json.dumps(saved))
   reopen();both(8)
   defaults()
   assert all('badges' not in p for p in snap()['people'])
   send(23,[6])
   assert 'Badges' not in json.loads(Path(path.decode()).read_text())
   print('PASS obsolete overhead options dropped and legacy activity settings inactive')
   print('PASS shared tempo: 5 rates, solo/pair, older or damaged preferences and restart')
   send(6,[0,0,100,100,10,1,4,0,0,1,0]) # legacy combined switch
   assert snap()['people'][0]['climb']==snap()['people'][0]['jump']==0
   before=snap()['people'][1]
   send(6,[1,1,100,100,10,1,1,2,0,1])
   after=snap()['people'][1]
   assert after['jump']==after['climb']==2 and after['walk']==1
   assert after['life']==before['life'] and 'badges' not in after
   assert api(6,(d*9)(),9,None,0)<0
   for w,j,l,c in product(range(6),repeat=4):
    send(6,[0,0,100,100,10,0,w,j,0,1,0,l,c])
    send(6,[1,1,115,100,10,1,5-w,5-j,0,1,0,5-l,5-c])
    verify(w,j,l,c)
    send(15,[])
    stored(path,w,j,l,c)
    reopen();defaults()
    assert [p['speed'] for p in snap()['people']]==[100,100] # conflicting legacy values restore neutral global speed
    stored(path,w,j,l,c)
    both(6)
   data=json.loads(Path(path.decode()).read_text())
   old={k:data[k] for k in ('Traits','Options','Pairs','Ranges')}
   defaults()
   subjects=snap()['people'];h=[p['ticket'] for p in subjects]
   send(47,[0,75,150,h[0]])
   assert [(p['speed'],p['size']) for p in snap()['people']]==[(75,150)]*2
   send(47,[1,125,50,h[1]])
   assert [(p['speed'],p['size']) for p in snap()['people']]==[(125,50)]*2
   send(15,[]);reopen()
   defaults()
   assert [p['trait'] for p in snap()['people']]==[p['trait'] for p in subjects]
   assert [(p['speed'],p['size']) for p in snap()['people']]==[(125,50)]*2
   assert api(47,(d*4)(0,110,85,h[0]),4,None,0)==0
   after=json.loads(Path(path.decode()).read_text())
   assert all(after[k]==v for k,v in old.items()),'appearance modified hidden settings'
   print('PASS appearance-only restart, inactive legacy options and rejected stale session ticket')
  finally:send(15,[])
 print('PASS 1296 pairs saved and default walking restored on restart')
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
if '--pointer' in sys.argv:
 f=(d*76)()
 def tick(n=1):
  global now
  for _ in range(n):
   now+=.025;f[0]=now
   assert api(3,f,76,None,0)>0 and f[57]==0
 def mouse(op,pt,lane=0):
  return api(op,(d*4)(lane,*pt,now),4,None,0)
 def pt():
  return (f[1],f[2]-32*f[3])
 def conf(lane,trait,walk,jump=0,life=0,climb=0):
  send(6,[lane,trait,100,100,8,1,walk,jump,0,1,0,life,climb])
 init(2)
 now=1000.
 conf(0,0,0)
 conf(1,1,5)
 tick(80)
 p=pt()
 send(14,[0]);assert mouse(7,p)==0
 send(14,[1]);assert mouse(7,(p[0]+300,p[1]))==0
 assert mouse(7,p)>0;tick(4)
 mouse(30,p);tick(5);assert f[19]==0 and f[65]==0
 print('PASS pointer setting, outside click, cancellation')
 peer=f[25]
 for trait in (0,1,2,0,0,0):
  conf(0,trait,0)
  tick(2);p=pt()
  assert mouse(7,p)>0
  tick(4)
  mouse(9,(p[0]+2,p[1]))
  # The automatic gesture lasts longer than the expression. Check every
  # delivered frame, including repeated presses after the face has faded.
  trace=[]
  def record(count):
   for _ in range(count):
    tick()
    trace.append((f[19],f[65]))
  record(19)
  face=f[65]
  # Automatic taps may acknowledge a click with a glance or reuse a face.
  assert f[1]==p[0] and f[19] and face in (0,1,2,5) and f[43]==0,(f[19],face,f[43])
  for j in range(8):
   assert mouse(7,p)>0
   record(2)
   mouse(9,p)
   record(2)
  assert all(active for active,_ in trace),trace
  record(44)
  expressive=[k for k,(_,shown) in enumerate(trace) if shown]
  assert bool(expressive)==bool(face),trace
  if expressive:
   assert expressive==list(range(expressive[0],expressive[-1]+1)),trace
   assert all(trace[k]==(1,face) for k in expressive),trace
   assert .8<=len(expressive)*.025<=1.5,(len(expressive),trace)
  busy=[k for k,(active,_) in enumerate(trace) if active]
  assert busy==list(range(len(busy))) and 1.5<=len(busy)*.025<=2.2,trace
  assert not expressive or expressive[-1]<busy[-1],trace
  assert not f[19] and not f[65] and f[1]==p[0]
 assert f[25]!=peer
 print('PASS 6 tap reactions, 48 repeats ignored with all four levels off, other pet unaffected')
 p=pt()
 assert mouse(7,p)>0
 mouse(8,(p[0]-120,p[1]-53))
 tick(2)
 assert f[18]==6 and not f[19]
 mouse(9,(p[0]-150,p[1]-28));tick(50)
 assert not f[19] and f[18]==0 and abs(p[0]-150-f[1])<2
 print('PASS drag threshold and final drop, no tap')
 send(15,[])
 for mode in (3,8):
  init(1);now=1000.
  area([(90,0,300,700 if mode==3 else 300,1200,372 if mode==3 else 145)])
  conf(0,2,5,5 if mode==3 else 0,0,5 if mode==8 else 0)
  for _ in range(5000):
   tick()
   if f[18]==mode and (mode!=8 or f[64] in (8,9)):
    p=pt()
    if mouse(7,p)>0:
     mouse(9,p);break
  else:raise AssertionError('never tapped in flight '+str(mode))
  for _ in range(250):
   tick()
   if f[19]:break
  assert f[19] and f[18]==0 and not f[10] and not f[22],(f[19],f[65],f[18])
  tick(18)
  assert f[19] and f[65] in (0,1,2,5) and f[18]==0 and not f[10] and not f[22],(f[19],f[65],f[18])
  print('PASS tap from',mode,'landed and reacted at',f[1],f[2])
  send(15,[])

 # Enter B's summary with A's gallery running. Work in the packaged runtime,
 # outside the QA variant, to prove no demo-completion command is present.
 init(2);now=1000.
 for lane in (0,1):conf(lane,lane,0)
 tick(8)
 send(12,[1])
 for k in range(400):
  tick()
  if not f[56]:break
  time.sleep(.003)
 s=snap()
 a,b=s["people"]
 assert a["current"] and a["loaded"]==113 and b["loaded"]<113 and f[48]
 def req(op,*xs):
  return api(op,(d*len(xs))(*xs),len(xs),None,0)
 ticket=b["ticket"]
 x,y=f[25],f[26]-32*f[27]
 assert req(31,1,x,y,now,a["ticket"])==0
 assert req(31,1,x+300,y,now,ticket)==0
 send(14,[0])
 assert req(31,1,x,y,now,ticket)==0
 send(14,[1])
 assert req(31,1,x,y,now,ticket)>0
 tick(6)
 m=snap()["people"][1]
 assert m["menu"] and not m["current"] and len(m["rows"])==5
 assert not m["refreshing"] and m["rows"][1]["tone"]=="pending"
 assert req(33,1,a["ticket"])==0
 assert req(33,1,ticket)>0
 tick(80)
 s=snap()
 b=s["people"][1]
 assert not b["menu"] and b["current"] and b["rows"]==m["rows"]
 assert not f[48] and b["loaded"]==m["loaded"]<113 and len(s["portrait"])==5
 assert req(33,1,ticket)==0 and req(34,1,ticket)==-1
 assert req(19,1,a["ticket"])==0
 assert not snap()["people"][1]["complete"]
 print("PASS active gallery handoff, B uses only cached frames",b["loaded"],"of 113, QA completion absent")
 send(11,[-1]);tick(8)
 assert req(32,1,ticket,1)==0
 send(11,[-2]);tick(12)
 assert ticket!=snap()["people"][1]["ticket"] and req(33,1,ticket)==0
 print("PASS retired ticket cannot affect a replacement")
 send(15,[])
 sys.exit()
def run(scene,seconds=240,n=2,adjust=None):
 f,s=init(n)
 assert all(x['walk']==x['jump']==x['life']==x['climb']==3 and x['loaded']>=14 for x in s['people']),s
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
