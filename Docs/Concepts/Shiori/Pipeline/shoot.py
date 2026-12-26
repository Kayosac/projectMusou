"""python3 shoot.py strip|film [clips] : render clips on the finished rig"""
import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,pickle,numpy as np,os
from mathutils import Vector
from posecheck import basis
mode=sys.argv[1];names=sys.argv[2].split(',');M,obs,ao,nmap=A.setup();H=A.SC;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
s,cam=scene(spp=8,world=(.90,.90,.94),sun=1.7);s.cycles.use_denoising=True;s.render.image_settings.file_format='JPEG';s.render.image_settings.quality=95
# soft floor
me=bpy.data.meshes.new('fl');me.from_pydata([(-90,-90,0),(90,-90,0),(90,90,0),(-90,90,0)],[],[(0,1,2,3)]);fl=bpy.data.objects.new('fl',me);s.collection.objects.link(fl);m=bpy.data.materials.new('fl');m.use_nodes=True;m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(.80,.80,.86,1);m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value=1;me.materials.append(m)
kb=obs['Face'].data.shape_keys.key_blocks
def setf(f):
    for k in kb[1:]: k.value=float(np.clip(f.get(k.name,0),0,1))
CAM=dict(Idle=(18,6),Talk=(-24,6),Walk=(38,7),Greet=(-14,6),Twirl=(10,7),Worry=(16,4),Point=(6,6))
for n in names:
    W,F=pickle.load(open(f'clip_{n}.pkl','rb'));y,p=CAM[n]
    if mode=='strip':
        P=[]
        for t in range(0,120,10):
            basis(rest,ao,nmap,W[t],H);setf(F[t]);f=f'__WORK__/out/st_{n}_{t}.jpg';shot(f,(0,0,.50*H),1.10*H,y,p,res=(400,480),dist=6);P.append(f)
        import cv2;grid(P,f'__WORK__/out/strip_{n}.jpg',12)
    else:
        os.makedirs(f'film/{n}',exist_ok=True)
        for t in range(0,120,2):
            basis(rest,ao,nmap,W[t],H);setf(F[t]);shot(f'__WORK__/film/{n}/{t:03d}.jpg',(0,0,.50*H),1.10*H,y,p,res=(420,504),dist=6)
    print(n,flush=True)
