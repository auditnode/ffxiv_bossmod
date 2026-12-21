import sys,subprocess
lines = subprocess.run(['python3','-I',sys.argv[2],sys.argv[1],''],capture_output=True,text=True).stdout.splitlines()
pull=None; last={}
for l in lines:
    p=l.split(); t=float(p[0]); tag=p[1]
    if tag=='CST!' and p[3]=='4116' and pull is None: pull=t-16.0
    if tag=='CLAR': continue
    if tag in('CST!','CST+'):
        actor,aid=p[2],p[3]
        if actor.startswith('10'):
            if aid not in('4058','E37'): continue
        else:
            if aid in('413D','413C','413E','41B5','427D','4687'): continue
        key=(tag,aid)
        if key in last and t-last[key]<2.5: continue
        last[key]=t
    print(f"{t-(pull or 0):7.1f} {' '.join(p[1:])}")
