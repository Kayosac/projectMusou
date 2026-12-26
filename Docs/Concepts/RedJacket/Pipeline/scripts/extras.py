import sys;sys.path.insert(0,'__WORK__')
from base import *;from ras import *
import numpy as np,pickle,cv2
from mathutils import Vector
from mathutils.bvhtree import BVHTree
B=pickle.load(open('body1.pkl','rb'));H=pickle.load(open('head4.pkl','rb'))
OV,OF,OUV,isl,cid=load()
bvh=lambda o:BVHTree.FromPolygons([tuple(v) for v in o['V']],o['F'])
bb,bh=bvh(B['body']),bvh(B['hair']);sk=H['parts'][0];bs=BVHTree.FromPolygons([tuple(v) for v in sk[1]],sk[2])
nrm=lambda v:np.asarray(v,float)/np.linalg.norm(v)
# swatches live where the old face island used to be (px of 1024)
def sw(cx,cy): return np.array([(cx+.5)/1024,1-(cy+.5)/1024])
SW=dict(silver=sw(168,16),dark=sw(200,16),yellow=sw(826,16),black=sw(858,16))
PET=(13,73,60,60)                     # petal rectangle x,y,w,h
parts=[]                               # name, V, F, UV, target mesh, bind hint
def frame(n,up=(0,0,1)):
    n=nrm(n);r=nrm(np.cross(up,n));return r,np.cross(n,r),n
def put(name,V,F,uv,mesh): parts.append(dict(name=name,V=np.array(V),F=[tuple(map(int,f)) for f in F],UV=uv,mesh=mesh))
def flat(F,c): return [np.repeat(SW[c][None],len(f),0) for f in F]
def fixw(V,F):
    import bmesh
    bm=bmesh.new();vs=[bm.verts.new(v) for v in V];fs=[bm.faces.new([vs[i] for i in f]) for f in F];bmesh.ops.recalc_face_normals(bm,faces=fs);bm.verts.index_update()
    return [tuple(v.index for v in f.verts) for f in fs]
# ---- flower
q=np.where(np.isin(isl,[46,136]))[0];FN=fnormals(OV,[OF[i] for i in q]);PP=OV[sorted({v for i in q for v in OF[i]})]
c=PP.mean(0);U,S,Vt=np.linalg.svd(PP-c);n=Vt[2];n=n if n[1]<0 else -n
h=bb.ray_cast(Vector(c+n*.03),Vector(-n));base=np.array(h[0]) if h[0] is not None else c
print('flower',c.round(4),n.round(2),'surface',base.round(4),'r',np.linalg.norm(PP-c,axis=1).max())
c=base+n*.0016
r,u,n=frame(n);V=[];F=[];UVs=[];nu_,nw=7,7
for k in range(5):
    a=np.radians(90+72*k);d=np.cos(a)*r+np.sin(a)*u;t=np.cross(n,d);b0=len(V)
    for side in(0,1):
        for i in range(nu_):
            s=i/(nu_-1)
            for j in range(nw):
                w=(j/(nw-1))*2-1;L=.0158
                wid=.0086*np.sqrt(np.clip(1-((s-.60)/.62)**2,0,1)) if s>.6 else .0030+.0056*np.sin(np.pi/2*s/.6)
                R=.0012+s*L*(1-.16*w*w*s)
                z=.0008+.0052*s**1.6-.0024*s**4+.0019*(w*w)*s*(1-.2*s)+.0004*(k%2)
                R=.0012+s*L*(1-.10*(w*w)*s);V.append(c+d*R+t*wid*w*.98+n*(z-(.0006 if side else 0)))
    id=lambda sd,i,j:b0+sd*nu_*nw+i*nw+j
    uvp=lambda i,j:np.array([(PET[0]+2+(PET[2]-4)*j/(nw-1))/1024,1-(PET[1]+2+(PET[3]-4)*i/(nu_-1))/1024])
    for i in range(nu_-1):
        for j in range(nw-1):
            F.append((id(0,i,j),id(0,i,j+1),id(0,i+1,j+1),id(0,i+1,j)));UVs.append(np.array([uvp(i,j),uvp(i,j+1),uvp(i+1,j+1),uvp(i+1,j)]))
            F.append((id(1,i,j),id(1,i+1,j),id(1,i+1,j+1),id(1,i,j+1)));UVs.append(np.array([uvp(i,j),uvp(i+1,j),uvp(i+1,j+1),uvp(i,j+1)]))
    rim=[(0,j) for j in range(nw)]+[(i,nw-1) for i in range(1,nu_)]+[(nu_-1,j) for j in range(nw-2,-1,-1)]+[(i,0) for i in range(nu_-2,0,-1)]
    for x,y in zip(rim,rim[1:]+rim[:1]): F.append((id(0,*y),id(0,*x),id(1,*x),id(1,*y)));UVs.append(np.array([uvp(*y),uvp(*x),uvp(*x),uvp(*y)]))
# winding of petals: top must look along n
P=np.array(V);fl=[]
for f,uv in zip(F,UVs): fl.append((f,uv))
nv=np.cross(P[F[0][1]]-P[F[0][0]],P[F[0][2]]-P[F[0][0]])
if nv@n<0: fl=[(f[::-1],uv[::-1]) for f,uv in fl]
put('flower',P,[f for f,_ in fl],[uv for _,uv in fl],'body')
def dome(c,n,R,Hh,seg=10,rings=3):
    r,u,n=frame(n);V=[];F=[]
    for i in range(rings):
        t=i/rings*np.pi/2
        for k in range(seg): a=2*np.pi*k/seg;V.append(c+np.cos(t)*R*(np.cos(a)*r+np.sin(a)*u)+n*np.sin(t)*Hh)
    V.append(c+n*Hh)
    for i in range(rings-1):
        for k in range(seg): F.append((i*seg+k,i*seg+(k+1)%seg,(i+1)*seg+(k+1)%seg,(i+1)*seg+k))
    for k in range(seg): F.append(((rings-1)*seg+k,(rings-1)*seg+(k+1)%seg,rings*seg))
    return np.array(V),F
V,F=dome(c+n*.0012,n,.0034,.0022,10,3);put('flower_c',V,F,flat(F,'yellow'),'body')
for k in range(9):
    a=2*np.pi*k/9;V,F=dome(c+n*.0030+(np.cos(a)*r+np.sin(a)*u)*.0033,nrm(n+.6*(np.cos(a)*r+np.sin(a)*u)),.00085,.0013,6,2);put('flower_s',V,F,flat(F,'yellow'),'body')
# ---- studs
def onsurf(p,bv=bb,push=0.):
    q,nn,i,dd=bv.find_nearest(Vector(p));return np.array(q),np.array(nn)
for p in((-.0651,-.0668,.771),(-.0612,-.0418,.8027),(.0652,-.0430,.8072)):
    q,nn=onsurf(p);nn=nn if nn@(np.array(p)-[0,.02,.76])>0 else -nn
    V,F=dome(q-nn*.0002,nn,.0031,.0017,12,3);put('stud',V,F,flat(F,'silver'),'body')
# ---- zip teeth along the painted zips
d=np.load('ras4k.npz');id_,b_,T_,src_=d['id'],d['b'],d['T'],d['src']
im=cv2.cvtColor(cv2.imread('up_base.png'),cv2.COLOR_BGR2RGB).astype(int)
ii=np.where(id_>=0,isl[src_[np.maximum(id_,0)]],-1);m,PV=interp(id_,b_,T_,OV);PM=np.zeros((4096,4096,3),np.float32);PM[m]=PV
def zipline(ids,lo,hi,axis,nb=14):
    q=(im.min(2)>95)&np.isin(ii,ids);p=PM[q];p=p[np.all((p>lo)&(p<hi),1)]
    t=p[:,axis];e=np.linspace(np.percentile(t,.5),np.percentile(t,99.5),nb+1);return np.array([np.median(p[(t>=e[k])&(t<=e[k+1])],0) for k in range(nb) if ((t>=e[k])&(t<=e[k+1])).sum()>8])
def teeth(line,pitch,wd,ln,ht,stag):
    from scipy.interpolate import splprep,splev
    tck,_=splprep(line.T,s=len(line)*2.5e-7,k=3);c=np.array(splev(np.linspace(0,1,600),tck)).T
    L=np.r_[0,np.cumsum(np.linalg.norm(np.diff(c,axis=0),axis=1))];N=int(L[-1]/pitch);V=[];F=[]
    for k in range(N):
        s=(k+.5)*pitch;p=np.array([np.interp(s,L,c[:,j]) for j in range(3)]);p2=np.array([np.interp(s+.001,L,c[:,j]) for j in range(3)])
        q,nn=onsurf(p);
        if nn[1]>0: nn=-nn
        h_=bb.ray_cast(Vector(p+nn*.012),Vector(-nn),.02)
        if h_[0] is not None: q=np.array(h_[0]);n2=np.array(h_[1]);nn=n2 if n2@nn>0 else -n2
        t=nrm((p2-p)-((p2-p)@nn)*nn);x=np.cross(nn,t);o=q+x*(stag if k%2 else -stag);b=len(V)
        for z,sc in((-.0003,1.),(ht,.72)):
            for (a1,a2) in((-1,-1),(1,-1),(1,1),(-1,1)): V.append(o+x*a1*wd/2*sc+t*a2*ln/2*sc+nn*z)
        F+= [(b+4,b+5,b+6,b+7)]+[(b+j,b+(j+1)%4,b+4+(j+1)%4,b+4+j) for j in range(4)]
    return np.array(V),fixw(V,F),L[-1],N
z1=zipline([43,41,42,44],(-1,-1,.690),(1,1,.766),2,16);print('zip1',z1[[0,-1]].round(4))
V,F,L_,N=teeth(z1,.0021,.0036,.0011,.0010,.00035);print(L_,N);put('zip',V,F,flat(F,'silver'),'body')
z2=zipline([40],(.054,-1,.692),(.076,1,.7235),2,8);z2=z2[np.argsort(z2[:,2])];print('zip2',z2[[0,-1]].round(4))
V,F,L_,N=teeth(z2,.0019,.0027,.0010,.0008,.0003);print(L_,N);put('zip2',V,F,flat(F,'silver'),'body')
# ---- belt buckle: double square frame, bent with the belt
def box(c,h,R=np.eye(3)):
    V=[c+R@(np.array(s)*h) for s in((-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1))];F=[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)];return np.array(V),fixw(V,F)
zc=.6408;hx=.0165;hz=.0128
def by(x,z):
    h=bb.ray_cast(Vector((x,-.2,z)),Vector((0,1,0)));return h[0].y
yb=np.polyfit(np.linspace(-.02,.02,15),[min(by(x,zc),by(x,zc+.006),by(x,zc-.006)) for x in np.linspace(-.02,.02,15)],2)
Y=lambda x:np.polyval(yb,x)
def ring2(cx,cz,hw,hh,rad,wd,th):
    """flat rounded frame that follows the belt"""
    P=[]
    for qx,qz,a0 in((1,1,0),(-1,1,90),(-1,-1,180),(1,-1,270)):
        for k in range(4):
            a=np.radians(a0+30*k);P.append((qx*(hw-rad)+np.cos(a)*rad,qz*(hh-rad)+np.sin(a)*rad,np.cos(a),np.sin(a)))
    V=[];F=[];m_=len(P)
    for x,z,nx,nz in P:
        for o,l in((0,0),(0,.75),(.25,1),(.75,1),(1,.75),(1,0)): X=cx+x-nx*wd*o;V.append((X,Y(X)-.0002-th*l,cz+z-nz*wd*o))
    for i in range(m_):
        for k in range(5): a,b_=6*i+k,6*i+k+1;c_=((i+1)%m_)*6;F.append((a,b_,c_+k+1,c_+k))
    V=np.array(V);return V,fixw(V,F)
for cx in(-.0079,.0079):
    V,F=ring2(cx,zc,.0074,.0116,.0030,.0024,.0024);put('buckle',V,F,flat(F,'silver'),'body')
V,F=box(np.array([0,Y(0)-.0014,zc]),np.array([.0030,.0014,.0022]));put('buckle',V,F,flat(F,'silver'),'body')
# ---- knuckle studs from the painted dots
from scipy import ndimage as ni
qh=(im.min(2)>150)&(im.max(2)-im.min(2)<26)&np.isin(ii,[111,74,3,67]);lb_,n_=ni.label(cv2.dilate(qh.astype(np.uint8),np.ones((5,5))))
hs=[]
for k in range(1,n_+1):
    w=(lb_==k)&qh
    if w.sum()<60: continue
    hs.append((w.sum(),PM[w].mean(0)))
lefts=[p for c,p in sorted(hs,key=lambda t:-t[0]) if p[0]>0 and .395<p[0]<.440][:4];rights=[p for c,p in sorted(hs,key=lambda t:-t[0]) if p[0]<0 and -.440<p[0]<-.395][:4]
print('knuckles',np.round(lefts,3).tolist(),np.round(rights,3).tolist())
best=lefts if len(lefts)>=len(rights) else [p*[-1,1,1] for p in rights]
for p in best:
    for sx in(1,-1):
        q_,nn_=onsurf(p*np.array([sx,1,1]));nn_=nn_ if nn_[2]>0 else -nn_
        V,F=dome(q_-nn_*.0002,nn_,.0019,.0012,9,2);put('knuckle',V,F,flat(F,'silver'),'body')
# ---- crossed hair pins
pc=np.array([.0465,-.0475,.9355]);q,nn=onsurf(pc,bh);nn=nn if nn@(pc-[0,0,.92])>0 else -nn
rr,uu,nn=frame(nn);print('pin',q.round(4),nn.round(2))
def tube(path,rad,seg=6,closed=False):
    P=np.array(path);n_=len(P);V=[];F=[]
    for i in range(n_):
        t=nrm(P[(i+1)%n_ if closed else min(i+1,n_-1)]-P[(i-1)%n_ if closed else max(i-1,0)]);a=nrm(np.cross(t,nn if abs(t@nn)<.9 else rr));b=np.cross(t,a)
        for k in range(seg): V.append(P[i]+rad*(np.cos(2*np.pi*k/seg)*a+np.sin(2*np.pi*k/seg)*b))
    for i in range(n_ if closed else n_-1):
        for k in range(seg): F.append((i*seg+k,i*seg+(k+1)%seg,((i+1)%n_)*seg+(k+1)%seg,((i+1)%n_)*seg+k))
    if not closed: F.append(tuple(range(seg)));F.append(tuple((n_-1)*seg+k for k in range(seg)))
    return np.array(V),fixw(V,F)
def pin(center,deg,L,gap,lift):
    a=np.radians(deg);d=np.cos(a)*rr+np.sin(a)*uu;x=np.cross(nn,d);path=[]
    ts=np.linspace(-L/2,L/2,11)
    pts=[center+d*t+x*gap/2 for t in ts]+[center+d*(L/2+gap/2)]+[center+d*t-x*gap/2 for t in ts[::-1]]
    raw=[]
    for p in pts:
        h=bh.ray_cast(Vector(p+nn*.03),Vector(-nn));raw.append((np.array(h[0])-p)@nn if h[0] is not None and h[3]<.055 else -.004)
    raw=np.convolve(np.pad(raw,2,'edge'),np.ones(5)/5,'valid')
    return [p+nn*(z+lift) for p,z in zip(pts,raw)]
for deg,lift,off in((-7,.0026,(.0004,.0004)),(70,.0012,(0,0))):
    V,F=tube(pin(q+rr*off[0]+uu*off[1],deg,.0265,.0030,lift),.00095,6);put('hairpin',V,F,flat(F,'silver'),'hair')
# ---- red under-layer: strands behind the fringe on her right side, as on the sheet
face_y=lambda x,z:(lambda h:h[0].y if h[0] is not None else 0.)(bs.ray_cast(Vector((x,-.2,z)),Vector((0,1,0))))
def behind(x,z):
    """depth just behind the fringe at x,z (backmost of the first pair of hits around)"""
    r=[]
    for dx in(-.004,0,.004):
        for dz in(-.003,.003,.008):
            o=Vector((x+dx,-.2,z+dz));h=bh.ray_cast(o,Vector((0,1,0)))
            if h[0] is None: continue
            h2=bh.ray_cast(Vector((h[0].x,h[0].y+.0004,h[0].z)),Vector((0,1,0)))
            r.append(h2[0].y if h2[0] is not None and h2[0].y-h[0].y<.012 else h[0].y+.004)
    return np.median(r) if r else None
def back_of_fringe(x,z):
    """how far back the fringe reaches around x,z (None where there is no fringe)"""
    r=[]
    for dx in(-.009,-.006,-.003,0,.003,.006,.009):
        for dz in(-.006,-.003,0,.003,.007,.011):
            h=bh.ray_cast(Vector((x+dx,-.2,z+dz)),Vector((0,1,0)))
            if h[0] is None or h[0].y>-.030: continue
            y=h[0].y;h2=bh.ray_cast(Vector((h[0].x,y+.0004,h[0].z)),Vector((0,1,0)))
            if h2[0] is not None and h2[0].y-y<.022 and h2[0].y<-.022: y=h2[0].y
            r.append(y)
    return max(r) if len(r)>3 else np.nan
def strand(P,wd,th):
    from scipy.interpolate import splprep,splev
    n_=13;tck,_=splprep(np.array(P,float).T,s=0,k=2);xz=np.array(splev(np.linspace(0,1,n_),tck)).T
    env=np.array([back_of_fringe(x,z) for x,z in xz]);ix=np.arange(n_);ok=~np.isnan(env);env=np.interp(ix,ix[ok],env[ok])
    k2=np.polyfit(ix,env,2);yv=np.polyval(k2,ix);yv+=max((env-yv).max(),0)+th*.5+.0008
    print('strand',P[-1],'y',yv.min().round(4),yv.max().round(4))
    C=np.c_[xz[:,0],yv,xz[:,1]];V=[];F=[];sg=8
    for i in range(n_):
        t=i/(n_-1);d=nrm(C[min(i+1,n_-1)]-C[max(i-1,0)]);side=nrm(np.cross(d,[0,1,0]));fr=np.cross(side,d)
        w=wd*(np.sin(np.pi*min(.30+.70*t,1))**.75 if t<1 else 0)+.00005;h_=th*(1-t)**.6+.00005
        for k in range(sg): a=2*np.pi*k/sg;V.append(C[i]+side*np.cos(a)*w/2+fr*np.sin(a)*h_/2)
    for i in range(n_-1):
        for k in range(sg): F.append((i*sg+k,i*sg+(k+1)%sg,(i+1)*sg+(k+1)%sg,(i+1)*sg+k))
    F.append(tuple(range(sg)));F.append(tuple((n_-1)*sg+k for k in range(sg)));return np.array(V),fixw(V,F)
for P,wd in(([(-.042,.932),(-.060,.905),(-.069,.880)],.013),([(-.040,.926),(-.055,.896),(-.061,.866)],.013),([(-.036,.920),(-.046,.888),(-.050,.857)],.013),([(-.031,.918),(-.037,.885),(-.036,.853)],.012),([(-.024,.922),(-.028,.893),(-.0235,.862)],.011),([(-.008,.930),(-.014,.908),(-.0095,.888)],.010)):
    V,F=strand(P,wd,.0050);put('under',V,F,flat(F,'black'),'hair')
# ---- piercings on her left ear
ev=np.array([i for i,v in enumerate(sk[1]) if v[0]>.0405 and v[1]>-.0195 and .8745<v[2]<.914]);E=sk[1][ev]
ec=np.array([E[:,0].mean(),-.0075,.8966]);ang=np.degrees(np.arctan2(E[:,2]-ec[2],E[:,1]-ec[1]));rad=np.hypot(E[:,1]-ec[1],E[:,2]-ec[2])
U,S,Vt=np.linalg.svd(E-E.mean(0));en=Vt[2];en=en if en[0]>0 else -en
for a0 in(108,86,62):
    k=np.where(np.abs(ang-a0)<9)[0];k=k[np.argmax(rad[k])];p=E[k];o=nrm([0,p[1]-ec[1],p[2]-ec[2]]);o=nrm(o-(o@en)*en)
    cc=p-o*.0008;R=.0029;pth=[cc+R*(np.cos(t)*o+np.sin(t)*en) for t in np.linspace(0,2*np.pi,14,endpoint=False)]
    V,F=tube(pth,.00068,6,True);put('hoop',V,F,flat(F,'silver'),'face')
lb=E[np.argsort(E[:,2])[:14]].mean(0);h=bs.ray_cast(Vector(lb+en*.02+[0,0,.0022]),Vector(-en));p=np.array(h[0]);V,F=dome(p-en*.0002,en,.0017,.0016,10,3);put('earstud',V,F,flat(F,'silver'),'face')
pickle.dump(dict(parts=parts,SW=SW,PET=PET,flower=(c,n),pin=q,zips=(z1,z2)),open('extras.pkl','wb'))
print(sum(len(p['F']) for p in parts))
