import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from collections import defaultdict
B=pickle.load(open('body1.pkl','rb'));H=pickle.load(open('head4.pkl','rb'))
bvh=lambda o:BVHTree.FromPolygons([tuple(v) for v in o['V']],o['F'])
bb=bvh(B['body']);_h=B['hair'];bh=BVHTree.FromPolygons([tuple(v) for v in _h['V']],[f for f,i in zip(_h['F'],_h['isl']) if i!=32]);sk=H['parts'][0];bs=BVHTree.FromPolygons([tuple(v) for v in sk[1]],sk[2])
nrm=lambda v:np.asarray(v,float)/np.linalg.norm(v)
# colour swatches in the corner where the old face used to be (px of 4096)
SWN=['slate','slate2','pad','teal','teal2','pink','pink2','white','gloss','band','band2','ring']
SW={n:np.array([(1300+70*(k%4)+35)/4096,1-(3585+70*(k//4)+35)/4096]) for k,n in enumerate(SWN)}
parts=[]
def fixw(V,F):
    import bmesh
    bm=bmesh.new();vs=[bm.verts.new(v) for v in V];fs=[bm.faces.new([vs[i] for i in f]) for f in F];bmesh.ops.recalc_face_normals(bm,faces=fs);bm.verts.index_update()
    return [tuple(v.index for v in f.verts) for f in fs]
def put(name,V,F,c,mesh='body',fix=True):
    V=np.array(V,float);F=[tuple(map(int,f)) for f in F];F=fixw(V,F) if fix else F
    if not isinstance(c,list): c=[c]*len(F)
    parts.append(dict(name=name,V=V,F=F,UV=[np.repeat(SW[k][None],len(f),0) for f,k in zip(F,c)],mesh=mesh))
def tube(P,R,seg=8,cap=True,flat=1.):
    """swept tube along P with radii R"""
    P=np.array(P,float);R=np.broadcast_to(R,len(P));V=[];F=[];up=np.array([0,1.,0])
    for i in range(len(P)):
        t=nrm(P[min(i+1,len(P)-1)]-P[max(i-1,0)]);a=nrm(np.cross(t,up));b=np.cross(a,t)
        for k in range(seg): w=2*np.pi*k/seg;V.append(P[i]+R[i]*(np.cos(w)*a+flat*np.sin(w)*b))
    for i in range(len(P)-1):
        for k in range(seg): F.append((i*seg+k,i*seg+(k+1)%seg,(i+1)*seg+(k+1)%seg,(i+1)*seg+k))
    if cap:
        for i in(0,len(P)-1): V.append(P[i]);c=len(V)-1;[F.append((i*seg+k,i*seg+(k+1)%seg,c)) for k in range(seg)]
    return V,F
def frame(n,up=(0,0,1)):
    n=nrm(n);r=nrm(np.cross(up,n));return r,np.cross(n,r),n
def dome(c,n,R,Hh,seg=16,rings=4,sq=1.):
    r,u,n=frame(n);V=[];F=[]
    for i in range(rings):
        t=i/rings*np.pi/2
        for k in range(seg): a=2*np.pi*k/seg;V.append(c+np.cos(t)*R*(np.cos(a)*r+sq*np.sin(a)*u)+n*np.sin(t)*Hh)
    V.append(c+n*Hh)
    for i in range(rings-1):
        for k in range(seg): F.append((i*seg+k,i*seg+(k+1)%seg,(i+1)*seg+(k+1)%seg,(i+1)*seg+k))
    for k in range(seg): F.append(((rings-1)*seg+k,(rings-1)*seg+(k+1)%seg,rings*seg))
    return np.array(V),F
# ---------------------------------------------------------------- shoe buckles: pink button in a dark ring
for sx in(1,-1):
    c=np.array([sx*.0277,-.0835,.0412]);h=bb.ray_cast(Vector(c+[0,-.03,.006]),Vector((0,1,-.12)).normalized());p=np.array(h[0]) if h[0] is not None else c
    n=nrm((0,-1,.22));p=np.array([c[0],min(p[1],-.079),c[2]])
    r,u,n=frame(n);ring=[p+n*.0004+.0062*(np.cos(a)*r+np.sin(a)*u) for a in 2*np.pi*np.arange(18)/18]
    V=[];F=[]
    for k in range(18):
        d=nrm(ring[k]-p-n*.0004)
        for w in 2*np.pi*np.arange(6)/6: V.append(ring[k]+.0012*(np.cos(w)*d+np.sin(w)*n))
    for k in range(18):
        for j in range(6): F.append((k*6+j,k*6+(j+1)%6,((k+1)%18)*6+(j+1)%6,((k+1)%18)*6+j))
    put(f'buckle_{"L" if sx>0 else "R"}',V,F,'ring');V,F=dome(p-n*.0004,n,.0058,.0030,18,4);put(f'buckle_{"L" if sx>0 else "R"}',V,F,'pink')
# ---------------------------------------------------------------- headset
CC=np.array([.0632,-.0450,.8628]);CR=np.array([.0172,.0255,.0258])
def cup(d,off=0.):
    d=np.asarray(d,float);t=max(d[2],0);s=1-.20*t**1.6
    p=d*CR*[s,s,1];g=nrm(d/CR);return CC+p+g*off
def sph(NA,NB): 
    D=[(0,0,-1.)]
    for i in range(1,NB):
        e=-np.pi/2+np.pi*i/NB
        for k in range(NA): a=2*np.pi*k/NA;D.append((np.cos(e)*np.cos(a),np.cos(e)*np.sin(a),np.sin(e)))
    D.append((0,0,1.));F=[]
    for k in range(NA): F.append((0,1+(k+1)%NA,1+k));F.append((len(D)-1,1+(NB-2)*NA+k,1+(NB-2)*NA+(k+1)%NA))
    for i in range(NB-2):
        for k in range(NA): F.append((1+i*NA+k,1+i*NA+(k+1)%NA,1+(i+1)*NA+(k+1)%NA,1+(i+1)*NA+k))
    return D,F
def mir(V,sx): return np.array(V)*[sx,1,1]
D,F0=sph(20,11)
d0=nrm((.66,-.75,-.06));r0,u0,_=frame(d0);DA,DB=.60,.93            # half size of the drop in angles
def drop(t): return DA*np.sin(t)*np.abs(np.sin(t/2))**1.15*1.18,DB*np.cos(t)-.05
for sx in(1,-1):
    sd='L' if sx>0 else 'R'
    put('headset',mir([cup(d) for d in D],sx),F0,'slate')
    # pad ring towards the ear
    V=[];F=[];n=20
    for k in range(n):
        a=2*np.pi*k/n
        for w in 2*np.pi*np.arange(6)/6: rr=.0178+.0052*np.cos(w);V.append((.0520-.0058*np.sin(w),CC[1]+rr*np.cos(a),CC[2]+rr*np.sin(a)*1.02))
    for k in range(n):
        for j in range(6): F.append((k*6+j,k*6+(j+1)%6,((k+1)%n)*6+(j+1)%6,((k+1)%n)*6+j))
    put('headset',mir(V,sx),F,'pad')
    # teal drop: rim, bevel, face
    NT=26;rows=[(1.10,.0002),(1.08,.0014),(1.00,.0017),(.95,.0010),(.62,.0015),(.30,.0018)];V=[];F=[];C=[]
    cv=-.30
    for s,off in rows:
        for k in range(NT):
            t=2*np.pi*(k+.0)/NT;x,y=drop(t);y=cv+(y-cv)*s;x*=s
            V.append(cup(nrm(d0*np.cos(np.hypot(x,y))+(r0*x+u0*y)*np.sinc(np.hypot(x,y)/np.pi)),off))
    V.append(cup(nrm(d0*np.cos(abs(cv))+u0*np.sin(cv)),.0018))
    for i in range(len(rows)-1):
        for k in range(NT): F.append((i*NT+k,i*NT+(k+1)%NT,(i+1)*NT+(k+1)%NT,(i+1)*NT+k));C.append('slate2' if i<2 else 'teal2' if i<3 else 'teal')
    for k in range(NT): F.append(((len(rows)-1)*NT+k,(len(rows)-1)*NT+(k+1)%NT,len(rows)*NT));C.append('teal')
    F2=[f if (np.cross(V[f[1]]-V[f[0]],V[f[2]]-V[f[0]])@(np.mean([V[i] for i in f],0)-CC))>0 else f[::-1] for f in F]
    if sx<0: F2=[f[::-1] for f in F2]
    put('headset',mir(V,sx),F2,C,fix=False)
    # pink ball
    dp=nrm(d0*np.cos(.46)-u0*np.sin(.46));p=cup(dp,.0012);V,F=dome(p,nrm(dp/CR),.0070,.0038,14,4);put('headset',mir(V,sx),F,'pink')
    # highlights
    for a,b_,R1,R2,off in((-.12,.36,.0011,.0022,.0024),(-.20,.02,.0008,.0012,.0024),(-.13,-.30,.0016,.0010,.0052)):
        dd=nrm(d0+r0*a+u0*b_);p=cup(dd,off);V,F=dome(p,nrm(dd/CR),R1,.0003,10,1,R2/R1);put('headset',mir(V,sx),F,'gloss')
# band: over the hair, dark
zc=.885
def hair_r(th,y):
    d=np.array([np.sin(th),0,np.cos(th)]);o=np.array([0,y,zc])+d*.16;h=bh.ray_cast(Vector(o),Vector(-d))
    return .16-h[3] if h[0] is not None else .06
def ell(th,a=.0700,b=.0850): return 1/np.sqrt((np.sin(th)/a)**2+(np.cos(th)/b)**2)
from scipy.ndimage import gaussian_filter1d as g1
YB=-.0415;NB=39;TH=np.linspace(-np.radians(91),np.radians(91),NB)
prof=[(-1,0),(-.84,.74),(-.45,1.04),(.45,1.04),(.84,.74),(1,0),(.8,-.6),(-.8,-.6)]
hr=np.array([max(hair_r(t,y) for y in(YB-.006,YB-.003,YB,YB+.003,YB+.006)) if abs(t)<1.35 else 0 for t in TH])
R0=np.maximum(np.array([ell(t) for t in TH])-.0050,hr+.0004);R0=np.maximum(R0,g1(R0,2.2));R0=g1(R0,1.4)
V=[];F=[]
for i,t in enumerate(TH):
    e=np.array([np.sin(t),0,np.cos(t)]);w=.0068*(1-.18*abs(np.sin(t))**6);h=.0046
    for a,b_ in prof: V.append(np.array([0,YB+a*w,zc])+e*(R0[i]+h*(b_+.6)/1.66*1.0))
n=len(prof)
for i in range(NB-1):
    for k in range(n): F.append((i*n+k,i*n+(k+1)%n,(i+1)*n+(k+1)%n,(i+1)*n+k))
F+=[tuple(range(n)),tuple((NB-1)*n+k for k in range(n))]
put('headset',V,F,'slate')
print('band outer top',max(v[2] for v in V),'side',max(v[0] for v in V))
# white hair band right in front of it: lies on the hair, thins out to the sides
NH=45;TH2=np.linspace(-np.radians(78),np.radians(78),NH);ys=np.linspace(0,1,7);V=[];F=[]
YF=YB-.0066
G=np.zeros((NH,7))
for i,t in enumerate(TH2):
    q=1-(abs(t)/np.radians(78))**2.2;w=.0035+.0135*q
    for j,s in enumerate(ys): G[i,j]=hair_r(t,YF-w*s)
from scipy.ndimage import gaussian_filter
Gs=np.maximum(gaussian_filter(G,(1.5,.8)),G)
for i,t in enumerate(TH2):
    q=1-(abs(t)/np.radians(78))**2.2;w=.0035+.0135*q;e=np.array([np.sin(t),0,np.cos(t)])
    for j,s in enumerate(ys):
        lift=[.0030,.0030,.0030,.0028,.0025,.0018,-.0014][j]*min(1,.35+q);V.append(np.array([0,YF-w*s,zc])+e*(Gs[i,j]+lift))
for i in range(NH-1):
    for j in range(6): F.append((i*7+j,i*7+j+1,(i+1)*7+j+1,(i+1)*7+j))
F=[f if np.cross(V[f[1]]-V[f[0]],V[f[2]]-V[f[0]])@(V[f[0]]-np.array([0,V[f[0]][1],zc]))>0 else f[::-1] for f in F]
put('hairband',V,F,'white',fix=False)
# microphone: arm from her right cup to the mouth, clear of the cheek
from scipy.interpolate import splprep,splev
W=np.array([[-.0520,-.0650,.8560],[-.0495,-.0735,.8480],[-.0440,-.0810,.8395],[-.0360,-.0875,.8335],[-.0270,-.0925,.8305],[-.0190,-.0955,.8297]])
tck,_=splprep(W.T,s=0);P=np.array(splev(np.linspace(0,1,17),tck)).T
for p in P:
    q=bs.find_nearest(Vector(p));
print('mic to skin',min(bs.find_nearest(Vector(p))[3] for p in P[2:]).__round__(4))
V,F=tube(P,np.linspace(.0019,.00115,17),8);put('headset',V,F,'slate')
T=np.array(splev([.97,1.],tck)).T;d=nrm(T[1]-T[0]);C=[P[-1]+d*x for x in(-.0002,.0006,.0020,.0040,.0060,.0072,.0078)];V,F=tube(C,[.0010,.0017,.0021,.00215,.0020,.0013,.0004],10);put('headset',V,F,'pad')
V,F=dome(np.array([-.0560,-.0640,.8580]),nrm((-.35,-1,-.1)),.0042,.0030,14,3);put('headset',V,F,'slate2')
# ---------------------------------------------------------------- linings: the shader draws only the front side
OV,OF,OUV,isl,cid=load();N=vnormals(OV,OF)
def lining(name,ids,depth,zmax=None):
    q=[i for i in range(len(OF)) if isl[i] in ids and (zmax is None or OV[list(OF[i])][:,2].max()<zmax)]
    ec=defaultdict(int)
    for i in q:
        f=OF[i]
        for a,b in zip(f,f[1:]+f[:1]): ec[(min(a,b),max(a,b))]+=1
    open_=[k for k,c in ec.items() if c==1]
    V,F,u=compact(OV,[OF[i] for i in q]);mp={v:i for i,v in enumerate(u)};low={mp[v] for k in open_ for v in k}
    from scipy.spatial import cKDTree
    # free hem only: an open edge that nobody else continues
    allc=defaultdict(int)
    for f in OF:
        for a,b in zip(f,f[1:]+f[:1]): allc[(min(a,b),max(a,b))]+=1
    hem=np.array([OV[v] for k in open_ if allc[k]==1 for v in k]);d=cKDTree(hem).query(V)[0] if len(hem) else np.full(len(V),1.)
    V=V-N[u]*(depth*np.clip(d/.02,.04,1))[:,None]
    parts.append(dict(name=name,V=V,F=[f[::-1] for f in F],UV=[OUV[i][::-1].copy() for i in q],mesh='body'));print(name,len(F))
lining('lining_skirt',[75,143],.0035,.52);lining('lining_cuff',[113,124],.0012)
pickle.dump(dict(parts=parts,SW=SW),open('extras.pkl','wb'))
print('tris',{m:sum(len(f)-2 for p in parts if p['mesh']==m for f in p['F']) for m in('body','hair','face')},sum(len(f)-2 for p in parts if p['name'] in('headset','hairband') for f in p['F']))
