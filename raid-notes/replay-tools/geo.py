import re,struct,sys,math
for fn in sys.argv[1:]:
    d=open(fn,'rb').read()
    i=d.find(b'VER '); ver,qpf=struct.unpack_from('<iQ',d,i+4)
    q0=None;t=0;last=None;pos={};trace={};events=[]
    for m in re.finditer(rb'FRAM|MOVE|CST!|STA\+|STA-',d):
        p=m.start()+4; g=m.group()
        if g==b'FRAM':
            try:_,_,_,qpc,idx=struct.unpack_from('<dQQQI',d,p)
            except: continue
            if last is not None and idx!=last+1: continue
            last=idx;q0=q0 or qpc;t=(qpc-q0)/qpf;continue
        try: a,=struct.unpack_from('<Q',d,p)
        except: continue
        if g==b'MOVE':
            _,x,y,z,r=struct.unpack_from('<Q4f',d,p); pos[a]=(x,z)
            if a>>28==1: trace.setdefault(a,[]).append((t,x,z))
            continue
        if g==b'CST!':
            act,tgt=struct.unpack_from('<IQ',d,p+8)
            if act&0xffffff==0x4113 and act>>24==1:
                events.append((t,pos.get(a)))
    pl=max(trace,key=lambda k:len(trace[k])) if trace else None
    for t,bp in events:
        tr=trace[pl]
        before=[q for q in tr if q[0]<=t]; after=[q for q in tr if t<q[0]<=t+3]
        if not before: continue
        b=before[-1]; e=after[-1] if after else b
        dist=math.hypot(e[1]-b[1],e[2]-b[2])
        print(f"{fn.split('_U_')[-1][:19]} t={t:7.1f} boss={bp} before=({b[1]:.1f},{b[2]:.1f}) after=({e[1]:.1f},{e[2]:.1f}) moved={dist:.1f} distFromBoss={math.hypot(b[1]-bp[0],b[2]-bp[1]):.1f}")
