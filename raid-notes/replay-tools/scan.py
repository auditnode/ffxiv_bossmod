import struct, sys, re
data = open(sys.argv[1],'rb').read()
want = set(int(x,16) for x in sys.argv[2].split(',')) if len(sys.argv)>2 and sys.argv[2] else None
# version header
i = data.find(b'VER ')
ver, qpf = struct.unpack_from('<iQ', data, i+4)
evs = []
for m in re.finditer(rb'FRAM|CST!|CST\+|ATG\+|ATG-|ICON|CLAR|DIE\+', data):
    p = m.start(); tag = m.group().decode(); q = p+4
    try:
        if tag=='FRAM':
            _,g1,g2,qpc,idx = struct.unpack_from('<dQQQI', data, q)
            evs.append((tag,qpc,idx))
        elif tag=='CST!':
            actor, action, target = struct.unpack_from('<QIQ', data, q)
            evs.append((tag,actor,action))
        elif tag=='CST+':
            actor, action, target = struct.unpack_from('<QIQ', data, q)
            x,y,z,el,tot = struct.unpack_from('<5f', data, q+20)
            evs.append((tag,actor,action,tot,x,z))
        elif tag in ('ATG+','ATG-','DIE+'):
            evs.append((tag,struct.unpack_from('<Q',data,q)[0]))
        elif tag=='ICON':
            a,ic = struct.unpack_from('<QI',data,q); evs.append((tag,a,ic))
        elif tag=='CLAR':
            action, = struct.unpack_from('<I',data,q); evs.append((tag,action))
    except struct.error: pass
q0=None; t=0; lastidx=None; out=[]
for e in evs:
    if e[0]=='FRAM':
        if lastidx is not None and e[2]!=lastidx+1: continue  # false positive guard
        lastidx=e[2]
        if q0 is None: q0=e[1]
        t=(e[1]-q0)/qpf; continue
    out.append((t,e))
for t,e in out:
    if e[0] in ('CST!','CST+','CLAR'):
        act=e[2] if e[0]!='CLAR' else e[1]
        typ, aid = act>>24, act&0xFFFFFF
        if typ!=1: continue
        if want is not None and aid not in want: continue
        print(f"{t:8.1f} {e[0]} {e[1]:X} {aid:X}" + (f" cast={e[3]:.1f} pos=({e[4]:.1f},{e[5]:.1f})" if e[0]=='CST+' else '') if e[0]!='CLAR' else f"{t:8.1f} CLAR {aid:X}")
    else:
        print(f"{t:8.1f} {e[0]} " + ' '.join(f"{x:X}" for x in e[1:]))
