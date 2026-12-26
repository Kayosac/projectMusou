"""hair growth field on the hair surface: s = way from the whorl to the tip, (cs,sn) = angle of the strand, br = lock"""
import numpy as np,pickle
from scipy.sparse import coo_matrix,diags,identity,csc_matrix
from scipy.sparse.linalg import splu
from scipy.sparse.csgraph import dijkstra
M=pickle.load(open('mesh.pkl','rb'));h=M['Hair'];pt=h['part']
q=[i for i in range(len(h['F'])) if pt[i].isdigit() and int(pt[i])!=32]
F=[h['F'][i] for i in q];UV=[np.asarray(h['UV'][i]) for i in q];isl=np.array([int(pt[i]) for i in q]);V=[v for v in h['V']]
src=np.arange(len(F))
for _ in range(2):
    E={};nF=[];nU=[];nI=[];nS=[]
    def mid(a,b):
        k=(min(a,b),max(a,b))
        if k not in E: E[k]=len(V);V.append((V[a]+V[b])/2)
        return E[k]
    for f,u,i,s0 in zip(F,UV,isl,src):
        n=len(f);m=[mid(f[j],f[(j+1)%n]) for j in range(n)];um=[(u[j]+u[(j+1)%n])/2 for j in range(n)]
        if n==4:
            c=len(V);V.append((V[f[0]]+V[f[1]]+V[f[2]]+V[f[3]])/4);uc=u.mean(0)
            for j in range(4): nF.append((f[j],m[j],c,m[j-1]));nU.append(np.array([u[j],um[j],uc,um[j-1]]));nI.append(i);nS.append(s0)
        else:
            for j in range(3): nF.append((f[j],m[j],m[j-1]));nU.append(np.array([u[j],um[j],um[j-1]]));nI.append(i);nS.append(s0)
            nF.append(tuple(m));nU.append(np.array(um));nI.append(i);nS.append(s0)
    F,UV,isl,src=nF,nU,np.array(nI),np.array(nS)
V=np.array(V);T=[];TU=[];TI=[];TS=[]
for f,u,i,s0 in zip(F,UV,isl,src):
    for j in range(1,len(f)-1): T.append((f[0],f[j],f[j+1]));TU.append(u[[0,j,j+1]]);TI.append(i);TS.append(s0)
T=np.array(T);TU=np.array(TU);TI=np.array(TI);TS=np.array(TS)
used=np.unique(T);mp=-np.ones(len(V),int);mp[used]=np.arange(len(used));V=V[used];T=mp[T];n=len(V)
P=V[T];N=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]);A2=np.linalg.norm(N,axis=1);ok=A2>1e-13;N/=np.maximum(A2,1e-13)[:,None]
print('verts',n,'tris',len(T),'degenerate',(~ok).sum())
# gradients of hat functions
G=np.stack([np.cross(N,P[:,2]-P[:,1]),np.cross(N,P[:,0]-P[:,2]),np.cross(N,P[:,1]-P[:,0])],1)/np.maximum(A2,1e-12)[:,None,None]
G[~ok]=0;A=A2/2
def stiff(D=None):
    """sum A * g_i^T D g_j"""
    r=[];c=[];v=[]
    for i in range(3):
        for j in range(3):
            w=np.einsum('ij,ij->i',G[:,i],G[:,j]) if D is None else np.einsum('ij,ij->i',G[:,i],D)*np.einsum('ij,ij->i',G[:,j],D)
            r.append(T[:,i]);c.append(T[:,j]);v.append(w*A)
    return coo_matrix((np.concatenate(v),(np.concatenate(r),np.concatenate(c))),(n,n)).tocsc()
L=stiff();ma=np.bincount(T.ravel(),np.repeat(A/3,3),n)+1e-14
wh=np.array([0,-.046,.960]);root=np.argmin(np.linalg.norm(V-wh,axis=1)+10*(V[:,2]<.948));print('root',V[root])
el=np.mean(np.linalg.norm(P[:,1]-P[:,0],axis=1));u0=np.zeros(n);seed=np.linalg.norm(V-V[root],axis=1)<.004;u0[seed]=1
t=(el*6)**2;u=splu((diags(ma)+t*L).tocsc()).solve(u0*ma)
g=np.einsum('ti,tid->td',np.log(np.maximum(u,1e-300))[T],G);X=g/np.maximum(np.linalg.norm(g,axis=1),1e-12)[:,None]*-1
div=np.zeros(n)
for i in range(3): np.add.at(div,T[:,i],A*np.einsum('ij,ij->i',G[:,i],X))
s=splu((L+diags(ma)*1e-6).tocsc()).solve(div);s-=s[root];s=-s if s.mean()<0 else s
vn=np.zeros((n,3))
for i in range(3): np.add.at(vn,T[:,i],N*A[:,None])
vn/=np.linalg.norm(vn,axis=1)[:,None]+1e-15
# flow and strand angle
g=np.einsum('ti,tid->td',s[T],G);X=g/np.maximum(np.linalg.norm(g,axis=1),1e-9)[:,None]
d=V-V[root];az=np.arctan2(d[:,0],-d[:,1]);ring=(s>.034)&(s<.038)&(vn[:,2]>0)
K=stiff(X)+1e-5*L+diags(np.where(ring,1e2,1e-9*ma))
lu=splu(K.tocsc());cs=lu.solve(np.where(ring,np.cos(az),0)*1e2);sn=lu.solve(np.where(ring,np.sin(az),0)*1e2)
r=np.hypot(cs,sn);print('s max',s.max(),'angle magnitude percentiles',np.percentile(r,[1,10,50,90]))
# locks: branches of the merge tree of s (from tips down to the saddle)
from collections import defaultdict
nb=defaultdict(set)
for a,b,c in T: nb[a]|={b,c};nb[b]|={a,c};nb[c]|={a,b}
o=np.argsort(-s);lab=-np.ones(n,int);par={};birth={};size=defaultdict(int);sad={}
def find(x):
    while par[x]!=x: par[x]=par[par[x]];x=par[x]
    return x
brn=-np.ones(n,int);PERS=.012;members=defaultdict(list);done={};notch=[]
for v in o:
    c={find(lab[w]) for w in nb[v] if lab[w]>=0}
    if not c: par[v]=v;birth[v]=s[v];lab[v]=v;members[v].append(v);continue
    c=sorted(c,key=lambda k:-birth[k]);m=c[0]
    for k in c[1:]:
        if birth[k]-s[v]>PERS and k not in done: done[k]=(s[v],list(members[k]));notch.append(v)
        if birth[m]-s[v]>PERS and m not in done and birth[k]-s[v]>PERS: done[m]=(s[v],list(members[m]))
        par[k]=m;members[m]+=members[k];members[k]=[]
    lab[v]=m;members[m].append(v)
k2=0;tips=[]
for k,(sv,mem) in sorted(done.items(),key=lambda e:-len(e[1][1])): brn[mem]=k2;tips.append((k2,k,len(mem),s[k]-sv));k2+=1
print('locks',k2);
np.savez('hfield.npz',V=V,T=T,TU=TU,TI=TI,TS=TS,s=s,cs=cs,sn=sn,br=brn,vn=vn,tips=np.array([(a,b) for a,b,_,_ in tips]),root=root,notch=np.array(notch))
ag=np.degrees(np.arctan2(sn,cs))
for a,b,c,e in tips: print(a,'ang %.0f s %.3f sad %.3f'%(ag[b],s[b],s[b]-e),np.round(V[b],3),c,round(float(e),3),end='\n')
