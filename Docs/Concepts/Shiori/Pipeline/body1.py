import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle,bmesh
from collections import defaultdict
from scipy.spatial import cKDTree
from mathutils import Vector
from mathutils.bvhtree import BVHTree
V,F,UV,isl,cid=load()
from ids import HAIR,AHOGE
HAIR=HAIR+AHOGE
DROPC=[3,14,5,19,6,7,8,9,10,17,18,20,21,24]                 # buckles, headset, cable, old eyes and mouth: rebuilt as clean geometry or gone
HEAD=[104,135]+[i for i in (9,10,11,12,13,14,15,16,18,19,20,21,22,23,26,27,28,29,46,47,48,49,50,51,52,54,58,59,60,61,98,99,100,101,129,130,131,132,133)]
DROP=[i for i in range(isl.max()+1) if np.isin(cid[isl==i],DROPC).any()]
g=np.zeros(len(F),int);g[np.isin(isl,HAIR)]=1;g[np.isin(isl,HEAD)|np.isin(isl,DROP)]=2
def sharp_subdiv(V,F,UV,skip,ang=48,area_w=True):
    """PN subdivision, creases above `ang` stay straight; faces in skip are kept (T-junction free because they are separate shells)"""
    FN=fnormals(V,F);N=vnormals(V,F,FN);U=FN/np.maximum(np.linalg.norm(FN,axis=1,keepdims=True),1e-15)
    ed=defaultdict(list)
    for i,f in enumerate(F):
        for a,b in zip(f,f[1:]+f[:1]): ed[(min(a,b),max(a,b))].append(i)
    cs=np.cos(np.radians(ang));sh={e for e,l in ed.items() if len(l)!=2 or U[l[0]]@U[l[1]]<cs or skip[l[0]]!=skip[l[1]]}
    # open hems (cuffs, skirt, strand tips) are curves too: 4-point rule along the edge, real corners stay
    nx=defaultdict(list)
    for (a,b_),l in ed.items():
        if len(l)==1 and not skip[l[0]]: nx[a].append(b_);nx[b_].append(a)
    VV=V;hem={}
    for (a,b_),l in ed.items():
        if len(l)!=1 or skip[l[0]] or len(nx[a])!=2 or len(nx[b_])!=2: continue
        p=[w for w in nx[a] if w!=b_][0];q=[w for w in nx[b_] if w!=a][0];e0,e1,e2=VV[a]-VV[p],VV[b_]-VV[a],VV[q]-VV[b_]
        ca=e0@e1/np.linalg.norm(e0)/np.linalg.norm(e1);cb=e1@e2/np.linalg.norm(e1)/np.linalg.norm(e2);L_=np.linalg.norm(e1)
        E0=e0/np.linalg.norm(e0)*L_ if ca>.62 else e1;E2=e2/np.linalg.norm(e2)*L_ if cb>.62 else e1;m=(VV[a]+VV[b_])/2+(E0-E2)/16
        hem[(a,b_)]=m
    V=[v for v in V];E={};nF=[];nU=[];src=[]
    def mid(a,b):
        k=(min(a,b),max(a,b))
        if k not in E:
            pa,pb=V[a],V[b];d=pb-pa
            if k in hem: m=hem[k]
            elif k in sh: m=(pa+pb)/2
            else:
                na,nb=N[a],N[b]
                b1=(2*pa+pb-(d@na)*na)/3;b2=(2*pb+pa+(d@nb)*nb)/3;m=(pa+3*b1+3*b2+pb)/8
                o=m-(pa+pb)/2;L=np.linalg.norm(o);lim=.13*np.linalg.norm(d)
                if L>lim: m=(pa+pb)/2+o*lim/L
            E[k]=len(V);V.append(m)
        return E[k]
    for i,(f,u) in enumerate(zip(F,UV)):
        n=len(f)
        if skip[i]: nF.append(tuple(f));nU.append(u);src.append(i);continue
        m=[mid(f[j],f[(j+1)%n]) for j in range(n)];um=[(u[j]+u[(j+1)%n])/2 for j in range(n)]
        if n==4:
            c=len(V);V.append(sum(V[x] for x in m)/2-sum(V[x] for x in f)/4);uc=u.mean(0)
            for j in range(4): nF.append((f[j],m[j],c,m[j-1]));nU.append(np.array([u[j],um[j],uc,um[j-1]]));src.append(i)
        else:
            for j in range(3): nF.append((f[j],m[j],m[j-1]));nU.append(np.array([u[j],um[j],um[j-1]]));src.append(i)
            nF.append(tuple(m));nU.append(np.array(um));src.append(i)
    return np.array(V),nF,nU,np.array(src),sh
def clean(V,F,UV,ids):
    """drop duplicate and flipped twin faces, unused verts"""
    seen=set();k=[]
    for i,f in enumerate(F):
        q=tuple(sorted(f))
        if q in seen: continue
        seen.add(q);k.append(i)
    F=[F[i] for i in k];UV=[UV[i] for i in k];ids=ids[k]
    V,F,u=compact(V,F);return V,F,UV,ids
def topo(F):
    e=defaultdict(int)
    for f in F:
        for a,b in zip(f,f[1:]+f[:1]): e[(min(a,b),max(a,b))]+=1
    return sum(v==1 for v in e.values()),sum(v>2 for v in e.values())
out={}
for name,k in(('body',0),('hair',1)):
    q=np.where(g==k)[0];v,f,u,ii=clean(V,[F[i] for i in q],[UV[i] for i in q],isl[q]);cc=cid[q][:len(ii)] if len(q)==len(ii) else np.array([cid[isl==x][0] for x in ii])
    # unify winding + find flipped shells
    print(name,'faces',len(f),'open/nonman',topo(f))
    skip=np.isin(cc,[0,15])|np.isin(ii,[109,142,8,141,7,17,57,62,92,96,107,134,30,145])|((np.isin(cc,[2,13]))&(np.array([v[list(x)][:,2].mean() for x in f])>.19))         # hands, the fringe, the hair lining and the hidden part of the legs
    nv,nf,nu,src,sh=sharp_subdiv(v,f,u,skip)
    out[name]=dict(V=nv,F=nf,UV=nu,isl=ii[src],cid=cc[src])
    print('  ->',len(nv),len(nf),'tris',sum(len(x)-2 for x in nf),topo(nf))
# hair rim goes under the skin
H=pickle.load(open('head4.pkl','rb'));sk=H['parts'][0]
bv=BVHTree.FromPolygons([tuple(x) for x in sk[1]],sk[2])
h=out['hair'];e=defaultdict(int)
for f in h['F']:
    for a,b in zip(f,f[1:]+f[:1]): e[(min(a,b),max(a,b))]+=1
rim=sorted({v for k,c in e.items() if c==1 for v in k});ds=[]
# where the skin itself ended (temples) the hair rim stays put, the skin has a skirt there
_hh=pickle.load(open('head2.pkl','rb'));_sv=_hh['SV'];_ee=defaultdict(int)
for f in _hh['SF']:
    for a,b in zip(f,f[1:]+f[:1]): _ee[(min(a,b),max(a,b))]+=1
_bt=cKDTree(np.array([_sv[v] for k,c in _ee.items() if c==1 for v in k]))
for v in rim:
    p,n,i,dd=bv.find_nearest(Vector(h['V'][v]))
    ds.append(dd)
    if dd<.006 and h['V'][v][1]<-.052 and _bt.query(h['V'][v])[0]>.0025: h['V'][v]=np.array(p)-np.array(n)*.0013
print('hair rim',len(rim),'far from skin',sum(x>=.006 for x in ds),np.round(sorted(ds)[-12:],4))
pickle.dump(out,open('body1.pkl','wb'))
