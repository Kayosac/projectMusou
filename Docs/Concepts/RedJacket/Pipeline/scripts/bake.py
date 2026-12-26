import sys;sys.path.insert(0,'__WORK__')
import build as B;from base import *;import numpy as np,time,cv2
B.maps();M,obs=B.build(shapes=False)
s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=24;s.render.bake.margin=6;s.render.bake.use_clear=False
w=bpy.data.worlds.new('w');s.world=w;w.light_settings.distance=.045
def bake(objs,name,res):
    im=bpy.data.images.new('ao'+name,res,res);im.colorspace_settings.name='Non-Color';im.generated_color=(1,1,1,1)
    for o in objs:
        m=o.data.materials[0];nt=m.node_tree;n=nt.nodes.new('ShaderNodeTexImage');n.image=im;nt.nodes.active=n
        for x in bpy.context.selected_objects: x.select_set(False)
        o.select_set(True);bpy.context.view_layer.objects.active=o;t=time.time();bpy.ops.object.bake(type='AO');print(o.name,time.time()-t,flush=True)
    a=np.array(im.pixels[:],np.float32).reshape(res,res,4)[::-1,:,0];a=cv2.bilateralFilter(a,5,.12,2);cv2.imwrite(f'ao_{name}.png',(a*255).clip(0,255).astype(np.uint8))
# face: brows, lashes, highlight and blush move with the shapes, so they must not leave a shadow in the skin texture
import bmesh
pt=M['Face']['part'];o=obs['Face'];bm=bmesh.new();bm.from_mesh(o.data);bm.faces.ensure_lookup_table();assert len(bm.faces)==len(pt),(len(bm.faces),len(pt))
bmesh.ops.delete(bm,geom=[f for f,p in zip(bm.faces,pt) if str(p) in('lash','brow','hl','blush')],context='FACES');bm.to_mesh(o.data);bm.free()
if 'faceonly' not in sys.argv: bake([obs['Body'],obs['Hair']],'body',2048)
obs['Hair'].hide_render=True;bake([o],'face',2048)
