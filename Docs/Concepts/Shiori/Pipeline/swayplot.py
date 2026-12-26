import pickle,numpy as np
from motion import *
from motion import CHN
import matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
N='Idle Talk Walk Greet Twirl Worry Point'.split();fig,ax=plt.subplots(4,2,figsize=(18,14));ax=ax.ravel()
for a,n in zip(ax,N):
    W,_=pickle.load(open(f'clip_{n}.pkl','rb'))
    for c,k in CHN:
        if c.startswith(('Hair_Back','Skirt','Sleeve')): continue
        j=f'{c}_{k}';D=np.array([w['Head'][0].T@w[j][0] for w in W]);v=np.degrees(np.stack([D[:,2,1]-D[:,1,2],D[:,0,2]-D[:,2,0],D[:,1,0]-D[:,0,1]],1)/2)
        for q,ls in zip((0,1),('-',':')): a.plot(np.r_[v[:,q],v[:5,q]],ls,lw=1,label=c+' xy'[q+1])
        d=np.diff(np.r_[v,v[:2]],axis=0);j2=np.linalg.norm(np.diff(d,axis=0),axis=1);print(n,c,'step',round(np.linalg.norm(d,axis=1).max(),2),'kink',round(j2.max(),2),'at',int(j2.argmax()))
    a.set_title(n);a.legend(fontsize=6)
plt.tight_layout();plt.savefig('out/sway.png',dpi=55)
