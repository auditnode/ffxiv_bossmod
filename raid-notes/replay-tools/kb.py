import struct, sys, re
data=open(sys.argv[1],'rb').read()
want=set(int(x,16) for x in sys.argv[2].split(','))
i=data.find(b'VER '); ver,qpf=struct.unpack_from('<iQ',data,i+4)
q0=None;t=0;last=None
for m in re.finditer(rb'FRAM|CST!',data):
    p=m.start()+4
    try:
        if m.group()==b'FRAM':
            _,_,_,qpc,idx=struct.unpack_from('<dQQQI',data,p)
            if last is not None and idx!=last+1: continue
            last=idx; q0=q0 or qpc; t=(qpc-q0)/qpf; continue
        actor,action,target=struct.unpack_from('<QIQ',data,p)
        aid=action&0xFFFFFF
        if action>>24!=1 or aid not in want: continue
        x,y,z=struct.unpack_from('<3f',data,p+28)
        rot,=struct.unpack_from('<f',data,p+48)
        n,=struct.unpack_from('<i',data,p+52)
        out=[]
        for k in range(min(n,8)):
            tid,=struct.unpack_from('<Q',data,p+56+k*72)
            effs=struct.unpack_from('<8Q',data,p+64+k*72)
            for e in effs:
                if e&0xFF: out.append(f"{tid:X}:t{e&0xFF}v{e>>48}p{(e>>8)&0xFF}")
        print(f"{t:7.1f} {actor:X} {aid:X} pos=({x:.1f},{z:.1f}) rot={rot:.2f} n={n} {' '.join(out)}")
    except struct.error: pass
