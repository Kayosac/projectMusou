import sys;sys.path.insert(0,'__WORK__')
import build as B;from lib import *;import bpy
M,obs=B.build();s,cam=scene(spp=20,world=(.95,.93,.92),sun=1.4);s.cycles.use_denoising=True;kb=obs['Face'].data.shape_keys.key_blocks;P=[]
for i,(y,k) in enumerate(((20,{}),(20,{'Blink_L':1,'Blink_R':1}),(20,{'EyeJoy_L':1,'EyeJoy_R':1}))):
    for x in kb[1:]: x.value=k.get(x.name,0)
    f=f'__WORK__/out/lv{i}.png';shot(f,(.0,-.06,.872),.10,y,0,res=(760,420));P.append(f)
grid(P,'out/lv.png',3)
