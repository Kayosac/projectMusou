"""how far fringe and ahoge leave the concept shape: angle of every bone against the head, degrees"""
import pickle,sys,numpy as np
from motion import *
from motion import CHN,J,PAR
def ang(A): return np.degrees(np.arccos(np.clip((np.trace(A)-1)/2,-1,1)))
for n in sys.argv[1:] or ['Idle','Talk','Walk','Greet','Twirl','Worry','Point']:
    W,_=pickle.load(open(f'clip_{n}.pkl','rb'));r={}
    for c,k in CHN:
        if c.startswith(('Hair_Back','Skirt','Sleeve')): continue
        j=f'{c}_{k}';a=[ang(w['Head'][0].T@w[j][0]) for w in W];g='ahoge' if 'Ahoge' in c else 'fringe';r.setdefault(g,[]).append(a)
    print(n,len(W),{g:f'mean {np.mean(a):.1f} max {np.max(a):.1f} jump {np.abs(np.diff(np.array(a),axis=1)).max():.1f}' for g,a in r.items()})
print([(c,k) for c,k in CHN if not c.startswith(('Hair_Back','Skirt','Sleeve'))])
