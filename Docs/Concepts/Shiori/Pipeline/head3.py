import sys;sys.path.insert(0,'__WORK__')
from base import *
from lib import *
import numpy as np,pickle
d=pickle.load(open('head2.pkl','rb'))
A,FA,tag=d['A'],d['FA'],d['tag']
n=len(A)
V=np.vstack([A,A*[-1,1,1],d['SV']]);F=list(FA)+[tuple(v+n for v in f[::-1]) for f in FA]+[tuple(v+2*n for v in f) for f in d['SF']]
V[np.abs(V[:,0])<1e-6,0]=0
# weld without merging the closed lips: only weld border/centre
keep=np.zeros(len(V),bool)
for i,t in enumerate(tag):
    c=abs(A[i][0])<1e-6
    if t[0]=='bord' or c: keep[i]=keep[i+n]=True
keep[2*n:]=True
from scipy.spatial import cKDTree
ix=np.where(keep)[0];t=cKDTree(V[ix]);r=np.arange(len(V))
lab=[None]*len(V)
for i,x in enumerate(tag): lab[i]=lab[i+n]=(x[0],x[1],x[2]) if x[0]=='mouth' else 0
for a,b in sorted(t.query_pairs(2e-6)):
    a,b=ix[a],ix[b]
    if lab[a]!=lab[b] and (lab[a] or lab[b]): continue
    r[max(a,b)]=min(r[a],r[b])
for i in range(len(r)):
    while r[r[i]]!=r[i]: r[i]=r[r[i]]
G=[tuple(int(r[v]) for v in f) for f in F];G=[tuple(v for j,v in enumerate(f) if v!=f[j-1]) for f in G];G=[f for f in G if len(set(f))>=3 and len(set(f))==len(f)]
from collections import Counter
ec=Counter()
for f in G:
    for a,b in zip(f,f[1:]+f[:1]): ec[(min(a,b),max(a,b))]+=1
print('edges>2',sum(v>2 for v in ec.values()),'open',sum(v==1 for v in ec.values()))
bpy.ops.wm.read_factory_settings(use_empty=True)
m=bpy.data.materials.new('s');m.use_nodes=True;b=m.node_tree.nodes['Principled BSDF'];b.inputs['Base Color'].default_value=(.9,.65,.55,1);b.inputs['Roughness'].default_value=.55
o=mkmesh('head',V,G,mat=m)
s,cam=scene(spp=12)
# eye balls just to look
for sx in(1,-1):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=d['ERad'],location=d['EC']*[sx,1,1],segments=48,ring_count=32);bpy.ops.object.shade_smooth()
P=[]
def S(nm,*a,**k):
    p=f'__WORK__/out/{nm}.png';shot(p,*a,**k);P.append(p)
for i,(y,p) in enumerate(((0,0),(40,0),(90,0),(-30,-30),(160,0),(0,40))): S(f'g{i}',(0,-.05,.875),.15,y,p,res=(800,800))
grid(P,'out/head3.png',3)
