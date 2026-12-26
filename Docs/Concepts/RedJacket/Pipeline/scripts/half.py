import bpy,bmesh,numpy as np
import matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
from matplotlib.collections import PolyCollection
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
me=bpy.data.objects[0].data
isl=np.load('isl.npy')
V=np.array([v.co[:] for v in me.vertices]);F=[tuple(p.vertices) for p in me.polygons];N=np.array([p.normal[:] for p in me.polygons])
ids=[23,99,103,105,96,11,49,21,20,22,104,95,16,17]
C=np.array([V[list(f)].mean(0) for f in F])
fig,ax=plt.subplots(1,3,figsize=(33,13))
cm=plt.get_cmap('tab20')
for k,(a,b,s) in enumerate(((0,2,1),(1,2,-1),(0,1,1))):
    for j,i in enumerate(ids):
        fs=[q for q in np.where(isl==i)[0] if C[q,0]<.002]
        if k==0: fs=[q for q in fs if N[q,1]<.3]
        if k==1: fs=[q for q in fs if N[q,0]<.3]
        if k==2: fs=[q for q in fs if N[q,2]<0]
        if not fs: continue
        ax[k].add_collection(PolyCollection([V[list(F[q])][:,[a,b]] for q in fs],facecolor=(*cm(j%20)[:3],.35),edgecolor='k',lw=.5))
        c=C[fs].mean(0);ax[k].text(c[a],c[b],str(i),fontsize=16,color='r')
        if i==23:
            for v in {v for q in fs for v in F[q]}: ax[k].text(V[v,a],V[v,b],str(v),fontsize=5)
    ax[k].autoscale();ax[k].set_aspect('equal')
plt.tight_layout();plt.savefig('out/half.png',dpi=70)
q=np.where(isl==23)[0];x=[(V[list(F[i])][:,0].min()<-1e-4)&(V[list(F[i])][:,0].max()>1e-4) for i in q];print('cross',sum(x),len(q))
