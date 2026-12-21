import struct, sys, re
data=open(sys.argv[1],'rb').read()
want=set(int(x,16) for x in sys.argv[2].split(','))
i=data.find(b'VER '); ver,qpf=struct.unpack_from('<iQ',data,i+4)
q0=None;t=0;last=None
for m in re.finditer(rb'FRAM|CST\+',data):
    p=m.start()+4
    try:
        if m.group()==b'FRAM':
            _,_,_,qpc,idx=struct.unpack_from('<dQQQI',data,p)
            if last is not None and idx!=last+1: continue
            last=idx; q0=q0 or qpc; t=(qpc-q0)/qpf; continue
        actor,action,target=struct.unpack_from('<QIQ',data,p)
        aid=action&0xFFFFFF
        if action>>24!=1 or aid not in want: continue
        x,y,z,el,tot=struct.unpack_from('<5f',data,p+20)
        rot,=struct.unpack_from('<f',data,p+41)
        print(f"{t:7.1f} {actor:X} {aid:X} loc=({x:.1f},{z:.1f}) rot={rot:.2f} cast={tot:.1f}")
    except struct.error: pass
