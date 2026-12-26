import sys;sys.path.insert(0,'__WORK__')
import bpy,bmesh,colorsys,random,numpy as np;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
o=bpy.data.objects[0];me=o.data
s,cam=scene()
# component id color
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table()
seen={};n=0
for f in bm.faces:
    if f.index in seen: continue
    st=[f];seen[f.index]=n
    while st:
        x=st.pop()
        for v in x.verts:
            for y in v.link_faces:
                if y.index not in seen: seen[y.index]=n;st.append(y)
    n+=1
cid=np.array([seen[i] for i in range(len(me.polygons))]);np.save('cid.npy',cid)
random.seed(3)
cols=[colorsys.hsv_to_rgb(random.random(),.55,.9) for _ in range(n)];cols[cid[0]]=(.75,.75,.75)
big=np.bincount(cid).argmax();cols[big]=(.7,.7,.7)
mats=[]
me.materials.clear()
for i in range(n):
    m=bpy.data.materials.new(f'c{i}');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];b.inputs['Roughness'].default_value=.8
    w=nt.nodes.new('ShaderNodeWireframe');w.use_pixel_size=True;w.inputs[0].default_value=.6
    mx=nt.nodes.new('ShaderNodeMix');mx.data_type='RGBA';mx.inputs['A'].default_value=(*cols[i],1);mx.inputs['B'].default_value=(.02,.02,.05,1)
    nt.links.new(w.outputs[0],mx.inputs['Factor']);nt.links.new(mx.outputs['Result'],b.inputs['Base Color'])
    me.materials.append(m)
me.polygons.foreach_set('material_index',cid.astype(np.int32))
P=[]
def S(n,*a,**k):
    p=f'__WORK__/out/{n}.png';shot(p,*a,**k);P.append(p)
R=(1000,1000)
S('w0',(.0,0,.92),.16,0,0,res=R);S('w1',(0,0,.92),.16,40,0,res=R);S('w2',(0,0,.92),.16,90,0,res=R)
grid(P,'out/wirehead.png',3);P=[]
S('w3',(0,0,.5),1,0,0,res=(1400,1400));S('w4',(0,0,.5),1,180,0,res=(1400,1400));grid(P,'out/wirefull.png',2);P=[]
S('w5',(.41,0,.78),.16,0,90,res=R);S('w6',(.41,0,.78),.16,0,-90,res=R);S('w7',(.41,0,.78),.16,-30,20,res=R);grid(P,'out/wirehand.png',3)
