import sys;sys.path.insert(0,'__WORK__')
import build as B;from lib import *;import cv2,numpy as np
M,obs=B.build();s,cam=scene(spp=20,world=(.95,.93,.92),sun=1.5);s.cycles.use_denoising=True;P=[]
obs['Face'].data.shape_keys.key_blocks['Mouth_Parted'].value=.4
for i,(y,p) in enumerate(((0,0),(-60,0),(-85,-5),(-120,0),(110,0),(-30,-35))): f=f'__WORK__/out/hv{i}.png';shot(f,(0,0,.893),.135,y,p,res=(640,640));P.append(f)
grid(P,'out/headview.png',3)
