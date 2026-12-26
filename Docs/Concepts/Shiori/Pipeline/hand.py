"""finger joints from the hand mesh: geodesic distance from the wrist gives 5 tips, slices along each finger give its axis"""
import sys;sys.path.insert(0,'__WORK__')
import numpy as np,pickle
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from collections import defaultdict
def hand(V,F):
    v=np.unique([i for f in F for i in f]);mp={a:i for i,a in enumerate(v)};P=V[v];e=set()
    for f in F:
        n=len(f)
        for i in range(n):
            for j in range(i+1,n): a,b=mp[f[i]],mp[f[j]];e.add((min(a,b),max(a,b)))
    e=np.array(list(e));w=np.linalg.norm(P[e[:,0]]-P[e[:,1]],axis=1);n=len(P);G=coo_matrix((w,(e[:,0],e[:,1])),(n,n)).tocsr();G=G+G.T
    c=P.mean(0);U,S,Vt=np.linalg.svd(P-c);ax=Vt[0];ax=ax if ax[2]<0 else -ax                 # along the hand, down to the fingers
    t=(P-c)@ax;wr=np.where(t<np.percentile(t,4))[0];d=dijkstra(G,indices=wr).min(0)
    nb=defaultdict(list)
    for a,b in e: nb[a].append(b);nb[b].append(a)
    mx=[i for i in range(n) if all(d[i]>=d[j] for j in nb[i])];mx.sort(key=lambda i:-d[i]);tips=[]
    for i in mx:
        if all(np.linalg.norm(P[i]-P[j])>.006 for j in tips): tips.append(i)
        if len(tips)==5: break
    return P,G,d,tips,ax,c,t
if __name__=='__main__':
    M=pickle.load(open('mesh.pkl','rb'))['Body'];cid=np.load('cid.npy');isl=np.load('isl.npy');h=set(str(i) for i in set(isl[cid==15]))
    F=[f for f,p in zip(M['F'],M['part']) if p in h];P,G,d,tips,ax,c,t=hand(M['V'],F);print('verts',len(P),'axis',ax.round(3),'centre',c.round(3),'len',np.ptp(t).round(4))
    for i in tips: print('tip',P[i].round(4),'geo',d[i].round(4))
    D=dijkstra(G,indices=tips)
    for k in range(5):
        r=[]
        for q in np.arange(.002,.040,.004):
            m=(np.abs(D[k]-q)<.0035)
            if m.sum(): r.append((round(q,3),int(m.sum()),P[m].mean(0).round(4).tolist(),round(float(np.linalg.norm(P[m]-P[m].mean(0),axis=1).max()),4)))
        print(k,*r,sep='\n   ')
    # arm sections
    B=M;sl=np.unique([i for f,p in zip(B['F'],B['part']) if p in('126',) for i in f]);Q=B['V'][sl];print('sleeve box',Q.min(0).round(3),Q.max(0).round(3))
    a=np.array([.075,-.030,.745]);w=P[t<np.percentile(t,5)].mean(0);print('wrist',w.round(4))
    for s in np.linspace(0,1,9):
        p=a+(w-a)*s;u=(w-a)/np.linalg.norm(w-a);m=np.abs((Q-p)@u)<.008
        if m.sum(): q=Q[m];print(round(s,2),q.mean(0).round(4),q.min(0).round(3),q.max(0).round(3))
