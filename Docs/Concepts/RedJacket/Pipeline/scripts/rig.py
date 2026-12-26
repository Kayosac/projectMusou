"""skeleton + weights. unit space (height 1), scaled by SC when the armature is written"""
import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from collections import defaultdict
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from mathutils import Vector,Matrix
from mathutils.bvhtree import BVHTree
from char import SC
M=pickle.load(open('mesh.pkl','rb'));H4=pickle.load(open('head4.pkl','rb'))
B=M['Body'];part=np.array([int(p) if p.isdigit() else -1 for p in B['part']]);BV=B['V']
_,_,_,isl,cid=load();i2c={i:cid[isl==i][0] for i in range(184)}
fc=np.array([i2c[p] if p>=0 else -1 for p in part])
vc=np.full(len(BV),-1);vi=np.full(len(BV),-1)
for f,c,p in zip(B['F'],fc,part):
    for v in f: vc[v]=c;vi[v]=p
# ---- fingers from the hand mesh (her left, x>0)
hand=BV[vc==19]
def ring_c(x,y,h=.0065):
    q=hand[(np.abs(hand[:,0]-x)<.0055)&(np.abs(hand[:,1]-y)<h)];return np.array([x,(q[:,1].min()+q[:,1].max())/2,(q[:,2].min()+q[:,2].max())/2])
A=[ring_c(.440,y) for y in(-.0135,.0045,.022,.041)];E_=[ring_c(x,y) for x,y in((.466,-.0160),(.468,.0045),(.466,.0250),(.452,.0430))]
tips=[]
for a_,e_ in zip(A,E_):
    q=hand[(np.abs(hand[:,1]-e_[1])<.0065)&(hand[:,0]>.44)];X=q[:,0].max();tips.append(a_+(e_-a_)/(e_[0]-a_[0])*(X-a_[0]))
th=hand[np.argmin(hand[:,1])];print('tips',np.round(tips,4).tolist(),'thumb',th.round(4))
J={};ln=lambda a,b,t:np.asarray(a)*(1-t)+np.asarray(b)*t
J['Hips']=(0,.004,.608);J['Spine']=(0,.004,.652);J['Spine1']=(0,.004,.700);J['Spine2']=(0,.004,.748);J['Neck']=(0,.002,.826);J['Head']=(0,-.004,.862);J['HeadTop_End']=(0,-.006,.985)
J['LeftShoulder']=(.022,.006,.806);J['LeftArm']=(.082,.010,.792);J['LeftForeArm']=(.2165,.0105,.7855)
wr=hand[(hand[:,0]>.350)&(hand[:,0]<.362)].mean(0);J['LeftHand']=(.358,wr[1],wr[2])
names=['Index','Middle','Ring','Pinky'];base_x=[.4170,.4190,.4150,.4085]
for k,n in enumerate(names):
    tip=tips[k].copy();q=hand[(np.abs(hand[:,0]-base_x[k]-.012)<.004)];mid=A[k]
    d=(tip-mid)/(tip[0]-mid[0]);b=mid+d*(base_x[k]-mid[0]);b[2]=mid[2]
    for j,t in enumerate((0,.44,.72,1.)): J[f'LeftHand{n}{j+1}']=ln(b,tip,t)
t4=th+np.array([-.001,.001,0]);t1=np.array([.374,-.0085,.7735])
for j,t in enumerate((0,.42,.72,1.)): J[f'LeftHandThumb{j+1}']=ln(t1,t4,t)
J['LeftUpLeg']=(.0480,.002,.572);J['LeftLeg']=(.0600,-.0065,.350);J['LeftFoot']=(.0690,.0140,.0800);J['LeftToeBase']=(.0745,-.0480,.0120);J['LeftToe_End']=(.0770,-.0880,.0100)
ec=H4['EC'];J['LeftEye']=tuple(ec);J['LeftEye_end']=(ec[0],ec[1]-.03,ec[2])
for k in list(J):
    J[k]=np.array(J[k],float)
    if k.startswith('Left'): J['Right'+k[4:]]=J[k]*[-1,1,1]
PAR={'Spine':'Hips','Spine1':'Spine','Spine2':'Spine1','Neck':'Spine2','Head':'Neck','HeadTop_End':'Head'}
for s in('Left','Right'):
    PAR.update({s+'Shoulder':'Spine2',s+'Arm':s+'Shoulder',s+'ForeArm':s+'Arm',s+'Hand':s+'ForeArm',s+'UpLeg':'Hips',s+'Leg':s+'UpLeg',s+'Foot':s+'Leg',s+'ToeBase':s+'Foot',s+'Toe_End':s+'ToeBase',s+'Eye':'Head'})
    for n in names+['Thumb']:
        for j in range(1,5): PAR[f'{s}Hand{n}{j}']=f'{s}Hand{n}{j-1}' if j>1 else s+'Hand'
# ---- hair chains: tips far from the scalp, path back along the strand
HR=M['Hair'];HVx=HR['V'];hp=np.array([p.isdigit() for p in HR['part']]);und=np.array([p=='under' for p in HR['part']])
scv=H4['parts'][-1][1];sk=H4['parts'][0];ds=cKDTree(np.vstack([scv,sk[1]])).query(HVx)[0]
use=np.zeros(len(HVx),bool)
for f,a in zip(HR['F'],hp):
    if a: use[list(f)]=True
e=set()
for f,a in zip(HR['F'],hp):
    if a:
        for x,y in zip(f,f[1:]+f[:1]): e.add((min(x,y),max(x,y)))
e=np.array(list(e));w=np.linalg.norm(HVx[e[:,0]]-HVx[e[:,1]],axis=1);G=coo_matrix((w,(e[:,0],e[:,1])),shape=(len(HVx),)*2).tocsr()
nb=defaultdict(list)
for x,y in e: nb[x].append(y);nb[y].append(x)
# a tip: every neighbour leaves it into one narrow cone
sharp=[]
for v in np.where(use)[0]:
    if ds[v]<.012 or len(nb[v])<3: continue
    d=HVx[nb[v]]-HVx[v];d/=np.linalg.norm(d,axis=1,keepdims=True);s=np.linalg.norm(d.mean(0))
    if s>.88: sharp.append((ds[v]+.02*(HVx[v][2]>.985),v))
sharp=[(q+(.02 if HVx[v][1]<-.050 and HVx[v][2]<.90 else 0),v) for q,v in sharp];sharp.sort(reverse=True);print('tips',len(sharp),[(HVx[v].round(3).tolist(),round(q,3)) for q,v in sharp if HVx[v][1]<-.035 or HVx[v][2]>.97]);anchor=np.where(use&(ds<.0085))[0]
D,pre=dijkstra(G,directed=False,indices=[v for _,v in sharp],return_predecessors=True)
tipsel=[]
for k,(q,v) in enumerate(sharp):
    if any(np.linalg.norm(HVx[v]-HVx[u])<.0185 for u,_ in tipsel): continue
    a=anchor[np.argmin(D[k][anchor])];L=D[k][a]
    if L<.022: continue
    path=[a]
    while path[-1]!=v: path.append(pre[k][path[-1]])
    tipsel.append((v,(path,L)))
tipsel=tipsel[:22]
chains=[]
def region(p):
    if p[2]>.975: return 'Top'
    s='L' if p[0]>0 else 'R'
    if p[1]<-.045: return 'Front'+s
    if p[1]>.035: return 'Back'
    return 'Side'+s
cnt=defaultdict(int)
for v,(path,L) in tipsel:
    P=HVx[path];l=np.r_[0,np.cumsum(np.linalg.norm(np.diff(P,axis=0),axis=1))];l/=l[-1]
    # centre of the strand at t: mean of the verts whose geodesic distance to the tip is close
    k=[i for i,(q,u) in enumerate(sharp) if u==v][0];g=1-D[k]/L
    pts=[]
    nseg=3 if L>.062 else 2
    for t in np.linspace(0,1,nseg+1):
        p=np.array([np.interp(t,l,P[:,c]) for c in range(3)]);m=use&(np.abs(g-t)<.10)&(np.linalg.norm(HVx-p,axis=1)<.016);c=HVx[m].mean(0) if m.sum()>3 and t<.95 else p
        pts.append(ln(p,c,.6))
    r=region(P[-1]);cnt[r]+=1;nm=f'Hair_{r}_{cnt[r]:02d}';chains.append((nm,np.array(pts)))
    for i in range(nseg): J[f'{nm}_{i+1}']=pts[i];PAR[f'{nm}_{i+1}']='Head' if i==0 else f'{nm}_{i}'
    J[f'{nm}_end']=pts[-1];PAR[f'{nm}_end']=f'{nm}_{nseg}'
_hb=BVHTree.FromPolygons([tuple(v) for v in HVx],[f for f,a in zip(HR['F'],hp) if a])
def fr(X,Z,dy=.002):
    h=_hb.ray_cast(Vector((X,-.3,Z)),Vector((0,1,0)));return np.array([X,h[0].y+dy,Z]) if h[0] is not None else None
for nm,pts in (('Hair_Fringe_01',[(-.020,.945),(-.032,.915),(-.030,.885),(-.0185,.859)]),('Hair_Fringe_02',[(.002,.935),(-.004,.915),(-.0115,.885)]),('Hair_Ahoge',[(.0215,.9735),(.010,.9905),(-.008,.9955),(-.0245,.988)])):
    P=[]
    for X,Z in pts:
        q=None
        for dz,dx in((0,0),(.0015,0),(-.0015,0),(.003,0),(-.003,0),(.004,-.003),(.006,-.005),(.008,-.007),(-.005,0)):
            q=fr(X+dx,Z+dz)
            if q is not None and q[1]<(.05 if nm=='Hair_Ahoge' else -.045): break
        P.append(q)
    P=np.array(P);chains.append((nm,P));n_=len(P)-1
    for i in range(n_): J[f'{nm}_{i+1}']=P[i];PAR[f'{nm}_{i+1}']='Head' if i==0 else f'{nm}_{i}'
    J[f'{nm}_end']=P[-1];PAR[f'{nm}_end']=f'{nm}_{n_}'
    print(nm,P.round(3).tolist())
print('hair chains',[(n,len(p)-1,p[-1].round(3).tolist()) for n,p in chains])
# ---------------------------------------------------------------- weights
SKIN_BONES=['Hips','Spine','Spine1','Spine2','Neck','Head']+[s+b for s in('Left','Right') for b in('Shoulder','Arm','ForeArm','Hand','UpLeg','Leg','Foot','ToeBase')]
def heat(V,F,bones,vox=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    o=mkmesh('p',V*10,F)
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    if vox:
        o.data.remesh_voxel_size=vox*10;o.data.use_remesh_fix_poles=False;bpy.ops.object.voxel_remesh()
        o.data.validate()
    a=bpy.data.armatures.new('a');ao=bpy.data.objects.new('a',a);bpy.context.scene.collection.objects.link(ao);bpy.context.view_layer.objects.active=ao;bpy.ops.object.mode_set(mode='EDIT')
    ch=defaultdict(list)
    for k,p in PAR.items(): ch[p].append(k)
    end={'Hips':'Spine','Spine2':'Neck','Head':'HeadTop_End','LeftHand':'LeftHandMiddle1','RightHand':'RightHandMiddle1'}
    for b in bones:
        eb=a.edit_bones.new(b);eb.head=J[b]*10;t=end.get(b) or [c for c in ch[b] if not c.startswith('Hair')][0];eb.tail=J[t]*10
    bpy.ops.object.mode_set(mode='OBJECT');o.select_set(True);ao.select_set(True);bpy.context.view_layer.objects.active=ao
    r=bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    n=len(o.data.vertices);W=np.zeros((n,len(bones)));gi={g.index:bones.index(g.name) for g in o.vertex_groups}
    for v in o.data.vertices:
        for g in v.groups: W[v.index,gi[g.group]]=g.weight
    P=np.array([v.co[:] for v in o.data.vertices])/10;s=W.sum(1);print('heat',r,n,'zero',(s<1e-4).sum())
    bad=s<1e-4
    if bad.any(): W[bad]=W[~bad][cKDTree(P[~bad]).query(P[bad])[1]]
    return P,W/W.sum(1,keepdims=True)
keepf=[f for f,c in zip(B['F'],fc) if c in(0,2,3,4,9,11,19,22,30)]
v_,f_,u_=compact(BV,keepf)
neckF=[f for f,z in zip(sk[2],H4['Gz'])];v2,f2,_=compact(sk[1],neckF)
PV,PW=heat(np.vstack([v_,v2,scv]),f_+[tuple(a+len(v_) for a in f) for f in f2]+[tuple(a+len(v_)+len(v2) for a in f) for f in H4['parts'][-1][2]],SKIN_BONES,.0042)
allb=list(J);ib={b:i for i,b in enumerate(allb)}
def transfer(V,k=6):
    d,i=cKDTree(PV).query(V,k=k);w=1/(d+1e-4)**2;w/=w.sum(1,keepdims=True);W=np.zeros((len(V),len(allb)));W[:,[ib[b] for b in SKIN_BONES]]=np.einsum('ij,ijk->ik',w,PW[i]);return W
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def lapl(W,F,sel,it=6,lam=.5,n=None):
    e=set()
    for f in F:
        for a,b in zip(f,f[1:]+f[:1]): e.add((a,b));e.add((b,a))
    e=np.array(list(e));n=len(W);A=coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),shape=(n,n)).tocsr();dg=np.maximum(np.asarray(A.sum(1)).ravel(),1)
    for _ in range(it): W[sel]=((1-lam)*W+lam*(A@W)/dg[:,None])[sel]
    return W
def crease(x,y,z):
    zc=.5385+.50*np.clip(np.abs(x),0,.095)+.10*np.clip(-y,-.05,.05);return st(zc+.030,zc-.020,z)
W=transfer(BV);x,y,z=BV.T;sx=np.where(x>0,'Left','Right')
def setw(m,d):
    W[m]=0
    for b,v in d.items(): W[m,ib[b]]=v[m] if isinstance(v,np.ndarray) else v
def move(src,dst,amt,m):
    a=W[m,ib[src]]*amt[m];W[m,ib[src]]-=a;W[m,ib[dst]]+=a
# legs never pull on the other side below the crotch
for s,sg in(('Left',1),('Right',-1)):
    o='Right' if s=='Left' else 'Left';m=(x*sg>0)&(z<.60);k=st(.575,.545,z)
    for b in('UpLeg','Leg','Foot','ToeBase'): move(o+b,s+b,k,m)
for s,sg in(('Left',1),('Right',-1)):
    side=x*sg>0
    # boots: stiff shaft, bend at the ankle, one crease at the toes
    boot=np.isin(vc,[0,9,1,10,21,27])&side
    fo=st(.118,.070,z+.10*(y-.012));toe=st(-.036,-.060,y)*st(.075,.040,z)
    setw(boot,{s+'Leg':1-fo,s+'Foot':fo*(1-toe),s+'ToeBase':fo*toe})
    leg=np.isin(vc,[2,11])&side;k=st(.395,.305,z);cr=crease(x,y,z)
    setw(leg,{'Hips':1-cr,s+'UpLeg':(1-k)*cr,s+'Leg':k*cr})
    sh=np.isin(vi,[83,126,6,38])&side;cs=crease(x,y,z)*np.maximum(st(-.002,.012,np.abs(x)),st(.5480,.5340,z))
    setw(sh,{'Hips':1-cs,s+'UpLeg':cs})
    # fore arm is all fore arm, the cuff of the sleeve too
    fa=(np.isin(vc,[22,30]))&side;xa=np.abs(x);k=st(.340,.366,xa)*.0;setw(fa,{s+'ForeArm':1-.35*st(.335,.356,xa),s+'Hand':.35*st(.335,.356,xa)})
    sl=np.isin(vi,[26,167,5,65,116,180])&side;el=st(.170,.262,xa)
    ar=W[:,ib[s+'Arm']]+W[:,ib[s+'ForeArm']];W[sl,ib[s+'ForeArm']]=(ar*el)[sl];W[sl,ib[s+'Arm']]=(ar*(1-el))[sl]
# belt, loops, buckle ride on the hips
belt=np.isin(vi,[134,118,7,163,8,25,45,87,117,135,165,166]);setw(belt,{'Hips':.85,'Spine':.15})
W[:,[ib['Head']]]*=0;kn=np.isin(vi,[169,88])&(z>.80);t=st(.800,.828,z);W[kn]*=(1-t[kn])[:,None];W[kn,ib['Neck']]+=t[kn]
W/=np.maximum(W.sum(1,keepdims=True),1e-9)
shv=np.isin(vi,[83,126,6,38]);sel=np.isin(vc,[4])&~belt&~shv
# torso and jacket are two layers of one body: smooth in space, not along the mesh, so they move together
qs=np.where(sel)[0];kt=cKDTree(BV[qs])
for _ in range(2):
    dd,ii=kt.query(BV[qs],k=40,workers=2);g=np.exp(-(dd/.011)**2);g/=g.sum(1,keepdims=True);W[qs]=np.einsum('ij,ijk->ik',g,W[qs][ii])
W=lapl(W,B['F'],shv,3)
# hidden part of the turtleneck steps back from the jacket
Vn=vnormals(BV,B['F']);jk=[f for f,p in zip(B['F'],part) if p in(26,167,174,84,133,85,164,40,91,43,42,44,10,86,92,170,47,93,137)]
jb=BVHTree.FromPolygons([tuple(v) for v in BV],jk);kn_=np.where(np.isin(vi,[169,88])&(z<.815)&(z>.655))[0];push=np.zeros(len(BV))
for v in kn_:
    h=jb.ray_cast(Vector(BV[v]-Vn[v]*.004),Vector(Vn[v]),.040)
    if h[0] is not None: push[v]=.0110 if Vn[v][1]>.2 else .0065
print('turtleneck verts under the jacket',(push>0).sum(),'of',len(kn_))
P_=push[:,None]
push=lapl(push[:,None].copy(),B['F'],np.isin(vi,[169,88]),5)[:,0]
bodyfix=BV-Vn*push[:,None]
# hands: own heat solve, gloves have fingers
for s,c in(('Left',19),('Right',3)):
    q=[f for f,k in zip(B['F'],fc) if k==c];hv,hf,hu=compact(BV,q)
    bn=[s+'ForeArm',s+'Hand']+[f'{s}Hand{n}{j}' for n in names+['Thumb'] for j in(1,2,3)]
    P,Q=heat(hv,hf,bn);W[hu]=0;W[np.ix_(hu,[ib[b] for b in bn])]=Q
    g=np.abs(hv[:,0]);cuff=st(.372,.362,g)[:,None];R=np.zeros((len(hu),len(allb)));R[:,ib[s+'Hand']]=1-.30;R[:,ib[s+'ForeArm']]=.30;W[hu]=W[hu]*(1-cuff)+R*cuff
# metal and other small parts: one weight per piece, taken from the cloth below
base=np.where(vc==4)[0];kd=cKDTree(BV[base]);hd=np.where(np.isin(vc,[3,19]))[0];kh=cKDTree(BV[hd])
isl_v=np.zeros(len(BV),int)-1
par=list(range(len(BV)))
def fnd(a):
    while par[a]!=a: par[a]=par[par[a]];a=par[a]
    return a
for f,p in zip(B['F'],B['part']):
    if not p.isdigit() or i2c[int(p)] in(12,5,8,13,20,6,23):
        for v in f[1:]: par[fnd(v)]=fnd(f[0])
small=defaultdict(list);pn={}
for f,p in zip(B['F'],B['part']):
    if not p.isdigit() or i2c[int(p)] in(12,):
        for v in f: small[fnd(v)].append(v);pn[fnd(v)]=p
for r,vs in small.items():
    vs=np.unique(vs);c=BV[vs].mean(0)
    if pn[r]=='buckle': W[vs]=0;W[vs,ib['Hips']]=.85;W[vs,ib['Spine']]=.15;continue
    src=hd[kh.query(c,k=5)[1]] if pn[r]=='knuckle' else base[kd.query(c,k=8)[1]]
    if pn[r].startswith('flower'): c=np.array([.0537,-.0587,.7808]);src=base[kd.query(c,k=12)[1]]
    W[vs]=W[src].mean(0)
W/=W.sum(1,keepdims=True)
# ---- face
FV=M['Face']['V'];FP=M['Face']['part'];Wf=np.zeros((len(FV),len(allb)));Wf[:,ib['Head']]=1
nz={}
for f,g in zip(sk[2],H4['Gz']):
    for v in f: nz.setdefault(v,set()).add(g)
nk=np.array([v for v,g in nz.items() if 99 in g]);top=np.array([v for v in nk if 23 in nz[v] or 105 in nz[v]]);
lowz=np.array([v for v in nk]);d1=cKDTree(FV[top]).query(FV[nk])[0]
zb=np.polyfit(FV[nk][FV[nk][:,2]<np.percentile(FV[nk][:,2],22)][:,1],FV[nk][FV[nk][:,2]<np.percentile(FV[nk][:,2],22)][:,2],1);d2=FV[nk][:,2]-np.polyval(zb,FV[nk][:,1]);h=st(0,1,np.clip(d2,0,None)/(np.clip(d2,0,None)+d1+1e-6))
Wf[nk]=0;Wf[nk,ib['Neck']]=1-h;Wf[nk,ib['Head']]=h
off=M['Face']['off'];ne=len(H4['parts'][1][1]);nh=len(H4['parts'][2][1]);o=off['eye']
Wf[o:o+ne]=0;Wf[o:o+ne//2,ib['LeftEye']]=1;Wf[o+ne//2:o+ne,ib['RightEye']]=1
o=off['hl'];Wf[o:o+nh]=0;Wf[o:o+nh//2,ib['LeftEye']]=.5;Wf[o+nh//2:o+nh,ib['RightEye']]=.5;Wf[o:o+nh,ib['Head']]=.5
# ---- hair
Wh=np.zeros((len(HVx),len(allb)))
def seg(P,a,b): d=b-a;t=np.clip(((P-a)@d)/(d@d),0,1);return np.linalg.norm(P-(a+t[:,None]*d),axis=1),t
dist=np.full((len(HVx),len(chains)),9.);tt=np.zeros_like(dist)
for c,(nm,P) in enumerate(chains):
    n=len(P)-1
    for i in range(n):
        dd,t=seg(HVx,P[i],P[i+1]);m=dd<dist[:,c];dist[m,c]=dd[m];tt[m,c]=i+t[m]
dyn=st(.0085,.0230,ds);w=np.exp(-(dist-dist.min(1,keepdims=True))/.0032)*(dist<dist.min(1,keepdims=True)+.010);w/=w.sum(1,keepdims=True);far=st(.024,.014,dist.min(1))
for c,(nm,P) in enumerate(chains):
    n=len(P)-1;t=tt[:,c]
    amt=w[:,c]*dyn*far*st(.05,.8,t)
    for i in range(n):
        k=np.clip(1-np.abs(t-(i+.62)),0,1);k=np.where((i==0)&(t<.62),1,k);k=np.where((i==n-1)&(t>i+.62),1,k);Wh[:,ib[f'{nm}_{i+1}']]+=amt*k
Wh[:,ib['Head']]=np.clip(1-Wh.sum(1),0,1);Wh/=Wh.sum(1,keepdims=True)
pinv=np.unique([v for f,p in zip(HR['F'],HR['part']) if p=='hairpin' for v in f]);Wh[pinv]=0;Wh[pinv,ib['Head']]=1
hs=np.array([v for v in range(len(HVx)) if v not in set(pinv)]);Wh=lapl(Wh,HR['F'],hs,4)
def top4(W):
    i=np.argsort(-W,1)[:,4:];W=W.copy();np.put_along_axis(W,i,0,1);W[W<.004]=0;return W/W.sum(1,keepdims=True)
out=dict(bodyV=bodyfix,J=J,PAR=PAR,SC=SC,bones=allb,W=dict(Body=top4(W),Face=top4(Wf),Hair=top4(Wh)),chains=[(n,len(p)-1) for n,p in chains])
pickle.dump(out,open('rig0.pkl','wb'));print('bones',len([b for b in allb if not b.endswith('_end')]))
