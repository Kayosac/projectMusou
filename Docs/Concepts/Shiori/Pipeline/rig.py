"""Shiori: skeleton + weights. unit space (height 1), scaled by SC when the armature is written"""
import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from collections import defaultdict
from scipy.spatial import cKDTree
from scipy.sparse import coo_matrix
from mathutils import Vector
from char import SC
M=pickle.load(open('mesh.pkl','rb'));H4=pickle.load(open('head4.pkl','rb'));sk=H4['parts'][0];scv=H4['parts'][-1][1]
B=M['Body'];BP=B['part'];BV=B['V'];_,_,_,isl,cid=load();co=lambda *q:set(str(i) for i in set(isl[np.isin(cid,q)]))
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
ln=lambda a,b,t:np.asarray(a,float)*(1-t)+np.asarray(b,float)*t
def vof(parts): return np.unique([i for f,p in zip(B['F'],BP) if p in parts for i in f]).astype(int)
# ------------------------------------------------------------------ joints, her left
J={'Hips':(0,-.034,.530),'Spine':(0,-.036,.594),'Spine1':(0,-.038,.652),'Spine2':(0,-.036,.708),'Neck':(0,-.028,.792),'Head':(0,-.030,.838),'HeadTop_End':(0,-.030,.962)}
J['LeftShoulder']=(.016,-.030,.774);J['LeftArm']=(.0600,-.0300,.7640);J['LeftForeArm']=(.1225,-.0280,.6490);J['LeftHand']=(.2070,-.0420,.5445)
F_={'Index':[(.2365,-.0572,.5068),(.2443,-.0614,.4958),(.2474,-.0638,.4822),(.2507,-.0657,.4731)],'Middle':[(.2365,-.0498,.5074),(.2438,-.0516,.4962),(.2458,-.0550,.4800),(.2483,-.0569,.4705)],
 'Ring':[(.2325,-.0416,.5080),(.2387,-.0424,.4962),(.2415,-.0455,.4826),(.2449,-.0476,.4731)],'Pinky':[(.2282,-.0342,.5088),(.2330,-.0336,.4966),(.2352,-.0359,.4862),(.2390,-.0383,.4772)],
 'Thumb':[(.2085,-.0560,.5215),(.2138,-.0608,.5062),(.2195,-.0642,.4938),(.2234,-.0676,.4812)]}
for n,p in F_.items():
    for j,q in enumerate(p): J[f'LeftHand{n}{j+1}']=q
J['LeftUpLeg']=(.0400,-.0360,.508);J['LeftLeg']=(.0392,-.0395,.282);J['LeftFoot']=(.0315,-.0270,.056);J['LeftToeBase']=(.0290,-.0760,.0125);J['LeftToe_End']=(.0285,-.1120,.0110)
ec=H4['EC'];J['LeftEye']=tuple(ec);J['LeftEye_end']=(ec[0],ec[1]-.03,ec[2])
for k in list(J):
    J[k]=np.array(J[k],float)
    if k.startswith('Left'): J['Right'+k[4:]]=J[k]*[-1,1,1]
PAR={'Spine':'Hips','Spine1':'Spine','Spine2':'Spine1','Neck':'Spine2','Head':'Neck','HeadTop_End':'Head'};names=['Index','Middle','Ring','Pinky']
for s in('Left','Right'):
    PAR.update({s+'Shoulder':'Spine2',s+'Arm':s+'Shoulder',s+'ForeArm':s+'Arm',s+'Hand':s+'ForeArm',s+'UpLeg':'Hips',s+'Leg':s+'UpLeg',s+'Foot':s+'Leg',s+'ToeBase':s+'Foot',s+'Toe_End':s+'ToeBase',s+'Eye':'Head'})
    for n in names+['Thumb']:
        for j in range(1,5): PAR[f'{s}Hand{n}{j}']=f'{s}Hand{n}{j-1}' if j>1 else s+'Hand'
def chain(nm,P,root):
    for i in range(len(P)-1): J[f'{nm}_{i+1}']=np.array(P[i],float);PAR[f'{nm}_{i+1}']=root if i==0 else f'{nm}_{i}'
    J[f'{nm}_end']=np.array(P[-1],float);PAR[f'{nm}_end']=f'{nm}_{len(P)-1}'
CH={}
# ------------------------------------------------------------------ skirt: 8 chains x 4 bones, hung from the hips
CY=-.029;NK=8;KZ=[.628,.515,.395,.270,.143];skv=vof({'75','143'});Q=BV[skv]
def skirt_pt(a,z):
    q=Q[np.abs(Q[:,2]-z)<.016];yc=(q[:,1].min()+q[:,1].max())/2;an=np.arctan2(q[:,0],-(q[:,1]-yc));k=np.argsort(np.abs((an-a+np.pi)%(2*np.pi)-np.pi))[:5];r=np.linalg.norm(q[k,:2]-[0,yc],axis=1).mean();return np.array([np.sin(a)*r,yc-np.cos(a)*r,z])
for k in range(NK): a=2*np.pi*k/NK;nm=f'Skirt_{k+1:02d}';P=[skirt_pt(a,z) for z in KZ];CH[nm]=P;chain(nm,P,'Hips')
# ------------------------------------------------------------------ bell sleeves: 4 chains x 2 bones on each fore arm
SL=[.30,.80,1.18]                                                      # along elbow -> wrist
slv=vof({'126','45'}|co(16));el,wr=J['LeftForeArm'],J['LeftHand'];ax=(wr-el)/np.linalg.norm(wr-el);LA=np.linalg.norm(wr-el);u1=np.cross(ax,[0,1,0]);u1/=np.linalg.norm(u1);u1=u1 if u1[2]>0 else -u1;u2=np.cross(ax,u1);u2=u2 if u2[1]<0 else -u2   # up/out, forward
slv_=vof({'126'}|co(16));T_=(BV[slv_]-el)@ax/LA;Aq=np.arctan2((BV[slv_]-el)@u2,(BV[slv_]-el)@u1)
SA=[0,np.pi/2,np.pi,-np.pi/2];SN=['Up','Front','Down','Back']
for a,n in zip(SA,SN):
    P=[]
    for t in SL:
        m=(np.abs(T_-min(t,1.02))<.10)&(np.abs((Aq-a+np.pi)%(2*np.pi)-np.pi)<.5);r=np.linalg.norm((BV[slv_][m]-el)-((BV[slv_][m]-el)@ax)[:,None]*ax,axis=1);P.append(el+ax*LA*t+(np.cos(a)*u1+np.sin(a)*u2)*(r.mean() if m.any() else .03))
    for s,mx in(('Left',1),('Right',-1)): nm=f'Sleeve_{s[0]}_{n}';C=[p*[mx,1,1] for p in P];CH[nm]=C;chain(nm,C,s+'ForeArm')
# ------------------------------------------------------------------ hair
HR=M['Hair'];HV=HR['V'];hp=np.array([int(p) if p.isdigit() else -1 for p in HR['part']]);hv=lambda ids:np.unique([i for f,p in zip(HR['F'],hp) if p in ids for i in f]).astype(int)
hin=np.full(len(HV),-1)
for f,p in zip(HR['F'],hp):
    for v in f: hin[v]=p
back=(HV[:,1]>-.050)&(hin!=32)&((HV[:,2]<.80)|(HV[:,1]>-.02));NB=9;HZ=[.800,.705,.610,.515,.420,.322]
from scipy.interpolate import PchipInterpolator as PC
def arc(z,h=.022):
    """cross section of the long hair at height z: middle of the sheet from her right edge round the back to her left"""
    q=HV[(np.abs(HV[:,2]-z)<h)&(HV[:,1]>-.03)&(hin!=32)];c=np.array([0,q[:,1].min()+.35*np.ptp(q[:,1])]);an=np.arctan2(q[:,0],q[:,1]-c[1]);b=np.linspace(np.percentile(an,1),np.percentile(an,99),25);P=[]
    for a,b_ in zip(b[:-1],b[1:]):
        m=(an>=a)&(an<=b_)
        if m.any(): P.append(q[m,:2].mean(0))
    P=np.array(P);L=np.r_[0,np.cumsum(np.linalg.norm(np.diff(P,axis=0),axis=1))];return P,L
ARC={z:arc(z) for z in HZ}
for k in range(NB):
    u=(k+.5)/NB if False else k/(NB-1)*.94+.03;P=[]
    for z in HZ: p,L=ARC[z];P.append(np.array([np.interp(u*L[-1],L,p[:,0]),np.interp(u*L[-1],L,p[:,1]),z]))
    nm=f'Hair_Back_{k+1:02d}';CH[nm]=P;chain(nm,P,'Head')
ah=HV[hv([32])];CH['Hair_Ahoge']=P=[];i=np.argsort(ah[:,2])
from scipy.sparse.csgraph import dijkstra
E=set()
for f,p in zip(HR['F'],hp):
    if p==32:
        for a,b in zip(f,f[1:]+f[:1]): E.add((min(a,b),max(a,b)))
E=np.array(list(E));Wt=np.linalg.norm(HV[E[:,0]]-HV[E[:,1]],axis=1);G=coo_matrix((Wt,(E[:,0],E[:,1])),(len(HV),)*2).tocsr();G=G+G.T;va=hv([32]);r0=va[np.argmin(HV[va][:,2])];d0=dijkstra(G,indices=r0);D=d0[va];Lm=D.max()
for t in(.06,.36,.68,.99): m=np.abs(D/Lm-t)<.05;P.append(HV[va][m].mean(0))
chain('Hair_Ahoge',P,'Head')
fr=(HV[:,1]<-.050)&(hin!=32)
FR={'Hair_Fringe_L':[(.030,-.090,.925),(.034,-.095,.902),(.030,-.095,.884)],'Hair_Fringe_R':[(-.030,-.090,.925),(-.036,-.095,.902),(-.030,-.097,.880)],'Hair_Side_L':[(.052,-.066,.915),(.054,-.068,.890),(.046,-.068,.862)],'Hair_Side_R':[(-.056,-.066,.915),(-.058,-.072,.890),(-.050,-.070,.858)]}
for nm,P in FR.items(): CH[nm]=[np.array(p) for p in P];chain(nm,P,'Head')
allb=list(J);ib={b:i for i,b in enumerate(allb)};nB=len(allb)
# ------------------------------------------------------------------ weights: heat on a voxel copy of the cloth
UB=['Hips','Spine','Spine1','Spine2','Neck','Head']+[s+b for s in('Left','Right') for b in('Shoulder','Arm','ForeArm','Hand')]
def heat(V,F,bones,vox=None):
    bpy.ops.wm.read_factory_settings(use_empty=True);o=mkmesh('p',V*10,F);bpy.context.view_layer.objects.active=o;o.select_set(True)
    if vox: o.data.remesh_voxel_size=vox*10;o.data.use_remesh_fix_poles=False;bpy.ops.object.voxel_remesh();o.data.validate()
    a=bpy.data.armatures.new('a');ao=bpy.data.objects.new('a',a);bpy.context.scene.collection.objects.link(ao);bpy.context.view_layer.objects.active=ao;bpy.ops.object.mode_set(mode='EDIT')
    end={'Hips':'Spine','Spine2':'Neck','Head':'HeadTop_End','LeftHand':'LeftHandMiddle1','RightHand':'RightHandMiddle1'};ch=defaultdict(list)
    for k,p in PAR.items(): ch[p].append(k)
    for b in bones: eb=a.edit_bones.new(b);eb.head=J[b]*10;t=end.get(b) or [c for c in ch[b] if not c.startswith(('Hair','Skirt','Sleeve'))][0];eb.tail=J[t]*10
    bpy.ops.object.mode_set(mode='OBJECT');o.select_set(True);ao.select_set(True);bpy.context.view_layer.objects.active=ao;r=bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    n=len(o.data.vertices);W=np.zeros((n,len(bones)));gi={g.index:bones.index(g.name) for g in o.vertex_groups}
    for v in o.data.vertices:
        for g in v.groups: W[v.index,gi[g.group]]=g.weight
    P=np.array([v.co[:] for v in o.data.vertices])/10;s=W.sum(1);print('heat',r,n,'zero',(s<1e-4).sum());bad=s<1e-4
    if bad.any(): W[bad]=W[~bad][cKDTree(P[~bad]).query(P[bad])[1]]
    return P,W/W.sum(1,keepdims=True)
top={'88','93','105','136','85','126','5','45','6','87'}
kf=[f for f,p in zip(B['F'],BP) if p in top];v_,f_,_=compact(BV,kf);v2,f2,_=compact(sk[1],sk[2])
hands=[f for f,p in zip(B['F'],BP) if p in co(0,15)];v3,f3,_=compact(BV,hands);o1,o2=len(v_),len(v_)+len(v2)
PV,PW=heat(np.vstack([v_,v2,v3]),f_+[tuple(a+o1 for a in f) for f in f2]+[tuple(a+o2 for a in f) for f in f3],UB,.0042)
kd=cKDTree(PV)
def transfer(V,k=6):
    d,i=kd.query(V,k=k);w=1/(d+1e-4)**2;w/=w.sum(1,keepdims=True);W=np.zeros((len(V),nB));W[:,[ib[b] for b in UB]]=np.einsum('ij,ijk->ik',w,PW[i]);return W
def lapl(W,F,sel,it=6,lam=.5):
    e=set()
    for f in F:
        for a,b in zip(f,f[1:]+f[:1]): e.add((a,b));e.add((b,a))
    e=np.array(list(e));n=len(W);A=coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),shape=(n,n)).tocsr();dg=np.maximum(np.asarray(A.sum(1)).ravel(),1)
    for _ in range(it): W[sel]=((1-lam)*W+lam*(A@W)/dg[:,None])[sel]
    return W
def space(W,V,qs,rad,k=40,it=1):
    kt=cKDTree(V[qs])
    for _ in range(it): dd,ii=kt.query(V[qs],k=k,workers=2);g=np.exp(-(dd/rad)**2);g/=g.sum(1,keepdims=True);W[qs]=np.einsum('ij,ijk->ik',g,W[qs][ii])
    return W
W=transfer(BV);x,y,z=BV.T
def setw(m,d):
    m=np.asarray(m);W[m]=0
    for b,v in d.items(): W[m,ib[b]]+=v[m] if isinstance(v,np.ndarray) else v
isin=lambda parts:np.isin(np.arange(len(BV)),vof(parts))
# --- trunk and collar
trunk=isin({'88','93','105','136'});colr=isin(co(12))
W[:,ib['Hips']]*=.2
for s in('Left','Right'): W[trunk,ib[s+'Hand']]=0
W/=np.maximum(W.sum(1,keepdims=True),1e-9)
# the collar lies over trunk and arm tops: smooth in space together with them
qs=np.where(trunk|colr|(isin({'85','126','5','45'})&(np.abs(x)<.095)))[0];W=space(W,BV,qs,.012,40,2)
# the arm may pull the collar only half way: it is a stiff band that lies on the shoulders
for s in('Left','Right'):
    a=W[colr,ib[s+'Arm']]+W[colr,ib[s+'ForeArm']];W[colr,ib[s+'Arm']]=a*.55;W[colr,ib[s+'ForeArm']]=0;W[colr,ib[s+'Shoulder']]+=a*.45
nk=trunk&(z>.792);t=st(.792,.816,z)*nk;W=W*(1-t)[:,None];W[:,ib['Neck']]+=t*.85;W[:,ib['Head']]+=t*.15
# --- sleeves
for s,sg in(('Left',1),('Right',-1)):
    P=BV*[sg,1,1];sh,e_,w_=J['LeftArm'],J['LeftForeArm'],J['LeftHand']
    up=isin({'126','45'} if sg>0 else {'85','5'});cu=isin(co(16) if sg>0 else co(4));lc=isin({'lining_cuff'})&(x*sg>0)
    a1=(e_-sh)/np.linalg.norm(e_-sh);a2=(w_-e_)/np.linalg.norm(w_-e_);nn=(a1+a2)/np.linalg.norm(a1+a2);h=(P-e_)@nn       # signed distance to the elbow plane
    k=st(-.020,.020,h);ar=W[:,ib[s+'Arm']]+W[:,ib[s+'ForeArm']]+W[:,ib[s+'Hand']]
    m=up;W[m,ib[s+'Hand']]=0;W[m,ib[s+'ForeArm']]=(ar*k)[m];W[m,ib[s+'Arm']]=(ar*(1-k))[m]
    m=cu|lc;setw(m,{s+'ForeArm':1.})
    # bell part goes to its own chains
    t=((P-e_)@a2)/LA;q=(P-e_)-((P-e_)@a2)[:,None]*a2;an=np.arctan2(q@u2,q@u1);be=(up&(h>0))|cu|lc
    amt=st(.34,.86,t)*be;c2=st(.62,1.0,t)
    aw=np.maximum(np.stack([np.cos(an-a) for a in SA],1),0)**2;aw/=np.maximum(aw.sum(1,keepdims=True),1e-9)
    f=W[:,ib[s+'ForeArm']]*amt;W[:,ib[s+'ForeArm']]-=f
    for j,n in enumerate(SN): W[:,ib[f'Sleeve_{s[0]}_{n}_1']]+=f*aw[:,j]*(1-c2);W[:,ib[f'Sleeve_{s[0]}_{n}_2']]+=f*aw[:,j]*c2
# --- hands: own heat solve
for s,c in(('Left',15),('Right',0)):
    hv_,hf_,hu=compact(BV,[f for f,p in zip(B['F'],BP) if p in co(c)]);bn=[s+'ForeArm',s+'Hand']+[f'{s}Hand{n}{j}' for n in names+['Thumb'] for j in(1,2,3)]
    P,Qh=heat(hv_,hf_,bn);W[hu]=0;W[np.ix_(hu,[ib[b] for b in bn])]=Qh
    sg=1 if s=='Left' else -1;a2=(J['LeftHand']-J['LeftForeArm']);L_=np.linalg.norm(a2);t=((hv_*[sg,1,1]-J['LeftForeArm'])@(a2/L_))/L_;k=st(.90,1.10,t)[:,None];R_=np.zeros((len(hu),nB));R_[:,ib[s+'ForeArm']]=1;W[hu]=W[hu]*k+R_*(1-k)
# --- belt, skirt
bd=isin({'6','87'});tz=z
def torso(z): # share of the spine bones for cloth that sits on the trunk
    a=np.zeros((len(z),nB));k1=st(.555,.610,z);k2=st(.620,.672,z);k3=st(.690,.735,z);a[:,ib['Hips']]=1-k1;a[:,ib['Spine']]=k1*(1-k2);a[:,ib['Spine1']]=k1*k2*(1-k3);a[:,ib['Spine2']]=k1*k2*k3;return a
TS=torso(z);W[bd]=TS[bd]
sks=isin({'75','143','lining_skirt'});cyz=np.interp(z,sorted(KZ),[(BV[skv][np.abs(BV[skv][:,2]-q)<.016][:,1].min()+BV[skv][np.abs(BV[skv][:,2]-q)<.016][:,1].max())/2 for q in sorted(KZ)])
an=np.arctan2(x,-(y-cyz))%(2*np.pi);u=an/(2*np.pi)*NK;k0=np.floor(u).astype(int)%NK;fu=u-np.floor(u);fu=fu*fu*(3-2*fu)*.35+fu*.65
zs=np.array(KZ);ti=np.interp(-z,-zs,np.arange(len(zs)));S_=np.zeros((len(BV),nB))
for side,kk,fw in((0,k0,1-fu),(1,(k0+1)%NK,fu)):
    for i in range(4):
        w=np.clip(1-np.abs(ti-(i+.55)),0,1);w=np.where((i==0)&(ti<.55),1,w);w=np.where((i==3)&(ti>3.55),1,w)
        S_[np.arange(len(BV)),[ib[f'Skirt_{k+1:02d}_{i+1}'] for k in kk]]+=w*fw
S_/=S_.sum(1,keepdims=True);am=st(.640,.560,z)[:,None];W[sks]=(TS*(1-am)+S_*am)[sks]
# trunk above the belt follows the same spine split so that nothing opens at the waist
k=(st(.735,.700,z)*trunk)[:,None];W=W*(1-k)+TS*k
# --- legs and shoes
for s,sg in(('Left',1),('Right',-1)):
    lg=isin(co(*((13,25,26) if sg>0 else (2,22,23)))|{f'buckle_{s[0]}'});kn=st(.312,.250,z);an_=st(.082,.040,z+.12*(y+.027));toe=st(-.064,-.090,y)*st(.060,.030,z)
    hp_=st(.470,.500,z)*.25;setw(lg,{'Hips':hp_,s+'UpLeg':(1-kn)*(1-hp_),s+'Leg':kn*(1-an_),s+'Foot':kn*an_*(1-toe),s+'ToeBase':kn*an_*toe})
    bk=isin({f'buckle_{s[0]}'});W[bk]=0;W[bk,ib[s+'Foot']]=1
hs=isin({'headset','hairband'});W[hs]=0;W[hs,ib['Head']]=1;W/=np.maximum(W.sum(1,keepdims=True),1e-9)
# ------------------------------------------------------------------ face
FV=M['Face']['V'];Wf=np.zeros((len(FV),nB));gz=np.load('gz.npy');nz=np.unique([v for f,g in zip(sk[2],gz) if g==99 for v in f]);jw=np.unique([v for f,g in zip(sk[2],gz) if g!=99 for v in f]);nz=np.setdiff1d(nz,jw)
Wf[:,ib['Head']]=1;d1=cKDTree(FV[jw]).query(FV[nz])[0];neck=st(.0,.030,d1)*st(-.058,-.044,FV[nz][:,1]);neck=np.maximum(neck,st(.826,.815,FV[nz][:,2])*st(-.060,-.050,FV[nz][:,1]));Wf[nz,ib['Neck']]=neck;Wf[nz,ib['Head']]=1-neck
off=M['Face']['off'];ne=len(H4['parts'][1][1]);nh=len(H4['parts'][2][1]);o=off['eye'];Wf[o:o+ne]=0;Wf[o:o+ne//2,ib['LeftEye']]=1;Wf[o+ne//2:o+ne,ib['RightEye']]=1
o=off['hl'];Wf[o:o+nh]=0;Wf[o:o+nh//2,ib['LeftEye']]=.5;Wf[o+nh//2:o+nh,ib['RightEye']]=.5;Wf[o:o+nh,ib['Head']]=.5
# ------------------------------------------------------------------ hair
Wh=np.zeros((len(HV),nB));X,Y,Z=HV.T
# long hair: across by the place on the arc, down by height
az=np.array(sorted(HZ));uu=np.zeros(len(HV))
def u_at(z,p):
    P,L=ARC[z];d=np.linalg.norm(p[:,None]-P[None],axis=2);i=d.argmin(1);o=np.zeros(len(p))
    for a in range(len(p)):
        best=(9,0)
        for j in(i[a]-1,i[a]):
            if 0<=j<len(P)-1: e=P[j+1]-P[j];t=np.clip((p[a]-P[j])@e/(e@e),0,1);dd=np.linalg.norm(P[j]+e*t-p[a]);best=min(best,(dd,(L[j]+t*(L[j+1]-L[j]))/L[-1]))
        o[a]=best[1]
    return o
U=np.stack([u_at(z_,HV[:,:2]) for z_ in az],1);zc=np.clip(Z,az[0],az[-1]);j=np.clip(np.searchsorted(az,zc)-1,0,len(az)-2);f=(zc-az[j])/(az[j+1]-az[j]);r_=np.arange(len(HV));uu=U[r_,j]*(1-f)+U[r_,j+1]*f
kk=np.clip((uu-.03)/.94,0,1)*(NB-1);k0=np.clip(np.floor(kk).astype(int),0,NB-2);fu=kk-k0;ti=np.interp(-Z,[-q for q in HZ],np.arange(len(HZ)));ns=len(HZ)-1
bk=((Y>-.035)&(hin!=32)&(Z<.86));am=st(.835,.755,Z)*bk
for c,fw in((k0,1-fu),(k0+1,fu)):
    for i in range(ns):
        w=np.clip(1-np.abs(ti-(i+.55)),0,1);w=np.where((i==0)&(ti<.55),1,w);w=np.where((i==ns-1)&(ti>ns-1+.55),1,w);Wh[r_,[ib[f'Hair_Back_{q+1:02d}_{i+1}'] for q in c]]+=w*fw*am
# cowlick
tn=np.zeros(len(HV));tn[va]=D/Lm*3
for i in range(3):
    w=np.clip(1-np.abs(tn-(i+.55)),0,1);w=np.where((i==0)&(tn<.55),1,w);w=np.where((i==2)&(tn>2.55),1,w);Wh[va,ib[f'Hair_Ahoge_{i+1}']]=(w*st(.0,.45,tn))[va]
# fringe: only the lower free ends move
def seg(P,a,b): d=b-a;t=np.clip(((P-a)@d)/(d@d),0,1);return np.linalg.norm(P-(a+t[:,None]*d),axis=1),t
fq=np.where((Y<-.050)&(hin!=32)&(Z>.84))[0];ds=[];ts=[]
for nm in FR:
    P=CH[nm];a,ta=seg(HV[fq],P[0],P[1]);b,tb=seg(HV[fq],P[1],P[2]);ds.append(np.minimum(a,b));ts.append(np.where(a<b,ta,1+tb))
ds=np.stack(ds,1);w=np.exp(-(ds-ds.min(1,keepdims=True))/.006);w/=w.sum(1,keepdims=True);am=st(.925,.878,HV[fq][:,2])*.9
for c,nm in enumerate(FR): t=ts[c];q=st(.6,1.4,t);Wh[fq,ib[nm+'_1']]+=am*w[:,c]*(1-q);Wh[fq,ib[nm+'_2']]+=am*w[:,c]*q
Wh[:,ib['Head']]=np.clip(1-Wh.sum(1),0,1);Wh/=Wh.sum(1,keepdims=True);Wh=lapl(Wh,HR['F'],np.where(hin!=32)[0],3)
def top4(W):
    i=np.argsort(-W,1)[:,4:];W=W.copy();np.put_along_axis(W,i,0,1);W[W<.004]=0;return W/W.sum(1,keepdims=True)
W4=dict(Body=top4(W),Face=top4(Wf),Hair=top4(Wh))
pickle.dump(dict(bodyV=BV,J=J,PAR=PAR,SC=SC,bones=allb,W=W4,CH=CH,chains=[(n,len(p)-1) for n,p in CH.items()]),open('rig.pkl','wb'))
print('bones',len([b for b in allb if not b.endswith('_end')]),'chains',len(CH),'unweighted',{k:int((v.sum(1)<.99).sum()) for k,v in W4.items()})
