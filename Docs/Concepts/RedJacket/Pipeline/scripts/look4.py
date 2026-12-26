import sys;sys.path.insert(0,'__WORK__')
import bpy,bmesh,numpy as np;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
o=bpy.data.objects[0];me=o.data
s,cam=scene(spp=10)
isl=np.load('isl.npy')
HAIR=[9,12,13,14,15,16,27,28,29,30,31,32,33,57,68,69,70,71,72,95,100,101,106,140,157,171,172,173,176,177,178,179,20,21,22,104,11,96]
im=bpy.data.images.load('__WORK__/up_base.png')
m=bpy.data.materials.new('h');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];b.inputs['Roughness'].default_value=.6
t=nt.nodes.new('ShaderNodeTexImage');t.image=im
g=nt.nodes.new('ShaderNodeNewGeometry');mx=nt.nodes.new('ShaderNodeMix');mx.data_type='RGBA';mx.inputs['B'].default_value=(0,1,0,1)
nt.links.new(g.outputs['Backfacing'],mx.inputs['Factor']);nt.links.new(t.outputs[0],mx.inputs['A']);nt.links.new(mx.outputs['Result'],b.inputs['Base Color'])
me.materials.clear();me.materials.append(m)
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table()
for f in bm.faces: f.material_index=0
bmesh.ops.delete(bm,geom=[bm.faces[i] for i in range(len(isl)) if isl[i] not in HAIR],context='FACES')
print('hair faces',len(bm.faces),'tris',sum(len(f.verts)-2 for f in bm.faces),'open',sum(e.is_boundary for e in bm.edges))
bm.to_mesh(me)
P=[]
def S(n,*a,**k):
    p=f'__WORK__/out/{n}.png';shot(p,*a,**k);P.append(p)
for i,(y,p) in enumerate(((0,0),(60,0),(-60,0),(180,0),(0,-50),(0,70))): S(f'g{i}',(0,-.005,.92),.2,y,p,res=(900,900))
grid(P,'out/hair0.png',3)
