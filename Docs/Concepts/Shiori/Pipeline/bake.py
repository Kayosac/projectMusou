import sys;sys.path.insert(0,'__WORK__')
import build as B;from base import *;import numpy as np,time,cv2
B.maps();M,obs=B.build(shapes=False)
s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=24;s.render.bake.margin=6;s.render.bake.use_clear=False
w=bpy.data.worlds.new('w');s.world=w;w.light_settings.distance=.045
def bake(groups,name,res):
    """every group is baked alone, so that what moves (arms over the skirt, legs, hair) leaves no shadow on its neighbour"""
    im=bpy.data.images.new('ao'+name,res,res);im.colorspace_settings.name='Non-Color';im.generated_color=(1,1,1,1);al=[o for g in groups for o in g]
    for g in groups:
        for o in al: o.hide_render=o not in g
        for o in g:
            m=o.data.materials[0];nt=m.node_tree;n=nt.nodes.new('ShaderNodeTexImage');n.image=im;nt.nodes.active=n
            for x in bpy.context.selected_objects: x.select_set(False)
            o.select_set(True);bpy.context.view_layer.objects.active=o;t=time.time();bpy.ops.object.bake(type='AO');print(o.name,time.time()-t,flush=True)
    a=np.array(im.pixels[:],np.float32).reshape(res,res,4)[::-1,:,0];a=cv2.bilateralFilter(a,7,.15,3);cv2.imwrite(f'ao_{name}.png',(a*255).clip(0,255).astype(np.uint8))
def split(o,part,names):
    import bmesh
    r=[]
    for nm,ids in names:
        c=o.copy();c.data=o.data.copy();c.name=nm;s.collection.objects.link(c);bm=bmesh.new();bm.from_mesh(c.data);bm.faces.ensure_lookup_table();k=np.isin(part,ids);bmesh.ops.delete(bm,geom=[f for f,q in zip(bm.faces,k) if not q],context='FACES');bm.to_mesh(c.data);bm.free();r.append(c)
    o.hide_render=True;return r
# face: brows, lashes, highlight and blush move with the shapes, so they must not leave a shadow in the skin texture
import bmesh
pt=M['Face']['part'];o=obs['Face'];bm=bmesh.new();bm.from_mesh(o.data);bm.faces.ensure_lookup_table();assert len(bm.faces)==len(pt),(len(bm.faces),len(pt))
bmesh.ops.delete(bm,geom=[f for f,p in zip(bm.faces,pt) if str(p) in('lash','brow','hl','blush')],context='FACES');bm.to_mesh(o.data);bm.free()
if 'faceonly' not in sys.argv:
    o.hide_render=True;pb=M['Body']['part'];cid=np.load('cid.npy');i0=np.load('isl.npy');co=lambda *q:[str(i) for i in sorted(set(i0[np.isin(cid,q)]))]
    arms=co(0,15,4,16)+['85','126','5','45','lining_cuff'];legs=co(2,13,22,23,25,26)+['buckle_L','buckle_R'];hs=['headset','hairband'];rest=[p for p in set(pb) if p not in arms+legs+hs]
    A,L,HS,T=split(obs['Body'],pb,[('arms',arms),('legs',legs),('headset',hs),('torso',rest)]);bake([[A],[L],[HS],[T],[obs['Hair']]],'body',2048)
    for x in(A,L,HS,T,obs['Hair']): x.hide_render=True
    o.hide_render=False
else: obs['Hair'].hide_render=obs['Body'].hide_render=True
bake([[o]],'face',2048)
