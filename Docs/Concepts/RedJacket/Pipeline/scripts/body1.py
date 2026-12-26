import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle,bmesh
from collections import defaultdict
from scipy.spatial import cKDTree
from mathutils import Vector
from mathutils.bvhtree import BVHTree
V,F,UV,isl,cid=load()
HEAD=[23,48,49,17,97,98,138,139,99,168,102,51,103,105,50,153,56,61,154,19,142,52,18,96,175,20,21,22,104,58,59,60,62,63,64,155,143,147,176,156]
HAIR=[9,12,13,14,15,16,27,28,29,30,31,32,33,57,68,69,70,71,72,95,100,101,106,140,157,171,172,173,177,178,179,11]
DROP=[46,136,94,89,90]+[i for i in range(184) if (cid[isl==i]==15).any()]
g=np.zeros(len(F),int);g[np.isin(isl,HAIR)]=1;g[np.isin(isl,HEAD)|np.isin(isl,DROP)]=2
def sharp_subdiv(V,F,UV,skip,ang=48,area_w=True):
    """PN subdivision, creases above `ang` stay straight; faces in skip are kept (T-junction free because they are separate shells)"""
    FN=fnormals(V,F);N=vnormals(V,F,FN);U=FN/np.maximum(np.linalg.norm(FN,axis=1,keepdims=True),1e-15)
    ed=defaultdict(list)
    for i,f in enumerate(F):
        for a,b in zip(f,f[1:]+f[:1]): ed[(min(a,b),max(a,b))].append(i)
    cs=np.cos(np.radians(ang));sh={e for e,l in ed.items() if len(l)!=2 or U[l[0]]@U[l[1]]<cs}
    V=[v for v in V];E={};nF=[];nU=[];src=[]
    def mid(a,b):
        k=(min(a,b),max(a,b))
        if k not in E:
            pa,pb=V[a],V[b];d=pb-pa
            if k in sh: m=(pa+pb)/2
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
    skip=np.isin(cc,[3,19,10,1,6,21,23,27,12])          # hands and buckles are dense enough
    nv,nf,nu,src,sh=sharp_subdiv(v,f,u,skip)
    out[name]=dict(V=nv,F=nf,UV=nu,isl=ii[src],cid=cc[src])
    print('  ->',len(nv),len(nf),'tris',sum(len(x)-2 for x in nf),topo(nf))
# hair that lies on the skin follows the corrected jaw and ears
from warp import warp,_st
_sk0=np.array(sorted({v for i in range(len(F)) if isl[i] in(23,99,103,105,49,50,153) for v in F[i]}));_d=cKDTree(V[_sk0]).query(out['hair']['V'])[0]
_w=_st(.020,.0055,_d)[:,None];_hv=out['hair']['V'];_wp=warp(_hv);_wp[:,2]=_hv[:,2];out['hair']['V']=_hv+(_wp-_hv)*_w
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
    if dd<.006 and _bt.query(h['V'][v])[0]>.0025: h['V'][v]=np.array(p)-np.array(n)*.0013
print('hair rim',len(rim),'far from skin',sum(x>=.006 for x in ds),np.round(sorted(ds)[-12:],4))
pickle.dump(out,open('body1.pkl','wb'))
