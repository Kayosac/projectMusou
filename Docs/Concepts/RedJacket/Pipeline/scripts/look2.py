import sys;sys.path.insert(0,'__WORK__')
import bpy,bmesh,numpy as np,cv2;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
o=bpy.data.objects[0];me=o.data
s,cam=scene(spp=12)
tex=cv2.cvtColor(cv2.imread('raw/tex/base.jpg'),cv2.COLOR_BGR2RGB)
uv=np.zeros(len(me.loops)*2);me.uv_layers[0].data.foreach_get('uv',uv);uv=uv.reshape(-1,2)
col=np.zeros((len(me.polygons),3));cen=np.zeros((len(me.polygons),3))
for p in me.polygons:
    U=uv[list(p.loop_indices)];c=U.mean(0)
    pts=[c]+[c*.4+u*.6 for u in U]
    cs=[tex[int((1-v)*1023)%1024,int(u*1023)%1024] for u,v in pts]
    col[p.index]=np.mean(cs,0);cen[p.index]=p.center
np.save('fcol.npy',col);np.save('fcen.npy',cen)
r,g,b=col.T
lilac=(b>g*1.0)&(r-b<25)&(r>120)
skin=(r>170)&(g>120)&(r-b>30)
z=cen[:,2]
hair=(z>.84)&~skin
cid=np.load('cid.npy')
print({c:(int((cid==c).sum()),col[cid==c].mean(0).round()) for c in np.unique(cid)})
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table()
big=np.bincount(cid).argmax()
bmesh.ops.delete(bm,geom=[bm.faces[i] for i in range(len(col)) if hair[i] and cid[i]==big],context='FACES')
bm.to_mesh(me)
P=[]
def S(n,*a,**k):
    p=f'__WORK__/out/{n}.png';shot(p,*a,**k);P.append(p)
for i,y in enumerate((0,40,-40,90,-90,180)): S(f'f{i}',(0,0,.905),.12,y,0,res=(900,900))
grid(P,'out/faceonly.png',3)
