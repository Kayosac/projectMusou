import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from scipy.interpolate import RBFInterpolator
from scipy.spatial import cKDTree
from mathutils import Vector
from mathutils.bvhtree import BVHTree
d=pickle.load(open('head2.pkl','rb'))
A,FA,tag0,EC,ER,NU,NL,NM,MW,MZ,S=[d[k] for k in('A','FA','tag','EC','ERad','NU','NL','NM','MW','MZ','S')]
eye=d['eye'];NE=len(eye)
rbf=RBFInterpolator(d['D2'][:,[0,2]]*S,d['D2'][:,1]*S,kernel='thin_plate_spline',smoothing=d['sm']*S*20)
f=lambda x,z: rbf(np.c_[np.abs(np.atleast_1d(x)),np.atleast_1d(z)]*S)/S
def ball_y(x,z,off=0.):
    r=ER+off;q=r*r-(np.abs(x)-EC[0])**2-(z-EC[2])**2
    return EC[1]-np.sqrt(np.maximum(q,1e-9))
def mline(x): u=np.abs(x)/MW;return MZ-.0003*u**2
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
# ------------------------------------------------ skin
n=len(A);SV=d['SV'].copy()
V=np.vstack([A,A*[-1,1,1],SV]);F=list(FA)+[tuple(v+n for v in q[::-1]) for q in FA]+[tuple(v+2*n for v in q) for q in d['SF']]
Fz=[23]*(2*len(FA))+list(d['SI'])
V[np.abs(V[:,0])<1e-6,0]=0
tag=list(tag0)+list(tag0)+[('side',)]*len(SV)
keep=np.zeros(len(V),bool)
for i,t in enumerate(tag0):
    if t[0]=='bord' or abs(A[i][0])<1e-6: keep[i]=keep[i+n]=True
keep[2*n:]=True
ix=np.where(keep)[0];T=cKDTree(V[ix]);r=np.arange(len(V))
lab=[(t[0],t[1],t[2]) if t[0]=='mouth' else 0 for t in tag]
for a,b in sorted(T.query_pairs(2e-6)):
    a,b=ix[a],ix[b]
    if lab[a]!=lab[b] and (lab[a] or lab[b]): continue
    r[max(a,b)]=min(r[a],r[b])
for i in range(len(r)):
    while r[r[i]]!=r[i]: r[i]=r[r[i]]
G=[];Gz=[]
for q,z in zip(F,Fz):
    q=[int(r[v]) for v in q];q=tuple(v for j,v in enumerate(q) if v!=q[j-1])
    if len(set(q))>=3 and len(set(q))==len(q): G.append(q);Gz.append(z)
V,G,used=compact(V,G);tag=[tag[u] for u in used]
# ears: the generator left only the lobes that peek out from under the ear cups; keep them as skin
_ov,_of,_,_is,_=load();_ef=[_of[i] for i in range(len(_of)) if _is[i] in(28,29,60,61)];_ev,_eg,_=compact(_ov,_ef)
_b0=len(V);V=np.vstack([V,_ev]);G=G+[tuple(int(v)+_b0 for v in q) for q in _eg];Gz=Gz+[103]*len(_eg);tag=tag+[('side',)]*len(_ev);_NE0=_b0
# skirt: the open temple border continues a little under the hair
from collections import defaultdict as _dd
_e=_dd(list)
for i,q in enumerate(G):
    for a,b in zip(q,q[1:]+q[:1]): _e[(min(a,b),max(a,b))].append((i,a,b))
_vn=vnormals(V,G);_bd=[l[0] for l in _e.values() if len(l)==1]
_bd=[(i,a,b) for i,a,b in _bd if max(a,b)<_NE0 and abs(V[a][0])>.030 and abs(V[b][0])>.030 and -.0600<V[a][1]<-.030 and V[b][1]<-.030 and V[a][2]>.845 and V[b][2]>.845]
_out=_dd(lambda:np.zeros(3))
for i,a,b in _bd:
    c=np.mean([V[v] for v in G[i]],0);t=V[b]-V[a];t/=np.linalg.norm(t);o=(V[a]+V[b])/2-c;o-=t*(o@t);o/=np.linalg.norm(o);_out[a]+=o;_out[b]+=o
_V=list(V);_mp={}
for v,o in _out.items(): _mp[v]=len(_V);_V.append(V[v]+o/np.linalg.norm(o)*.0080-_vn[v]*.0030);tag.append(('side',))
for i,a,b in _bd: G.append((b,a,_mp[a],_mp[b]));Gz.append(Gz[i])
_b2=[l[0] for l in _e.values() if len(l)==1]
_b2=[(i,a,b) for i,a,b in _b2 if False and -.0205<=_V[a][1]<.012 and _V[a][2]>.893 and _V[b][2]>.893]
_mp2={}
for i,a,b in _b2:
    for v in(a,b):
        if v not in _mp2: _mp2[v]=len(_V);_V.append(_V[v]+np.array([-np.sign(_V[v][0])*.0090,.0,.0060]));tag.append(('side',))
    G.append((b,a,_mp2[a],_mp2[b]));Gz.append(23)
V=np.array(_V);print('skirt',len(_bd),len(_b2))
skin=dict(V=V,F=G,z=Gz,tag=tag)
P0=V.copy()
AX=np.abs(P0[:,0]);SG=np.where(P0[:,0]<0,-1.,1.)
# forehead top dives under the hair
_k=(V[:,2]>.99)&(V[:,1]<0);V[_k,1]+=((V[_k,2]-.936)/.025)**2*.010
P0=V.copy()
# ------------------------------------------------ helper: lids
def lid_target(kind):
    """target of the lid edge, x>=0. returns arrays (NE,3)"""
    E=np.zeros((NE,3));E[:,0]=eye[:,0];E[:,2]=eye[:,1];E[:,1]=ball_y(E[:,0],E[:,2])-.0009
    x=eye[:,0];xi,xo=eye[0,0],eye[NU-1,0];t=np.clip((x-xi)/(xo-xi),0,1)
    up=np.arange(NE)<NU
    zu=np.interp(x,eye[:NU,0],eye[:NU,1]);L=np.vstack([eye[NU-1:],eye[:1]])[::-1]
    zl=np.interp(x,L[:,0],L[:,1])
    z=E[:,2].copy();bow=np.sin(np.pi*t)
    if kind=='blink': zc=zl+(zu-zl)*(.16+.10*t);z=zc
    elif kind=='joy': zc=eye[0,1]+(eye[NU-1,1]-eye[0,1])*t+.0042*bow**.8;z=zc
    elif kind=='wide': z=np.where(up,z+.0026*bow**.7,z-.0012*bow)
    elif kind=='angry': z=np.where(up,z-.0050*bow**.6*(1-.45*t),z+.0022*bow)
    elif kind=='half': z=np.where(up,zu-(zu-zl)*.46*bow**.60,z+.0004*bow)
    elif kind=='lower': z=np.where(up,z,z+.0044*bow**.8)
    off=np.where(up,.0013,.0009)
    if kind in('blink','joy'): pass
    else: off=np.full(NE,.0009)
    y=ball_y(x,z)-off
    return np.c_[x,y,z]-E
UPD=[1,1,.95,.82,.46,.14];LOD=[1,1,.92,.66,.30,.07]
def eye_disp(P,tg,kind,amt=1.):
    E=lid_target(kind)*amt;out=np.zeros_like(P);up=np.arange(NE)<NU
    ax=np.abs(P[:,0])
    for v,t in enumerate(tg):
        if t[0]!='eye': continue
        _,rr,i=t;w=(UPD if up[i] else LOD)[rr]
        # corners blend both decays
        dv=E[i]*w;x,z=ax[v]+dv[0],P[v,2]+dv[2]
        y=P[v,1]+dv[1]
        if rr==0: y=ball_y(x,z)+.0012
        elif rr<5: y=min(y,float(ball_y(x,z))-(.0009+.00022*rr)*(1 if rr<4 else .6))
        out[v]=(dv[0]*(1 if P[v,0]>=0 else -1),y-P[v,1],z-P[v,2])
    return out
# ------------------------------------------------ helper: mouth and jaw
HY,HZ=-.042,.853
def jaw_rot(P,deg):
    a=np.radians(deg);y,z=P[:,1]-HY,P[:,2]-HZ;c,s=np.cos(a),np.sin(a)
    return np.c_[np.zeros(len(P)),c*y-s*z*-1*-1-y,s*y*1+c*z-z] if False else np.c_[np.zeros(len(P)),(c*y-s*z)-y,(s*y+c*z)-z]
def jaw_w(P,tg):
    ln=mline(np.minimum(np.abs(P[:,0]),MW))
    w=st(.0008,-.0060,P[:,2]-ln-.25*np.maximum(np.abs(P[:,0])-MW,0))*st(-.014,-.040,P[:,1])
    w*=1-.0*w
    for v,t in enumerate(tg):
        if t[0]=='mouth':
            u=min(abs(P[v,0])/MW,1)
            w[v]=0 if t[3] else (1-.5*u**5)
            if t[2]==NM-1: w[v]=.42
    return w
ms=np.r_[np.linspace(0,1,NM),np.linspace(1,0,NM)[1:]]
edge_id={}
for v,t in enumerate(tag):
    if t[0]=='mouth' and t[1]==1: edge_id.setdefault((t[2],P0[v,0]<-1e-7),v)
EDGE=[(i,neg,v) for (i,neg),v in edge_id.items()]
ev=np.array([v for _,_,v in EDGE]);ei=np.array([i for i,_,_ in EDGE]);EP=P0[ev];eup=ei<NM
def mouth_edge(open_lo=0,open_up=0,width=1.,corner=0.,corner_y=0.,pow=2.2,fwd=0.,curl=0.,asym=0.,mid=0.):
    """target displacement of the lip edge. asym: extra corner lift on her left (+) / right (-)"""
    x=EP[:,0];s=np.clip(np.abs(x)/MW,0,1);pr=(1-s**pow)**(1/pow)
    X=x*width;Z=EP[:,2]+corner*s**1.8+mid*(1-s**2)
    if asym: Z=Z+abs(asym)*s**1.8*((x*np.sign(asym))>0);X=X+np.sign(asym)*.0012*((x*np.sign(asym))>0)*s
    Z=Z+np.where(eup,open_up*pr,-open_lo*pr)
    Y=f(np.abs(X),np.where(eup,Z,EP[:,2]))-f(np.abs(x),EP[:,2])+EP[:,1]+corner_y*s**2-fwd*(1-.4*s)
    return np.c_[X,Y,Z]-EP
# Anime mouth: only the opening moves. Jaw, chin, cheeks and nose stay put. The lip rings slide ALONG the face
# surface (harmonic falloff inside a small patch, y re-read from the same surface), so the face shape never changes.
_adj=_dd(set)
for q in G:
    for a_,b_ in zip(q,q[1:]+q[:1]): _adj[a_].add(b_);_adj[b_].add(a_)
def _patch():
    m=np.zeros(len(P0),bool)
    for v,t in enumerate(tag):
        p=P0[v]
        if t[0]=='mouth': m[v]=True
        elif t[0]=='skin' and p[1]<-.062 and .8216<p[2]<.8492 and abs(p[0])<.0225: m[v]=True
    return m
PATCH=_patch();_edge={v:q for q,(_,_,v) in enumerate(EDGE)};_in={}
for v,t in enumerate(tag):
    if t[0]=='mouth' and t[1]==0: _in[v]=[q for q,(i,neg,_) in enumerate(EDGE) if i==t[2] and neg==(P0[v,0]<-1e-7)][0]
from scipy.sparse import lil_matrix
from scipy.sparse.linalg import splu
_fr=[v for v in np.where(PATCH)[0] if v not in _edge and v not in _in];_fi={v:i for i,v in enumerate(_fr)}
_M=lil_matrix((len(_fr),len(_fr)));_R=[]
for v,i in _fi.items():
    nb=[u for u in _adj[v] if u not in _in];w=np.array([1/max(np.linalg.norm(P0[u]-P0[v]),1e-5) for u in nb]);w/=w.sum();_M[i,i]=1
    for u,k in zip(nb,w):
        if u in _fi: _M[i,_fi[u]]-=k
        elif u in _edge: _R.append((i,_edge[u],k))
_LU=splu(_M.tocsc())
import torch
torch.set_num_threads(2)
_TT=np.array([t for q in G if all(PATCH[v] or True for v in q) for t in ((q[0],q[i],q[i+1]) for i in range(1,len(q)-1)) if any(PATCH[v] for v in t) and not any(v in _in for v in t)])
_X0=P0[:,[0,2]]*1000
def _slide(Ed):
    """fold-free slide of the lip rings: symmetric Dirichlet energy, marched from the closed mouth"""
    X=torch.tensor(_X0);fr=torch.tensor(_fr);ed=torch.tensor([v for v in _edge]);tg_=torch.tensor(np.array([Ed[q][[0,2]] for q in _edge.values()])*1000)
    T_=torch.tensor(_TT);E0=torch.stack([X[T_[:,1]]-X[T_[:,0]],X[T_[:,2]]-X[T_[:,0]]],2);d0=torch.det(E0);ok=d0.abs()>2e-3;T_=T_[ok];E0=E0[ok];d0=d0[ok];I0=torch.linalg.inv(E0);A0=d0.abs().clamp(min=.05)
    def en(Y):
        J=torch.stack([Y[T_[:,1]]-Y[T_[:,0]],Y[T_[:,2]]-Y[T_[:,0]]],2)@I0;dt=torch.det(J);n=(J**2).sum((1,2));return dt,(A0*(n+n/dt**2)).sum()
    def full(y,t):
        Y=X.clone();Y=Y.index_copy(0,ed,X[ed]+tg_*t);return Y.index_copy(0,fr,y)
    y=X[fr].clone();t=0.;h=.1
    while t<1-1e-9:
        t2=min(1,t+h);s_=y.clone()
        if (en(full(s_,t2))[0]<=1e-3).any():
            h/=2;assert h>1e-5,('stuck',t);continue
        z=s_.requires_grad_(True);opt=torch.optim.LBFGS([z],lr=1,max_iter=60 if t2<1 else 400,line_search_fn='strong_wolfe',tolerance_change=1e-9)
        def cl():
            opt.zero_grad();dt,e=en(full(z,t2))
            if (dt<=0).any(): e=e*0+1e12+(z*0).sum()
            e.backward();return e
        opt.step(cl);z=z.detach()
        if (en(full(z,t2))[0]<=0).any() or not torch.isfinite(z).all(): h/=2;assert h>1e-5,('bad',t);continue
        y=z;t=t2;h=min(h*1.5,.1)
    return ((y-X[fr])/1000).numpy()
from scipy.interpolate import LinearNDInterpolator
_q=np.array([v for v,t in enumerate(tag) if P0[v,1]<-.055 and P0[v,2]<.8558 and t[0]!='side' and not(t[0]=='mouth' and t[1]<3)])
_ri=LinearNDInterpolator(P0[_q][:,[0,2]],P0[_q,1]-f(P0[_q,0],P0[_q,2]),fill_value=0.);_rs=lambda p:_ri(p)
def mouth_disp(P,tg,jaw=0.,**k):
    k['fwd']=0.;k['corner_y']=0.;Ed=mouth_edge(**k);X=_slide(Ed);D=np.zeros_like(P)
    for v,i in _fi.items(): D[v,[0,2]]=X[i]
    for v,q in list(_edge.items())+list(_in.items()): D[v,[0,2]]=Ed[q][[0,2]]
    m=np.abs(D).max(1)>1e-7;D[~m]=0;N_=P+D;D[m,1]=f(N_[m,0],N_[m,2])+_rs(N_[m][:,[0,2]])-f(P[m,0],P[m,2])-_rs(P[m][:,[0,2]])
    return D
def cheek(P,c,rad,amt):
    ax=np.abs(P[:,0]);g=np.exp(-((ax-c[0])**2+(P[:,2]-c[1])**2)/rad**2)*(P[:,1]<-.02)
    nn=np.array([.45,-.85,0]);o=g[:,None]*nn*amt;o[:,0]*=np.where(P[:,0]<0,-1,1);return o
SH={}
def shape(name,fn): SH[name]=fn
L=lambda P:st(-.0025,.0025,P[:,0])[:,None]
def sided(fn,left): return lambda P,tg:fn(P,tg)*(L(P) if left else 1-L(P))
for nm,k in(('Blink','blink'),('EyeJoy','joy'),('EyeWide','wide'),('EyeAngry','angry'),('EyeHalf','half'),('LidLowerUp','lower')):
    for sd,l in(('_L',1),('_R',0)): shape(nm+sd,sided(lambda P,tg,k=k:eye_disp(P,tg,k),l))
shape('Mouth_A',lambda P,t:mouth_disp(P,t,jaw=11,open_lo=.0098,open_up=.0012,width=.92,corner=-.0008,pow=2.3))
shape('Mouth_Parted',lambda P,t:mouth_disp(P,t,jaw=2.6,open_lo=.0034,open_up=.0010,width=1.04,corner=-.0002,pow=2.6))
shape('Mouth_I',lambda P,t:mouth_disp(P,t,jaw=2.2,open_lo=.0024,open_up=.0010,width=1.22,corner=.0010,pow=3.2))
shape('Mouth_U',lambda P,t:mouth_disp(P,t,jaw=3,open_lo=.0032,open_up=.0014,width=.52,corner=0,fwd=.0022,pow=2))
shape('Mouth_E',lambda P,t:mouth_disp(P,t,jaw=5,open_lo=.0050,open_up=.0012,width=1.10,corner=.0004,pow=2.8))
shape('Mouth_O',lambda P,t:mouth_disp(P,t,jaw=8,open_lo=.0072,open_up=.0018,width=.62,corner=-.0012,fwd=.0014,pow=2))
shape('Mouth_Shout',lambda P,t:mouth_disp(P,t,jaw=15,open_lo=.0128,open_up=.0030,width=1.16,corner=-.0010,pow=3.0))
shape('Mouth_Teeth',lambda P,t:mouth_disp(P,t,jaw=1.0,open_lo=.0025,open_up=.0021,width=1.26,corner=.0006,pow=4.0))
shape('Mouth_Smile',lambda P,t:mouth_disp(P,t,width=1.20,corner=.0026,corner_y=.0004,mid=-.0004))
shape('Mouth_Grin',lambda P,t:mouth_disp(P,t,jaw=0,open_lo=.0036,open_up=.0010,width=1.34,corner=.0030,pow=3.0))
shape('Mouth_Frown',lambda P,t:mouth_disp(P,t,width=.98,corner=-.0026,mid=.0007))
shape('Mouth_Pout',lambda P,t:mouth_disp(P,t,width=.62,corner=-.0013,mid=.0006,fwd=.0018))
shape('Mouth_Smirk_L',lambda P,t:mouth_disp(P,t,width=1.05,corner=.0002,asym=.0030))
shape('Mouth_Smirk_R',lambda P,t:mouth_disp(P,t,width=1.05,corner=.0002,asym=-.0030))
# ------------------------------------------------ eyeballs + highlights
IA=np.array([np.arcsin((.0255-EC[0])/ER),np.arcsin((.8744-EC[2])/ER)])     # iris axis: outwards, down
def ballpt(sx,th,ph,off=0.):
    a=np.array([np.sin(IA[0]),-np.cos(IA[0]),0]);a=np.array([a[0],a[1]*np.cos(IA[1]),np.sin(IA[1])]);a/=np.linalg.norm(a)
    if sx<0: a=a*[-1,1,1]
    th=th*1.035*(1+.075*np.sin(ph)**2*(1-st(np.radians(15.5),np.radians(24),th)))
    u=np.cross(a,[0,0,1]);u=-u/np.linalg.norm(u);w=np.cross(u,a);w=w if w[2]>0 else -w
    u=u if u[0]>0 else -u
    return EC*[sx,1,1]+(ER+off)*(np.cos(th)*a+np.sin(th)*(np.cos(ph)*u+np.sin(ph)*w))
TH=np.radians([0,3,6,9,11.7,14.2,17,23,31,41,51,62]);IR=14.2;NS=36
def rmap(th): th=np.degrees(th);return np.where(th<=17,th/17*.36,.36+(th-17)/45*.14)
eyeV=[];eyeF=[];eyeU=[];eyeT=[]
for sx in(1,-1):
    b=len(eyeV);eyeV.append(ballpt(sx,0,0));eyeT.append(('iris',0,sx));uvv=[(0.,0.)]
    for j,t in enumerate(TH[1:],1):
        for k in range(NS):
            ph=2*np.pi*k/NS;eyeV.append(ballpt(sx,t,ph));eyeT.append(('iris',j,sx));uvv.append((rmap(t)*np.cos(ph),rmap(t)*np.sin(ph)))
    id=lambda j,k:b if j==0 else b+1+(j-1)*NS+k%NS
    for j in range(1,len(TH)):
        for k in range(NS):
            q=(id(j-1,k),id(j-1,k+1),id(j,k+1),id(j,k)) if j>1 else (b,id(1,k+1),id(1,k))
            eyeF.append(q);eyeU.append(np.array([uvv[x-b] for x in q]))
eyeV=np.array(eyeV)
_m=np.abs(eyeV[:,0])>.0402
eyeV[_m,0]=np.sign(eyeV[_m,0])*(.0402+(np.abs(eyeV[_m,0])-.0402)*.06)
_m=np.abs(eyeV[:,0])<.0100
eyeV[_m,0]=np.array([t[2] for t in eyeT])[_m]*(.0100-(.0100-eyeV[_m,0]*np.array([t[2] for t in eyeT])[_m])*.12)
def orient(V,F,U,c):
    oF=[];oU=[]
    for q,u in zip(F,U):
        P=V[list(q)];nv=np.cross(P-P[0],np.roll(P,-1,0)-P[0]).sum(0)
        cc=c(P.mean(0))
        if nv@cc<0: q=q[::-1];u=u[::-1]
        oF.append(q);oU.append(u)
    return oF,oU
from matplotlib.path import Path as _MP
_pp=_MP(eye);_dq=cKDTree(np.vstack([eye+(np.roll(eye,-1,0)-eye)*t for t in np.linspace(0,1,8)]))
for k in range(len(eyeV)):
    q=(abs(eyeV[k,0]),eyeV[k,2])
    if not _pp.contains_point(q): eyeV[k,1]+=st(.0012,.0060,_dq.query(q)[0])*.0100
eyeF,eyeU=orient(eyeV,eyeF,eyeU,lambda p:p-EC*[np.sign(p[0]),1,1])
def iris_small(P,tg):
    o=np.zeros_like(P)
    for v,t in enumerate(tg):
        if t[0]=='iris' and 0<t[1]<8:
            k=[1,.70,.70,.70,.70,.70,.74,.90][t[1]];sx=t[2];ph=2*np.pi*((v-(0 if sx>0 else len(P)//2)-1)%NS)/NS
            o[v]=ballpt(sx,TH[t[1]]*k,ph)-P[v]
    return o
SH['IrisSmall']=iris_small
hlV=[];hlF=[];hlU=[]
for sx in(1,-1):
    for (dx,dz,rx,rz,rot) in((-.0043,.0043,.00175,.00120,.15),(.0040,.0045,.00125,.00095,-.75)):
        b=len(hlV);cx=EC[0]*sx+np.sin(IA[0])*ER*sx+dx;cz=EC[2]+np.sin(IA[1])*ER+dz
        pts=[(cx,cz)]+[(cx+rx*np.cos(a)*np.cos(rot)-rz*np.sin(a)*np.sin(rot),cz+rx*np.cos(a)*np.sin(rot)+rz*np.sin(a)*np.cos(rot)) for a in 2*np.pi*np.arange(12)/12]
        for x,z in pts: hlV.append((x,float(ball_y(x,z))-.0005,z))
        for k in range(12): q=(b,b+1+(k+1)%12,b+1+k);hlF.append(q);hlU.append(np.zeros((3,2)))
hlV=np.array(hlV);hlF,hlU=orient(hlV,hlF,hlU,lambda p:np.array([0,-1,0]))
# ------------------------------------------------ upper lashes: triangular strip on the lid edge, with a wing
eI={}
for v,t in enumerate(tag):
    if t[0]=='eye' and t[1] in(1,2): eI[(t[1],t[2],P0[v,0]>0)]=v
laV=[];laF=[];laU=[];laB=[]            # laB: (skin vertex to follow a, b, weight b)
_sb=BVHTree.FromPolygons([tuple(v) for v in V],G)
def skin_y(x,z):
    h=_sb.ray_cast(Vector((x,-.2,z)),Vector((0,1,0)));return h[0].y if h[0] is not None else 0.
TIP=np.array([.0436,.8731])                         # wing tip from the reference
def strip(sx,rows,ridge):
    """rows: (base xz, top xz, follow a, b, weight, base y or None). black ribbon with a raised ridge"""
    b0=len(laV)
    for j,(p,q,a,b_,w,yb_) in enumerate(rows):
        p=np.asarray(p,float);q=np.asarray(q,float);m=(p*.55+q*.45)
        y0=skin_y(*p)-.0003 if yb_ is None else min(yb_-.0004,skin_y(*p)-.0002) if yb_ is not None else 0
        y1=skin_y(*q)-.00035;y2=min(skin_y(*m),(y0+y1)/2)-.0004-ridge*min(np.linalg.norm(q-p)/.0026,1)
        for (c,y,ww) in((p,y0,0.),(q,y1,w),(m,y2,w*.5)): laV.append((c[0]*sx,y,c[1]));laB.append((a,b_,ww))
    n_=len(rows)
    for j in range(n_-1):
        for k in range(3): a,b_=b0+3*j+k,b0+3*j+(k+1)%3;laF.append((a,b_,b_+3,a+3));laU.append(np.zeros((4,2)))
    laF.append((b0,b0+1,b0+2));laU.append(np.zeros((3,2)));laF.append(tuple(b0+3*(n_-1)+k for k in(0,1,2)));laU.append(np.zeros((3,2)))
tt=np.linspace(0,1,NU)
for sx in(1,-1):
    s_=sx>0;E1=[P0[eI[(1,i,s_)]]*[sx,1,1] for i in range(NE)]
    rows=[]
    for i in range(NU):
        q=E1[min(i+1,NU-1)]-E1[max(i-1,0)];nr=np.array([-q[2],q[0]]);nr/=np.linalg.norm(nr)
        w=.00045+.0028*st(.08,.27,tt[i])+.0002*tt[i]+.0003*st(.6,.9,tt[i])*(1-st(.9,1,tt[i]))
        t_=st(.82,1,tt[i]);nr=nr*(1-t_)+np.array([.86,.50])*t_;nr/=np.linalg.norm(nr);p=E1[i][[0,2]]
        if tt[i]<.075: continue
        rows.append((p-nr*.00030*st(.05,.25,tt[i]),p+nr*w,eI[(1,i,s_)],eI[(2,i,s_)],.25,E1[i][1]))
    # one flick at the inner corner instead of loose hairs
    p0,q0,ea,eb=rows[0][0],rows[0][1],rows[0][2],rows[0][3];T0=np.array([.0127,.8788]);rows=[(p0*(1-k)+T0*k+np.array([0,-.0002])*np.sin(np.pi*k),q0*(1-k)+T0*k+np.array([.0002,.0004])*(1-k)+np.array([-.0002,.0005])*np.sin(np.pi*k)+np.array([-.00015,.00035])*k,ea,eb,.25,None) for k in(1.,.55)]+rows
    O=rows[-1][0];OT=rows[-1][1];a_,b_2=eI[(1,NU-1,s_)],eI[(2,NU-1,s_)]
    for k in(.40,.72,.92,1.): rows.append((O*(1-k)+TIP*k+np.array([0,-.0010])*np.sin(np.pi*k),OT*(1-k)+TIP*k+np.array([0,-.0004])*np.sin(np.pi*k),a_,b_2,.3,None))
    strip(sx,rows,.0009)
    # outer corner: the wedge folds from the wing down along the lower lid
    lows=list(range(NU-1,NE));kk=int(len(lows)*.36);rows=[]
    for j,i in enumerate(lows[:kk]):
        i0,i1=lows[max(j-1,0)],lows[min(j+1,len(lows)-1)];q=E1[i1]-E1[i0];nr=np.array([-q[2],q[0]]);nr/=np.linalg.norm(nr)
        t=j/(kk-1);w=.0034*(1-t)**1.25+.00055;p=E1[i][[0,2]]
        if j==0: nr=np.array([.99,.05])
        rows.append((p-nr*.00015,p+nr*w,eI[(1,i,s_)],eI[(2,i,s_)],.25,E1[i][1]))
    strip(sx,rows,.0003)
laV=np.array(laV)
import bmesh
def recalc(V,F):
    bm=bmesh.new();vs=[bm.verts.new(v) for v in V]
    fs=[bm.faces.new([vs[i] for i in q]) for q in F];bmesh.ops.recalc_face_normals(bm,faces=fs);bm.verts.index_update()
    return [tuple(v.index for v in x.verts) for x in fs]
laF=recalc(laV,laF)
laF=[q for q in laF if len(q)==4 and {i%3 for i in q}!={0,1}]      # no hidden back side: the shader outline would puff it into black crumbs
# ------------------------------------------------ brows
# the inner end stays behind the fringe: in the parting it looks like a mole
NB=12;bt=np.linspace(0,1,NB)
bx=np.interp(bt,[0,1],[.0194,.0440]);bz=np.interp(bx,[.0130,.0170,.0200,.0250,.0300,.0340,.0380,.0410,.0440],[.8961,.8965,.8963,.8957,.8946,.8935,.8915,.8896,.8873])
from numpy.polynomial import polynomial as PL
cz=np.polyfit(bt,bz,3);bz=np.polyval(cz,bt);cx=np.polyfit(bt,bx,3);bx=np.polyval(cx,bt)
bw=.00118*np.minimum(1,(bt+.05)/.10)**.5*(1-.80*bt**1.2)
bw[-1]=.0001
def brow(dx=0*bt,dz=0*bt,thick=1.):
    R=[]
    for sx in(1,-1):
        X=bx+dx;Z=bz+dz;q=np.gradient(np.c_[X,Z],axis=0);nr=np.c_[-q[:,1],q[:,0]];nr/=np.linalg.norm(nr,axis=1,keepdims=True)
        for kn,ky in((-1,.0002),(0,-.0006),(1,.0002)):
            x=X+nr[:,0]*bw*kn*thick;z=Z+nr[:,1]*bw*kn*thick;y=f(x,z)-.0003+ky;R.append(np.c_[x*sx,y,z])
    return np.vstack(R)
brV=brow();brF=[];
for s_ in range(2):
    for r_ in range(2):
        for i in range(NB-1):
            a=s_*3*NB+r_*NB+i;brF.append((a,a+1,a+1+NB,a+NB))
brF,brU=orient(brV,brF,[np.zeros((4,2))]*len(brF),lambda p:np.array([0,-1,0]))
bs=lambda left:np.repeat([1.,0.] if left else [0.,1.],3*NB)[:,None]
B0=brV
def bsh(name,dx,dz,both=True,th=1.):
    D=brow(dx,dz,th)-B0
    if both: SH.setdefault('_brow',{})[name]=D
    else:
        for sd,l in(('_L',1),('_R',0)): SH.setdefault('_brow',{})[name+sd]=D*bs(l)
bsh('BrowUp',0*bt,.0040*(.75+.25*np.sin(np.pi*bt)),False);bsh('BrowDown',-.0004*(1-bt),-.0030*(1-.35*bt),False)
bsh('BrowAngry',-.0022*(1-bt),-.0046*(1-bt)**1.3+.0024*bt,True,1.12);bsh('BrowSad',.0006*(1-bt),.0044*(1-bt)**1.2-.0030*bt,True)
# ------------------------------------------------ mouth cavity
def loop(ring):
    m={}
    for v,t in enumerate(tag):
        if t[0]=='mouth' and t[1]==ring: m[(t[2],P0[v,0]<-1e-7)]=v
    NM2=2*NM-1
    return [m[(i,False)] for i in range(NM2)]+[m.get((i,True),None) for i in range(NM2-2,0,-1)]
r0=loop(0);nL=len(r0);assert None not in r0,r0
cvV=[P0[v] for v in r0];cvB=[(v,1.) for v in r0]
upm=np.array([tag[v][3] for v in r0])
base=np.array(cvV);yl=base[:,1].mean()
prof=[(.0035,1.08,.0030,.0034,.9),(.0095,1.28,.0062,.0085,.6),(.0170,1.22,.0070,.0100,.35),(.0245,.80,.0045,.0065,.2)]
ang=np.linspace(0,2*np.pi,nL,endpoint=False)
for dy,wx,hu,hl,fol in prof:
    for k in range(nL):
        x=base[k,0]*wx;sn=np.sqrt(max(0,1-(base[k,0]/(MW))**2));z=MZ+(hu if upm[k] else -hl)*(sn**.8) - (0 if sn>0 else 0)
        cvV.append(np.array([x,base[k,1]+dy,z]));cvB.append((r0[k],fol))
cc=len(cvV);cvV.append(np.array([0,yl+.0285,MZ-.001]));cvB.append((r0[0],0.))
cvF=[]
for q in range(len(prof)):
    for k in range(nL): cvF.append((q*nL+k,q*nL+(k+1)%nL,(q+1)*nL+(k+1)%nL,(q+1)*nL+k))
for k in range(nL): cvF.append((len(prof)*nL+k,len(prof)*nL+(k+1)%nL,cc))
cvV=np.array(cvV);cvF,cvU=orient(cvV,cvF,[np.zeros((len(q),2)) for q in cvF],lambda p:np.array([0,yl+.012,MZ-.001])-p)
# teeth
def teeth(y0,ztop,zbot,hw,k,th=.0016,N=17):
    R=[];xs=np.sin(np.linspace(-np.pi/2,np.pi/2,N))*hw
    for x in xs:
        y=y0+k*x*x;nr=np.array([-2*k*x,1.]);nr/=np.linalg.norm(nr)       # points inside
        for (o,z) in((0,ztop),(-.00012,(ztop+zbot)/2),(.0001,zbot),(th,zbot),(th,ztop)): R.append((x+nr[0]*o,y+nr[1]*o,z))
    F=[]
    for i in range(N-1):
        for j in range(5): a,b=i*5+j,i*5+(j+1)%5;F.append((a,b,b+5,a+5))
    F.append((0,1,2,3,4));F.append(tuple((N-1)*5+j for j in range(5)))
    V=np.array(R);return V,recalc(V,F)
y0=float(f([0],[MZ])[0])
tuV,tuF=teeth(y0+.0034,MZ+.0048,MZ+.0004,.0088,95.)
tlV,tlF=teeth(y0+.0042,MZ-.0044,MZ-.0011,.0080,100.)
# tongue
tgV=[];tgF=[];NT=12;MT=9
for i in range(NT):
    t=i/(NT-1);yy=y0+.0056+t*.0165;hw=.0052*np.sqrt(np.clip(1-(1-min(t*2.6,1))**2.4,.02,1))*(1-.1*t);hh=.0017*np.sqrt(np.clip(1-(1-min(t*3,1))**2,.05,1))
    for j in range(MT):
        a=2*np.pi*j/MT;x=np.cos(a)*hw;z=MZ-.0031-.0008*t+np.sin(a)*hh*(1 if np.sin(a)>0 else .8)-(.0007*np.exp(-(x/.0010)**2) if np.sin(a)>0 else 0)
        tgV.append((x,yy,z))
for i in range(NT-1):
    for j in range(MT): tgF.append((i*MT+j,i*MT+(j+1)%MT,(i+1)*MT+(j+1)%MT,(i+1)*MT+j))
tgF.append(tuple(range(MT)));tgF.append(tuple((NT-1)*MT+j for j in range(MT)));tgV=np.array(tgV);tgF=recalc(tgV,tgF)
# blush strokes
bhV=[];bhF=[]
for sx in(1,-1):
    for k in range(3):
        cx0=.0290+.0034*k;cz0=.8560+.0002*k;b=len(bhV)
        for (u,w) in((-1,0),(-.4,.00030),(.4,.00034),(1,0)):
            for sgn in(-1,1):
                x=cx0+u*.0011+sgn*w*.9;z=cz0+u*.0019-sgn*w*.45;bhV.append((x*sx,z))
        for q in range(3): bhF.append((b+2*q,b+2*q+1,b+2*q+3,b+2*q+2))
bhP=np.array(bhV);fy=f(bhP[:,0],bhP[:,1]);bhV=np.c_[bhP[:,0],fy+.0016,bhP[:,1]]
bhF,bhU=orient(bhV,bhF,[np.zeros((4,2))]*len(bhF),lambda p:np.array([0,-1,0]))
blushD=np.c_[0*fy,np.full(len(fy),-.0021),0*fy]
# scalp: cap under the hair
OV,OF,_,isl,_=load()
from ids import HAIR
hb=BVHTree.FromPolygons([tuple(v) for v in OV],[OF[i] for i in range(len(OF)) if isl[i] in HAIR])
sc=np.array([0,-.030,.895]);scV=[];scF=[];NA,NBt=32,14
RR=np.zeros((NBt,NA));elo=lambda i,a:np.radians(90-(i/(NBt-1))*(128+30*st(-.45,.30,-np.cos(a))))
for i in range(NBt):
    for j in range(NA):
        a=2*np.pi*j/NA;e=elo(i,a);dr=Vector((np.cos(e)*np.sin(a),-np.cos(e)*np.cos(a),np.sin(e)))
        h=hb.ray_cast(Vector(sc),dr);h2=_sb.ray_cast(Vector(sc),dr);RR[i,j]=min(h[3]-.0030 if h[0] is not None else .09,.085,(h2[3]-.0022) if h2[0] is not None and dr[1]>-.6 else .09)
for _ in range(3):
    M=RR.copy()
    for i in range(NBt):
        for j in range(NA):
            nb=[RR[k,l%NA] for k in range(max(i-1,0),min(i+2,NBt)) for l in(j-1,j,j+1)];M[i,j]=min(RR[i,j],np.mean(nb))
    RR=M
RR[0]=RR[0].min()
# front of the cap hides behind the face
for i in range(NBt):
    for j in range(NA):
        a=2*np.pi*j/NA;e=elo(i,a);dv=np.array((np.cos(e)*np.sin(a),-np.cos(e)*np.cos(a),np.sin(e)));p=sc+dv*RR[i,j]
        if dv[1]<-.05:
            for _ in range(60):
                p=sc+dv*RR[i,j]
                if (p[2]<.905 and p[1]<-.040) or p[1]<float(f([min(abs(p[0]),.050)],[np.clip(p[2],.82,.941)])[0])+.0025 : RR[i,j]*=.97
                else: break
        scV.append(sc+dv*RR[i,j])
for i in range(NBt-1):
    for j in range(NA): q=(i*NA+j,i*NA+(j+1)%NA,(i+1)*NA+(j+1)%NA,(i+1)*NA+j);scF.append(q if i else q[2:]+q[:1] if False else q)
scV=np.array(scV)
# collapse the pole ring
scF2=[]
for q in scF:
    q=[0 if v<NA else v for v in q];q=[v for j,v in enumerate(q) if v!=q[j-1]];scF2.append(tuple(q))
scF,scU=orient(scV,[q for q in scF2 if len(q)>=3],[np.zeros((len(q),2)) for q in scF2 if len(q)>=3],lambda p:p-sc)
# ------------------------------------------------ assemble: every part gets all shapes
parts=[('skin',V,G,None),('eye',eyeV,eyeF,eyeU),('hl',hlV,hlF,None),('lash',laV,laF,None),('brow',brV,brF,None),('cavity',cvV,cvF,None),('teethU',tuV,tuF,None),('teethL',tlV,tlF,None),('tongue',tgV,tgF,None),('blush',bhV,bhF,None),('scalp',scV,scF,None)]
names=[k for k in SH if k!='_brow']+list(SH['_brow'])+['Blush','TongueOut']
JAW={'Mouth_A':11,'Mouth_Parted':2.6,'Mouth_I':2.2,'Mouth_U':2.5,'Mouth_E':5,'Mouth_O':8,'Mouth_Shout':15,'Mouth_Teeth':.4,'Mouth_Grin':.4}
shapes={}
for nm in names:
    D={p[0]:np.zeros_like(p[1]) for p in parts}
    if nm=='IrisSmall': D['eye']=iris_small(eyeV,eyeT)
    elif nm=='Blush': D['blush']=blushD
    elif nm in SH['_brow']: D['brow']=SH['_brow'][nm]
    elif nm=='TongueOut':
        D['tongue']=np.load('tongue_out.npy').astype(float)     # bends over the lower lip and hangs in front of it; reworked by hand, stored per vertex
    else:
        ds=SH[nm](P0,tag);D['skin']=ds
        for k,(a,b,w) in enumerate(laB): D['lash'][k]=ds[a]*(1-w)+ds[b]*w
        for k,(v,fol) in enumerate(cvB): D['cavity'][k]=ds[v]*fol
        if nm in JAW:
            j=JAW[nm];D['teethL']=jaw_rot(tlV,j);tt=np.repeat(np.linspace(0,1,NT),MT);D['tongue']=jaw_rot(tgV,j)*(.95-.35*tt[:,None])
            if nm in('Mouth_Teeth','Mouth_I','Mouth_Grin'): D['teethU'][:,2]-=.0013;D['teethL'][:,2]+=.0002
            if nm=='Mouth_Parted': D['teethL'][:,2]-=.0022;D['teethL'][:,1]+=.0008
            low=np.r_[np.zeros(nL,bool),np.tile(~upm,len(prof)),[False]];JR=jaw_rot(cvV,j)
            D['cavity'][low]=JR[low]*.9+0*D['cavity'][low]
    shapes[nm]=D
pickle.dump(dict(parts=parts,shapes=shapes,names=names,tag=tag,Gz=Gz,eyeT=eyeT,EC=EC,ER=ER,TH=TH,IR=IR,MW=MW,MZ=MZ,laB=laB,cvB=cvB,upm=upm,D2=d['D2'],sm=d['sm'],S=S,NU=NU,NE=NE,NA=NA),open('head4.pkl','wb'))
print({p[0]:(len(p[1]),len(p[2])) for p in parts},len(names))
