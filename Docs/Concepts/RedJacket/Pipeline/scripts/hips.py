"""second pass over rig.pkl: a helper bone in each hip that turns half way with the thigh, and weights of the shorts and the thigh under them built on it"""
import sys;sys.path.insert(0,'__WORK__')
from base import *
import numpy as np,pickle
from scipy.sparse import coo_matrix
R=pickle.load(open('rig0.pkl','rb'));M=pickle.load(open('mesh.pkl','rb'));B=M['Body'];V=B['V']
part=np.array([int(p) if p.isdigit() else -1 for p in B['part']]);_,_,_,isl,cid=load();i2c={i:cid[isl==i][0] for i in range(184)}
vc=np.full(len(V),-1);vi=np.full(len(V),-1)
for f,p in zip(B['F'],part):
    for v in f: vi[v]=p;vc[v]=i2c[p] if p>=0 else -1
P=dict(front=.549,fslope=.50,fw=.031,back=.553,bslope=.08,bw=.066,y0=-.054,y1=-.003)
P.update({a.split('=')[0]:float(a.split('=')[1]) for a in sys.argv[1:]})
J,PAR=dict(R['J']),dict(R['PAR']);bones=list(R['bones']);W=R['W']['Body'].copy()
for s in('Left','Right'):
    J[s+'Hip']=J[s+'UpLeg'].copy();PAR[s+'Hip']='Hips'
    if s+'Hip' not in bones: bones.append(s+'Hip')
W=np.hstack([W,np.zeros((len(V),len(bones)-W.shape[1]))]);ib={b:i for i,b in enumerate(bones)}
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def lin(a,b,x): return np.clip((x-a)/(b-a),0,1)
x,y,z=V.T;ax=np.abs(x)
ze_f=P['front']+P['fslope']*(np.clip(ax,0,.095)-.030);ze_b=P['back']+P['bslope']*(np.clip(ax,0,.095)-.045)
k=st(P['y0'],P['y1'],y);zc=ze_f*(1-k)+ze_b*k;w=P['fw']*(1-k)+P['bw']*k
t=1-lin(zc-w,zc+w,z);t=t*t*(3-2*t)*.5+t*.5
shorts=np.isin(vi,[83,126,6,38]);skin=np.isin(vc,[2,11])&(z>.42)
mid=np.maximum(st(-.002,.012,ax),st(.5480,.5340,z))
edges=set()
for f in B['F']:
    for a,b in zip(f,f[1:]+f[:1]): edges.add((a,b));edges.add((b,a))
E=np.array(list(edges));A=coo_matrix((np.ones(len(E)),(E[:,0],E[:,1])),shape=(len(V),)*2).tocsr();dg=np.maximum(np.asarray(A.sum(1)).ravel(),1)
T=np.where(shorts,t*mid,t)
for _ in range(4): T=np.where(shorts|skin,.5*T+.5*(A@T)/dg,T)
# the cuff is a separate piece: smooth across the seam in space, or a slit opens there
from scipy.spatial import cKDTree
qs=np.where(shorts|skin)[0];kt=cKDTree(V[qs]*[1,1,1.6]);dd,ii=kt.query(V[qs]*[1,1,1.6],k=24);g=np.exp(-(dd/.007)**2);g*=np.sign(x[qs][ii]*x[qs][:,None]+1e-9)>=0;g/=g.sum(1,keepdims=True)
for _ in range(3): T[qs]=(g*T[qs][ii]).sum(1)
for s,sg in(('Left',1),('Right',-1)):
    m=(shorts|skin)&(x*sg>0);q=T[m];leg=W[m][:,ib[s+'Leg']].copy();leg*=skin[m]
    N=np.zeros((m.sum(),len(bones)));N[:,ib['Hips']]=np.clip(1-2*q,0,1);N[:,ib[s+'Hip']]=1-np.abs(2*q-1);N[:,ib[s+'UpLeg']]=np.clip(2*q-1,0,1)
    N*=(1-leg)[:,None];N[:,ib[s+'Leg']]=leg;W[m]=N
i=np.argsort(-W,1)[:,4:];np.put_along_axis(W,i,0,1);W[W<.004]=0;W/=W.sum(1,keepdims=True)
for n in('Face','Hair'): R['W'][n]=np.hstack([R['W'][n][:,:len(R['bones'])],np.zeros((len(R['W'][n]),len(bones)-len(R['bones'])))])
R.update(J=J,PAR=PAR,bones=bones);R['W']['Body']=W;pickle.dump(R,open('rig.pkl','wb'));print('hips',shorts.sum(),skin.sum(),'z',z[shorts].min().round(3),z[shorts].max().round(3),'y',y[shorts].min().round(3),y[shorts].max().round(3))
