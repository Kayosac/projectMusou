import sys;sys.path.insert(0,'__WORK__')
import os,cv2,numpy as np
from PIL import Image,ImageDraw,ImageFont
import build as B;from lib import *;import bpy
F=[p for p in('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf','/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf') if os.path.exists(p)]
font=lambda n:ImageFont.truetype(F[0],n)
def label(im,t,xy,n=20,c=(40,34,36)):
    p=Image.fromarray(im[:,:,::-1]);ImageDraw.Draw(p).text(xy,t,font=font(n),fill=c);return np.array(p)[:,:,::-1].copy()
def world(s):
    w=bpy.data.worlds.new('w');s.world=w;w.use_nodes=True;nt=w.node_tree;b=nt.nodes['Background'];b.inputs[0].default_value=(.68,.63,.62,1);lp=nt.nodes.new('ShaderNodeLightPath');mr=nt.nodes.new('ShaderNodeMapRange');mr.inputs['To Min'].default_value=.78;nt.links.new(lp.outputs['Is Camera Ray'],mr.inputs['Value']);nt.links.new(mr.outputs[0],b.inputs[1])
def prep(spp):
    s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.samples=spp;s.cycles.use_denoising=True;s.cycles.max_bounces=4;s.view_settings.view_transform='Standard';world(s)
    l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN'));l.data.energy=2.0;l.data.angle=.15;l.rotation_euler=(.85,.1,.55);s.collection.objects.link(l)
    c=bpy.data.objects.new('cam',bpy.data.cameras.new('cam'));s.collection.objects.link(c);s.camera=c;c.data.type='ORTHO';c.data.clip_start=.001;s.render.use_persistent_data=True;return s
which=sys.argv[1]
def shots(tag,spp):
    s=prep(spp);o=[]
    for i,(c,z,y,p,r) in enumerate((((0,0,.5),1.03,0,0,(560,1120)),((0,0,.5),1.03,180,0,(560,1120)),((.004,0,.915),.185,0,0,(560,560)),((.004,0,.905),.15,35,0,(560,560)),((0,0,.74),.27,0,0,(560,560)),((0,0,.72),.27,180,0,(560,560)))):
        f=f'__WORK__/out/{tag}{i}.png'
        cam=s.camera;sz=z
        if r[1]>r[0]: sz=z
        shot(f,c,sz,y,p,res=r);o.append(cv2.imread(f))
    return o
if which=='after':
    M,obs=B.build();obs['Face'].data.shape_keys.key_blocks['Mouth_Parted'].value=.5
    shots('aft',32)
if which=='before':
    bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath='raw/model.fbx');rawtex();shots('bef',32)
if which=='keys':
    M,obs=B.build();s=prep(20);obs['Hair'].hide_render=True;kb=obs['Face'].data.shape_keys.key_blocks
    # scalp off: it only exists to hide gaps under the hair
    LR=lambda n,v=1:{n+'_L':v,n+'_R':v}
    L=[('Basis',{})]+[(n,LR(n)) for n in('Blink','EyeJoy','EyeWide','EyeAngry','EyeHalf','LidLowerUp')]+[('IrisSmall',{'IrisSmall':1})]+[(n,{n:1}) for n in('BrowAngry','BrowSad')]+[(n,LR(n)) for n in('BrowUp','BrowDown')]+[(k.name,{k.name:1}) for k in kb if k.name.startswith('Mouth')]+[('TongueOut + A',{'TongueOut':1,'Mouth_A':.6}),('Blush',{'Blush':1})]
    I=[]
    for n,d in L:
        for k in kb[1:]: k.value=d.get(k.name,0)
        f='__WORK__/out/k.png';shot(f,(0,0,.888),.098,12 if n.startswith(('Mouth','Tongue')) else 0,0,res=(300,300));I.append(label(cv2.imread(f),n+(' L/R' if n+'_L' in kb else ''),(8,6),15))
    while len(I)%7: I.append(np.full_like(I[0],214))
    cv2.imwrite('__WORK__/out/keys.png',np.vstack([np.hstack(I[k:k+7]) for k in range(0,len(I),7)]))
if which=='cmp':
    rows=[]
    for t,nm in(('bef','было'),('aft','стало')):
        o=[cv2.imread(f'__WORK__/out/{t}{i}.png') for i in range(6)];a=np.hstack([o[0],o[1],np.vstack([o[2],o[4]]),np.vstack([o[3],o[5]])]);rows.append(label(a,nm,(18,14),34))
    im=np.vstack(rows);cv2.imwrite('__WORK__/out/before_after.png',im)
