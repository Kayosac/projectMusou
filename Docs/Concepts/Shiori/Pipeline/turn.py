import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,pickle,numpy as np,os
from posecheck import basis
M,obs,ao,nmap=A.setup();H=A.SC;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
s,cam=scene(spp=8,world=(.90,.90,.94),sun=1.7);s.cycles.use_denoising=True;s.render.image_settings.file_format='JPEG';s.render.image_settings.quality=95
me=bpy.data.meshes.new('fl');me.from_pydata([(-90,-90,0),(90,-90,0),(90,90,0),(-90,90,0)],[],[(0,1,2,3)]);fl=bpy.data.objects.new('fl',me);s.collection.objects.link(fl);m=bpy.data.materials.new('fl');m.use_nodes=True;m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(.80,.80,.86,1);m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value=1;me.materials.append(m)
sun=bpy.data.objects['l'];import math,mathutils;base=sun.rotation_euler.to_matrix();os.makedirs('film/Turn',exist_ok=True)
W,F=pickle.load(open('clip_Idle.pkl','rb'));basis(rest,ao,nmap,W[4],H);kb=obs['Face'].data.shape_keys.key_blocks
for k in kb[1:]: k.value=float(F[4].get(k.name,0))
for i in range(60):
    y=i*6;sun.rotation_euler=(mathutils.Matrix.Rotation(math.radians(y),3,'Z')@base).to_euler();shot(f'__WORK__/film/Turn/{i*2:03d}.jpg',(0,0,.50*H),1.10*H,y,6,res=(420,504),dist=6)
