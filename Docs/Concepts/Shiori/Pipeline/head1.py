import sys;sys.path.insert(0,'__WORK__')
from base import *;import numpy as np
from collections import defaultdict
V,F,UV,isl,cid=load()
# right half skin of the head (x<=0): face+jaw side(23), neck(99), ear front(103), ear back(105)
q=[i for i in range(len(F)) if isl[i] in (104,)]
def half(q):
    out=[]
    for i in q:
        x=V[list(F[i])][:,0]
        if x.mean()<=3e-4 and x.max()<5e-3: out.append(i)
    return out
q=half(q)
# faces crossing the centre
for i in q:
    P=V[list(F[i])]
    if P[:,0].max()>3e-4: print('cross',i,isl[i],P.round(4).tolist())
print(len(q))
import matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
from matplotlib.collections import PolyCollection
hV=V.copy();hV[np.abs(hV[:,0])<4.5e-4,0]=0
hF=[F[i] for i in q];hI=isl[q]
v2,f2,u=compact(hV,hF)
n=len(v2);mV=np.vstack([v2,v2*[-1,1,1]]);mF=f2+[tuple(x+n for x in f[::-1]) for f in f2];mU=[np.zeros((len(f),2)) for f in mF]
wF,_,k=weld(mV,mF,mU,1e-5)
print('welded',len(mF),len(wF))
N=vnormals(mV,wF);FN=fnormals(mV,wF);FN/=np.linalg.norm(FN,axis=1,keepdims=True)
C=np.array([mV[list(f)].mean(0) for f in wF]);I=np.r_[hI,hI][k]
front=((C[:,1]<-.0577)&(FN[:,1]<-.12)&(C[:,2]>.8187))|(C[:,2]>.899)|((C[:,1]<-.084)&(C[:,2]<.846)&(C[:,2]>.8187))|((C[:,1]<-.0790)&(C[:,2]>.8182)&(FN[:,1]<-.5))
ec=defaultdict(list)
for i,f in enumerate(wF):
    for a,b in zip(f,f[1:]+f[:1]): ec[(min(a,b),max(a,b))].append(i)
op=[e for e,l in ec.items() if len(l)==1];nm=[e for e,l in ec.items() if len(l)>2]
for i in range(len(wF)):
    if C[i,0]<1e-3 and C[i,2]<.85 and C[i,1]<-.05 and not(front[i]) : print(i,C[i].round(4),FN[i].round(2))
print('open',len(op),'nonman',len(nm))
fig,ax=plt.subplots(1,3,figsize=(33,13))
for k2,(a,b) in enumerate(((0,2),(1,2),(0,1))):
    for i in range(len(wF)):
        if C[i,0]>0.001: continue
        if (k2==0 and FN[i,1]>.3) or (k2==1 and FN[i,0]>.3) or (k2==2 and FN[i,2]>0): continue
        ax[k2].add_collection(PolyCollection([mV[list(wF[i])][:,[a,b]]],facecolor=(1,.7,.7,.5) if front[i] else (.7,.8,1,.5),edgecolor='k',lw=.5))
    for e in op:
        P=mV[list(e)]
        if P[:,0].mean()<.001: ax[k2].plot(P[:,a],P[:,b],'g',lw=2)
    ax[k2].autoscale();ax[k2].set_aspect('equal')
plt.tight_layout();plt.savefig('out/half2.png',dpi=70)
pickle.dump(dict(V=mV,F=wF,I=I,front=front),open('head1.pkl','wb'))
