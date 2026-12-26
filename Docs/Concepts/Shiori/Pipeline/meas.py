import sys;sys.path.insert(0,'__WORK__')
from base import *;import cv2
r=cv2.imread('ref.png').astype(int);g=r.sum(2)/3;U=1/1512
print('ref jaw, her left side')
for z in np.arange(.820,.870,.003):
    py=11+(1-z)/U;y=int(round(py));row=g[y-0:y+1].mean(0);s=512
    # first strong dark line going right from the centre, past the mouth
    for x in range(s+2,s+90):
        if row[x]<120 and (x-512)*U>.004+max(0,(z-.8187))*1.2 : print(round(z,4),round((x-512)*U,4),r[y,x][::-1]);break
V,F,UV,isl,cid=load()
q=[i for i in range(len(F)) if isl[i] in(104,135)]
S=sorted({v for i in q for v in F[i]});P=V[S];print('skin verts',len(P))
from scipy.spatial import cKDTree
d=cKDTree(P).query(P*[-1,1,1])[0];print('asym mean',d.mean(),'max',d.max())
fr=[i for i in range(len(F)) if isl[i]==104];S=sorted({v for i in fr for v in F[i]});P=V[S]
print('model silhouette of the front skin (half width by z, y at that point) and centre profile')
E=[(V[a],V[b]) for i in fr for a,b in zip(F[i],F[i][1:]+F[i][:1])]
for z in np.arange(.806,.93,.006):
    X=[];C=[]
    for a,b in E:
        if (a[2]-z)*(b[2]-z)<=0 and a[2]!=b[2]:
            t=(z-a[2])/(b[2]-a[2]);p=a+(b-a)*t;X.append(p)
        if a[0]*b[0]<=0 and abs(a[0])<.004 and abs(b[0])<.004: pass
    X=np.array(X);k=X[:,0].argmax();c=X[np.abs(X[:,0])<.0025];print(round(z,3),'x',X[k].round(4)[:2],'right',X[X[:,0].argmin()].round(4)[:2],'centre y',c[:,1].min().round(4) if len(c) else None)
