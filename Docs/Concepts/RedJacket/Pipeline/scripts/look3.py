import sys;sys.path.insert(0,'__WORK__')
import bpy,bmesh,numpy as np,colorsys;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
o=bpy.data.objects[0];me=o.data
s,cam=scene(spp=8)
isl=np.load('isl.npy')
keep=[23,48,49,17,97,98,138,139,99,168,102,51,103,105,50,153,56,61,154,19,142,52,18,96,175,29,12,171]
def mat(c):
    m=bpy.data.materials.new('c');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];b.inputs['Roughness'].default_value=.8
    w=nt.nodes.new('ShaderNodeWireframe');w.use_pixel_size=True;w.inputs[0].default_value=1
    mx=nt.nodes.new('ShaderNodeMix');mx.data_type='RGBA';mx.inputs['A'].default_value=(*c,1);mx.inputs['B'].default_value=(.02,.02,.05,1)
    nt.links.new(w.outputs[0],mx.inputs['Factor']);nt.links.new(mx.outputs['Result'],b.inputs['Base Color']);return m
me.materials.clear()
for k,i in enumerate(keep): me.materials.append(mat(colorsys.hsv_to_rgb(k*.381966%1,.5 if i!=23 else 0,.9)))
mi=np.zeros(len(me.polygons),np.int32)
for k,i in enumerate(keep): mi[isl==i]=k
me.polygons.foreach_set('material_index',mi)
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table()
bmesh.ops.delete(bm,geom=[bm.faces[i] for i in range(len(isl)) if isl[i] not in keep],context='FACES')
bm.to_mesh(me)
P=[]
def S(n,*a,**k):
    p=f'__WORK__/out/{n}.png';shot(p,*a,**k);P.append(p)
for i,(y,p) in enumerate(((0,0),(45,0),(90,0),(-90,0),(180,0),(0,-50))): S(f'g{i}',(0,0,.89),.13,y,p,res=(1000,1000))
grid(P,'out/skinhead.png',3)
