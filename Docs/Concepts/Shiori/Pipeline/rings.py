"""rings on the skirt: contours of the concept, unrolled around the skirt, closed as ellipses that run round the side -> rings.npy"""
import sys;sys.path.insert(0,'__WORK__')
import bpy,numpy as np,cv2,pickle
from scipy import ndimage as ni
from mathutils import Vector
from mathutils.bvhtree import BVHTree
r=cv2.cvtColor(cv2.imread('ref.png'),cv2.COLOR_BGR2RGB).astype(int);U=1/1512
m=(r[...,0]>205)&(r[...,2]>175)&(r[...,2]<235)&(r[...,0]-r[...,2]>8);yy,xx=np.mgrid[0:r.shape[0],0:r.shape[1]];X=(xx-512)*U;Z=1-(yy-11)*U
m&=(Z<.36)&(Z>.19)&(X>-.10)&(X<.16)
lab,n=ni.label(ni.binary_closing(m,iterations=2));c=np.bincount(lab.ravel());c[0]=0
B=pickle.load(open('body1.pkl','rb'))['body'];q=[i for i in range(len(B['F'])) if B['isl'][i] in(75,143)];bv=BVHTree.FromPolygons([tuple(v) for v in B['V']],[B['F'][i] for i in q])
V=B['V'];sv=np.array(sorted({v for i in q for v in B['F'][i]}));p=V[sv];p=p[(p[:,2]>.22)&(p[:,2]<.34)];CY=(p[:,1].min()+p[:,1].max())/2;print('axis y',CY)
R0=.15
def unroll(P): return np.arctan2(P[...,0],-(P[...,1]-CY))*R0
out=[]
for k in np.argsort(-c)[:3]:
    if c[k]<150: continue
    comp=(lab==k).astype(np.uint8);h,_=cv2.findContours(comp,cv2.RETR_EXTERNAL,cv2.CHAIN_APPROX_NONE);h=max(h,key=len)[:,0]
    pts=[]
    for x,y in h:
        a=(x-512)*U;z=1-(y-11)*U;hit=bv.ray_cast(Vector((a,-.4,z)),Vector((0,1,0)))
        if hit[0] is None or hit[1].y>-.10: continue
        pts.append((unroll(np.array(hit[0])),z,x,y))
    pts=np.array(pts);cen=pts[:,:2].mean(0);print('ring',c[k],len(pts),pts[:,:2].min(0).round(3),pts[:,:2].max(0).round(3));out.append(pts)
np.save('rings_raw.npy',np.array(out,dtype=object),allow_pickle=True)
import matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
fig,ax=plt.subplots(figsize=(14,8))
for p in out: ax.plot(p[:,0],p[:,1],'.',ms=2)
ax.set_aspect('equal');ax.grid();plt.savefig('out/rings.png',dpi=60)
from scipy.ndimage import gaussian_filter1d as g1
E=[]
for k,pts in enumerate(out):
    Q=pts[:,:2];n=len(Q);keep=Q[:,0]<.180
    s0=[i for i in range(n) if keep[i] and not keep[i-1]];runs=[]
    for a in s0:
        r_=[a];
        while keep[(r_[-1]+1)%n] and len(r_)<n: r_.append((r_[-1]+1)%n)
        runs.append(Q[r_])
    runs=sorted(runs,key=lambda q:q[:,0].min())[:2];R=[]
    for q in runs:
        q=q if q[0,1]>q[-1,1] else q[::-1]
        L=np.r_[0,np.cumsum(np.linalg.norm(np.diff(q,axis=0),axis=1))];t=np.linspace(0,L[-1],300);q=np.c_[np.interp(t,L,q[:,0]),np.interp(t,L,q[:,1])];q=np.c_[g1(q[:,0],2.5,mode='nearest'),g1(q[:,1],2.5,mode='nearest')]
        R.append(q)
    # close on the side of the skirt: one smooth cubic, mirrored in spirit of the left end
    B2=[]
    for j,q in enumerate(R):
        a,b=q[0],q[-1];ta=(q[0]-q[14]);tb=(q[-1]-q[-15]);ta/=np.linalg.norm(ta);tb/=np.linalg.norm(tb);h=[.100,.072,.044][k]-(.004 if j else 0);t=np.linspace(0,1,120)[1:-1,None]
        ca=a+ta*h*1.25;cb=b+tb*h*1.05;c=(1-t)**3*b+3*(1-t)**2*t*cb+3*(1-t)*t*t*ca+t**3*a;B2.append(np.vstack([q,c]))
    E.append(B2);print('ring',[ (x.min(0).round(3),x.max(0).round(3)) for x in B2])
np.save('rings.npy',np.array(E,float));np.save('rings_axis.npy',np.array([CY,R0]))
for o,i in E:
    for p in(o,i): ax.plot(np.r_[p[:,0],p[0,0]],np.r_[p[:,1],p[0,1]],'k',lw=.8)
plt.savefig('out/rings.png',dpi=60)
