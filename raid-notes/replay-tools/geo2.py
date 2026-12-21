import re,struct,sys,math
for fn in sys.argv[1:]:
    d=open(fn,'rb').read()
    i=d.find(b'VER '); ver,qpf=struct.unpack_from('<iQ',d,i+4)
    q0=None;t=0;last=None;pos={};trace=[];events=[];cast={}
    for m in re.finditer(rb'FRAM|MOVE|CST!|CST\+',d):
        p=m.start()+4; g=m.group()
        if g==b'FRAM':
            try:_,_,_,qpc,idx=struct.unpack_from('<dQQQI',d,p)
            except: continue
            if last is not None and idx!=last+1: continue
            last=idx;q0=q0 or qpc;t=(qpc-q0)/qpf;continue
        try: a,=struct.unpack_from('<Q',d,p)
        except: continue
        if g==b'MOVE':
            _,x,y,z,r=struct.unpack_from('<Q4f',d,p); pos[a]=(x,z,r)
            if a>>28==1: trace.append((t,x,z))
            continue
        act,=struct.unpack_from('<I',d,p+8)
        if act&0xffffff!=0x4113 or act>>24!=1: continue
        if g==b'CST+':
            x,y,z=struct.unpack_from('<3f',d,p+20); rot,=struct.unpack_from('<f',d,p+41)
            cast[a]=((x,z),rot,pos.get(a)); continue
        events.append((t,pos.get(a),cast.get(a)))
    for t,bp,c in events:
        before=[q for q in trace if q[0]<=t]; after=[q for q in trace if t<q[0]<=t+2.5]
        if not before or not after: continue
        b=before[-1]; e=after[-1]
        dx,dz=e[1]-b[1],e[2]-b[2]; L=math.hypot(dx,dz)
        if L<8: continue
        ox,oz=bp[0],bp[1]
        ax,az=b[1]-ox,b[2]-oz
        ang_away=math.degrees(math.atan2(dx,dz)-math.atan2(ax,az))%360
        cx,cz=100-b[1],100-b[2]
        ang_ctr=math.degrees(math.atan2(dx,dz)-math.atan2(cx,cz))%360
        fac=math.degrees(bp[2])
        print(f"L={L:5.1f} dir={math.degrees(math.atan2(dx,dz)):7.1f} awayFromBoss={math.degrees(math.atan2(ax,az)):7.1f} toCenter={math.degrees(math.atan2(cx,cz)):7.1f} bossFacing={fac:7.1f} castLoc={c[0] if c else None} castRot={math.degrees(c[1]) if c else 0:.0f} bossAtStart={tuple(round(v,1) for v in c[2][:2]) if c and c[2] else None}")
