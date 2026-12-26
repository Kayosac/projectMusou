import bpy
import pickle,numpy as np
from mathutils.bvhtree import BVHTree
from mathutils import Vector
h=pickle.load(open('head4.pkl','rb'));P={p[0]:p for p in h['parts']};V,G=P['skin'][1],P['skin'][2];tag=h['tag']
T=np.array([t for q in G for t in ((q[0],q[i],q[i+1]) for i in range(1,len(q)-1))])
def ar(P_):
    a=P_[T[:,1]][:,[0,2]]-P_[T[:,0]][:,[0,2]];b=P_[T[:,2]][:,[0,2]]-P_[T[:,0]][:,[0,2]];return a[:,0]*b[:,1]-a[:,1]*b[:,0]
SK=np.array([not any(tag[v][0]=='mouth' and tag[v][1]==0 for v in t) for t in T]);T=T[SK]
b0=BVHTree.FromPolygons([tuple(v) for v in V],[tuple(q) for q in G])
for s in h['names']:
    if s.startswith('Mouth') or s=='TongueOut':
        d=h['shapes'][s]['skin'];l=np.linalg.norm(d,axis=1);m=l>1e-7;o=''
        if m.any():
            t=m[T].any(1);x,y=ar(V)[t],ar(V+d)[t];ok=np.abs(x)>1e-8
            # deviation of the deformed skin from the rest surface (0 = the face shape is untouched)
            sk=[v for v in np.where(m)[0] if tag[v][0]!='mouth' or tag[v][1]>=3];dev=max(b0.find_nearest(Vector(V[v]+d[v]))[3] for v in sk)
            if s in('Mouth_Shout','Mouth_Grin','Mouth_Smile'):
                for t_ in T[t][ok][(x[ok]*y[ok]<0)][:14]: print('   ',[tag[v][:3] for v in t_],np.round(V[t_][:,[0,2]],4).tolist())
            o=f"moved {m.sum():4d} z {V[m,2].min():.4f}..{V[m,2].max():.4f} |x|<{np.abs(V[m,0]).max():.4f} flips {(x[ok]*y[ok]<0).sum()} min {np.min(y[ok]/x[ok]):.2f} surf dev {dev*1750:.2f}mm"
        # interior parts must stay behind the skin
        bs=BVHTree.FromPolygons([tuple(v) for v in V+d],[tuple(q) for q in G]);bad={}
        for k in('cavity','teethU','teethL','tongue'):
            W=P[k][1]+h['shapes'][s][k];n=0
            for v in W[(27 if k=='cavity' else 0):]:
                q=bs.ray_cast(Vector(v)+Vector((0,-.0002,0)),Vector((0,1,0)));fr=bs.ray_cast(Vector(v),Vector((0,-1,0)));lo=bs.find_nearest(Vector(v))
                n+=q[0] is not None and q[3]<.02 and q[1].y<-.2 and q[3]>.0003
            if n: bad[k]=n
        print(f"{s:14s}",o,'outside:',bad)
