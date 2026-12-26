import sys;sys.path.insert(0,'__WORK__')
import build as B;from lib import *;import cv2,numpy as np
B.maps();M,obs=B.build();s,cam=scene(spp=48,world=(.95,.93,.92),sun=1.5)
s.cycles.use_denoising=True
kb=obs['Face'].data.shape_keys.key_blocks;kb['Mouth_Parted'].value=.75
U=1/863
def S(n,x0,y0,x1,y1,k):
    cx=((x0+x1)/2-451)*U;cz=1-((y0+y1)/2-11)*U;shot(f'__WORK__/out/{n}.png',(cx,0,cz),(x1-x0)*U,0,0,res=(int((x1-x0)*k),int((y1-y0)*k)))
    r=cv2.imread('ref.png')[y0:y1,x0:x1];r=cv2.resize(r,(int((x1-x0)*k),int((y1-y0)*k)),interpolation=cv2.INTER_CUBIC);return np.hstack([r,cv2.imread(f'__WORK__/out/{n}.png')])
a=S('cA',362,5,532,150,5.0);cv2.imwrite('out/cmp_head.png',a)
