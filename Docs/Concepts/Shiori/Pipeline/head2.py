import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from collections import defaultdict
from scipy.interpolate import RBFInterpolator,splprep,splev,PchipInterpolator
from scipy.spatial import cKDTree
from mathutils.geometry import delaunay_2d_cdt
from mathutils import Vector
from mathutils.bvhtree import BVHTree
d=pickle.load(open('head1.pkl','rb'));V=d['V'];F=d['F'];I=d['I'];front=d['front']
OV,OF,OUV,isl,cid=load()
# nose sides belong to the front too
C=np.array([V[list(f)].mean(0) for f in F])
FN0=fnormals(V,F);FN0/=np.linalg.norm(FN0,axis=1,keepdims=True)
side=[F[i] for i in range(len(F)) if not front[i]]
sI=[int(I[i]) for i in range(len(F)) if not front[i]]
from warp import *
# snap under-chin verts that crossed the centre: right half has x<=0
# (half meshes are concatenated: first half of V is the right one)
n=len(V)//2
V=V.copy();V[:n,0]=np.minimum(V[:n,0],0);V[n:,0]=np.maximum(V[n:,0],0)
V=warp(V);V=ear_up(V,F,I)
sf,_,k=weld(V,side,[np.zeros((len(f),2)) for f in side],1.2e-5);sI=[sI[i] for i in k]
# --- eyeball
EC=np.array([.0258,-.060,.8735]);ER=.0236          # refined below by a fit to the lid contour
def ball_y(x,z,off=0.):
    r=ER+off;q=r*r-(x-EC[0])**2-(z-EC[2])**2
    return EC[1]-np.sqrt(np.maximum(q,1e-9))
# --- depth field of the face, x>=0 half, from every trustworthy front vertex of both sides
fv=sorted({v for i in range(len(OF)) if isl[i]==104 for v in OF[i]})
P=warp(OV[fv]);P[:,0]=np.abs(P[:,0])
N=np.array(vnormals(OV,OF))[fv]
# traced from the reference sheet (1 px = 1/863 of the height)
up=np.array([[.0141,.8752],[.0148,.8788],[.0172,.8806],[.0203,.8816],[.0240,.8821],[.0280,.8818],[.0318,.8806],[.0340,.8790],[.0362,.8766],[.0378,.8744],[.0388,.8724]])
lo=np.array([[.0388,.8724],[.0379,.8704],[.0360,.8685],[.0335,.8667],[.0302,.8653],[.0260,.8648],[.0222,.8651],[.0190,.8670],[.0164,.8697],[.0148,.8724],[.0141,.8752]])
def curve(p,n):
    tck,_=splprep(p.T,s=0,k=3);t=np.linspace(0,1,400);c=np.array(splev(t,tck)).T
    L=np.r_[0,np.cumsum(np.linalg.norm(np.diff(c,axis=0),axis=1))]
    return np.array([np.interp(np.linspace(0,L[-1],n),L,c[:,j]) for j in(0,1)]).T
NU=19;NL=17
eU=curve(up,NU);eL=curve(lo,NL)
eye=np.vstack([eU,eL[1:-1]]);NE=len(eye)            # ring: inner corner -> upper -> outer corner -> lower
from matplotlib.path import Path
def offset(c,dist):
    c=np.asarray(c);t=np.roll(c,-1,0)-np.roll(c,1,0);nn=np.c_[-t[:,1],t[:,0]];nn/=np.linalg.norm(nn,axis=1,keepdims=True)
    if (np.sum((c-c.mean(0))*nn,1)).mean()<0: nn=-nn
    out=c+nn*dist
    for _ in range(int(3+dist*2500)): out=.25*np.roll(out,1,0)+.5*out+.25*np.roll(out,-1,0)
    return out
MW=.0080;MZ=.8402
def mline(x): u=np.abs(x)/MW;return MZ-.0003*u**2
in_eye=Path(offset(eye,.0078)).contains_points(P[:,[0,2]])
in_mouth=(P[:,0]<MW+.0045)&(np.abs(P[:,2]-mline(P[:,0]))<.0062)
yfront=(((P[:,1]<-.056)&(N[:,1]<-.05))|(P[:,2]>.899))&~in_eye&~in_mouth
Q=P[yfront]
Q=Q[Q[:,2]>.8182]
# unique
_,ui=np.unique(Q.round(5),axis=0,return_index=True);Q=Q[ui]
G=np.zeros((0,3))
D=np.vstack([Q,G]);D2=np.vstack([D,D*[-1,1,1]])
sm=np.r_[np.full(len(Q),2e-6),np.full(len(G),2e-3)];sm=np.r_[sm,sm]
S=100.
rbf=RBFInterpolator(D2[:,[0,2]]*S,D2[:,1]*S,kernel='thin_plate_spline',smoothing=sm*S*20,neighbors=None)
f=lambda x,z: rbf(np.c_[np.abs(x),z]*S)/S
from scipy.optimize import least_squares
_fe=f(eye[:,0],eye[:,1])
_o=least_squares(lambda p:np.r_[(np.sqrt((eye[:,0]-p[0])**2+(_fe-p[1])**2+(eye[:,1]-p[2])**2)-p[3])*1e4,(p[3]-.026)*2e2,(p[2]-.8738)*8e2,(p[0]-.0262)*8e2],[.026,-.055,.8735,.026])
EC=_o.x[:3];ER=float(_o.x[3]);print('ball',EC.round(4),round(ER,4),'lid gap',np.abs(np.sqrt(((np.c_[eye[:,0],_fe,eye[:,1]]-EC)**2).sum(1))-ER).max().round(5))
r=f(Q[:,0],Q[:,2])-Q[:,1];print('fit err',np.abs(r).mean(),np.abs(r).max(),len(Q),len(G))
# --- subdivide side part (PN), front boundary comes from it
sv,sf2,u=compact(V,sf)
fullN=vnormals(V,F)          # normals of the whole surface so the border bends right
wt=cKDTree(V);
# average normals on welded positions
Nw=np.zeros_like(V)
for a in range(len(V)):
    Nw[a]=fullN[wt.query_ball_point(V[a],1.5e-5)].sum(0)
Nw/=np.maximum(np.linalg.norm(Nw,axis=1,keepdims=True),1e-12)
SV,SF,_,src=subdiv(sv,sf2,[np.zeros((len(x),2)) for x in sf2],Nw[u]);SI=[sI[i] for i in src]
ec=defaultdict(list)
for i,fa in enumerate(SF):
    for a,b in zip(fa,fa[1:]+fa[:1]): ec[(min(a,b),max(a,b))].append(i)
op=[e for e,l in ec.items() if len(l)==1]
# chain boundary, keep the chain that runs along the face (x>=0 half)
adj=defaultdict(list)
for a,b in op: adj[a].append(b);adj[b].append(a)
frontb=[]
for v in adj:
    p=SV[v]
    if p[0]>=-1e-6 and p[1]<-.0592 and p[2]<.9: frontb.append(v)
fb=set(frontb)
start=min((v for v in fb if abs(SV[v][0])<1e-5),key=lambda v:SV[v][1])   # chin centre
ch=[start]
while True:
    nx=[w for w in adj[ch[-1]] if w in fb and w not in ch]
    if not nx: break
    ch.append(nx[0])
print('front border',len(ch),SV[ch[0]].round(4),SV[ch[-1]].round(4))
pickle.dump(dict(SV=SV,SF=SF,SI=SI,ch=ch,eye=eye,NU=NU,NL=NL,D2=D2,sm=sm),open('head2.pkl','wb'))
# ---------------- front mesh, x>=0 half -------------------------------------------------
verts=[];tag=[]                 # tag: ('eye',ring,i) / ('mouth',ring,i,upper) / ('skin',)
def add(p,t): verts.append(np.array(p,float));tag.append(t);return len(verts)-1
faces=[]
def sstep(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
# eye rings: 0 inner rim, 1 lid edge, 2.. outward
ED=[0,0,.0011,.0025,.0043,.0064];EB=[None,None,.10,.42,.80,1.]
ER_ids=[]
for r,dist in enumerate(ED):
    c=eye if dist==0 else offset(eye,dist)
    c=c.copy();c[:,0]=np.clip(c[:,0],.0035,.0466)
    ids=[]
    for i,(x,z) in enumerate(c):
        if r==0: y=ball_y(x,z)+.0016
        else:
            yb=ball_y(x,z)-.0009-.0004*min(r-1,2)
            y=yb if r==1 else (1-EB[r])*yb+EB[r]*f([x],[z])[0]
        ids.append(add((x,y,z),('eye',r,i)))
    ER_ids.append(ids)
def ringquads(a,b):           # a inner, b outer, closed loops
    n=len(a)
    for i in range(n): faces.append((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
for r in range(len(ED)-1): ringquads(ER_ids[r],ER_ids[r+1])
# mouth half rings: upper from centre to corner, then lower from corner to centre
NM=9
s=np.sin(np.linspace(0,np.pi/2,NM))*.55+np.linspace(0,1,NM)*.45      # denser near the corner
mx=np.r_[s,s[-2::-1]]*MW;isup=np.r_[np.ones(NM,bool),np.zeros(NM-1,bool)]
MD_up=[.0006,.0,.0011,.0026,.0047];MD_lo=[.0006,.0,.0014,.0031,.0055]
MR=[]
for r in range(5):
    ids=[]
    for i,x in enumerate(mx):
        u=x/MW;z0=mline(x)
        g=np.sqrt(max(1-u**2,0))                  # vertical thickness fades to the corner
        ddx=[0,0,.0008,.0021,.0040][r]*u**3
        dz=(MD_up if isup[i] else MD_lo)[r]*(g if r>1 else 1)*(1 if isup[i] else -1)
        if i==NM-1: dz=0
        if r==0: dz=dz*(0 if i==NM-1 else 1)
        X=x+ddx;Z=z0+dz
        y=f([X],[Z])[0]
        if r==1: y=y+.0002+.0004*u**2
        if r==0: y=y+.0024;X=x*.97
        if r==2: y=y-.00035*(1-u**4)
        ids.append(add((0 if x==0 else X,y,Z),('mouth',r,i,bool(isup[i]))))
    MR.append(ids)
for r in range(4):
    a,b=MR[r],MR[r+1]
    for i in range(len(a)-1): faces.append((a[i],a[i+1],b[i+1],b[i]))
# border from the side part
bord=[add(SV[v],('bord',int(v))) for v in ch]
# forehead border: from the temple up to the centre
_e=SV[ch[-1]];top=np.array([[_e[0],_e[2]],[.0490,.908],[.0462,.917],[.0410,.9255],[.0340,.9325],[.0245,.9378],[.0125,.9405],[0,.9412]])
tc=curve(top,16)[1:]
topi=[]
for x,z in tc: topi.append(add((max(x,0) if x>1e-6 else 0,f([x],[z])[0],z),('top',)))
verts[topi[-1]][0]=0
# centre line pieces: chin -> mouth bottom ; mouth top -> forehead
def cen(z0,z1,zs): return [add((0,f([0],[z])[0],z),('skin',)) for z in zs if z0+.0008<z<z1-.0008]
noseq=sorted(set(Q[Q[:,0]<4e-4][:,2].round(4)))
def merge(zs,h):
    out=[]
    for z in zs:
        if not out or z-out[-1]>h: out.append(z)
    return out
zb=verts[MR[4][-1]][2];zt=verts[MR[4][0]][2];zc=verts[bord[0]][2]
c1=cen(zc,zb,np.linspace(zc,zb,5)[1:-1])
zsn=merge(sorted(list(np.r_[[z for z in noseq if zt+.001<z<.862],.8540,.8526,.8507,.8467])),.0011)
c2=cen(zt,.9412,zsn+list(np.linspace(max(zsn)+.0035,.9375,17)))
# outer polygon (ccw in x,z): chin centre -> border -> top -> centre down -> mouth upper half ring reversed... 
poly=bord+topi+c2[::-1]+MR[4]+c1[::-1]
from matplotlib.path import Path as MP
A=np.array(verts)
PP=MP(A[poly][:,[0,2]])
eyep=MP(A[ER_ids[-1]][:,[0,2]])
# interior points: original front verts first, then a relaxed fill
fixed=A[poly+ER_ids[-1]][:,[0,2]]
pts=[]
def ok(p,h):
    if not PP.contains_point(p) or eyep.contains_point(p): return False
    if np.min(np.hypot(*(fixed-p).T))<h*.72: return False
    return not pts or np.min(np.hypot(*(np.array(pts)-p).T))>=h
def h_at(x,z):
    h=.0043
    h=min(h,.0012+.32*np.hypot(x,z-.8533))                   # nose
    h=min(h,.0022+.30*np.hypot(max(x-MW,0),z-MZ))            # mouth
    if z>.905: h=min(.0058,h+ (z-.905)*.1)
    return max(h,.0013)
rng=np.random.default_rng(4)
cand=[p for p in Q[:,[0,2]] if p[0]>.0008]
gx,gz=np.meshgrid(np.arange(.0009,.0530,.0009),np.arange(.8187,.942,.0009));gr=np.c_[gx.ravel(),gz.ravel()];rng.shuffle(gr)
for p in cand:
    if np.hypot(p[0],p[1]-.8533)<.011 and ok(p,.8*h_at(*p)): pts.append(p)
nn=len(pts)
for p in gr:
    if ok(p,h_at(*p)): pts.append(p)
pts=np.array(pts)
# lloyd-ish relaxation of the fill
from scipy.spatial import Delaunay
for _ in range(25):
    al=np.vstack([fixed,pts]);tr=Delaunay(al);nb=[set() for _ in al]
    for t in tr.simplices:
        for a in t: nb[a].update(t)
    new=pts.copy()
    for i in range(nn,len(pts)):
        j=i+len(fixed);ns=[q for q in nb[j] if q!=j];m=al[ns].mean(0);p=.5*pts[i]+.5*m
        if PP.contains_point(p,radius=-1e-5) and not eyep.contains_point(p): new[i]=p
    pts=new
inn=[add((x,f([x],[z])[0],z),('skin',)) for x,z in pts]
A=np.array(verts)
use=poly+ER_ids[-1]+inn;mp={v:i for i,v in enumerate(use)}
ed=[(mp[a],mp[b]) for a,b in zip(poly,poly[1:]+poly[:1])]+[(mp[a],mp[b]) for a,b in zip(ER_ids[-1],ER_ids[-1][1:]+ER_ids[-1][:1])]
ov,oe,of,orv,_,_=delaunay_2d_cdt([Vector(p*1000) for p in A[use][:,[0,2]]],ed,[],0,1e-7)
assert len(ov)==len(use),(len(ov),len(use))
back={i:o[0] for i,o in enumerate(orv)}
nt=0
for t in of:
    t=[use[back[i]] for i in t];c=A[t][:,[0,2]].mean(0)
    if PP.contains_point(c) and not eyep.contains_point(c): faces.append(tuple(t));nt+=1
print('front verts',len(verts),'faces',len(faces),'cdt tris',nt)
# orient to -y (outside); ring0->ring1 faces look the other way by construction, so orient per zone
A=np.array(verts);FX=[]
for fa in faces:
    P=A[list(fa)];nv=np.cross(P-P[0],np.roll(P,-1,0)-P[0]).sum(0)
    rs={tag[v][1] for v in fa if tag[v][0] in('eye','mouth')}
    if {0,1}==rs: FX.append((fa,'rim'));continue
    FX.append((fa if nv[1]<0 else fa[::-1],'f'))
# rims follow the winding of their neighbour ring
ed={}
for fa,t in FX:
    if t=='f':
        for a,b in zip(fa,fa[1:]+fa[:1]): ed[(a,b)]=1
FA=[]
for fa,t in FX:
    if t=='rim':
        if any((a,b) in ed for a,b in zip(fa,fa[1:]+fa[:1])): fa=fa[::-1]
    FA.append(fa)
print("lid depth: ball vs face",[(round(float(ball_y(x,z)),4),round(float(f([x],[z])[0]),4)) for x,z in eye[::4]])
pickle.dump(dict(A=A,FA=FA,tag=tag,ER=ER_ids,MR=MR,SV=SV,SF=SF,SI=SI,NU=NU,NL=NL,NM=NM,eye=eye,EC=EC,ERad=ER,D2=D2,sm=sm,S=S,MW=MW,MZ=MZ),open('head2.pkl','wb'))
