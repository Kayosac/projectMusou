import sys;sys.path.insert(0,'__WORK__')
import build as B;from lib import *;import cv2,numpy as np,bpy
M,obs=B.build();s,cam=scene(spp=32,world=(.95,.93,.92),sun=1.5);s.cycles.use_denoising=True
kb=obs['Face'].data.shape_keys.key_blocks;kb['Mouth_Parted'].value=.9
U=1/863;tag=sys.argv[1]
x0,y0,x1,y1=(410,66,508,156);k=9
cx=((x0+x1)/2-451)*U;cz=1-((y0+y1)/2-11)*U
W,H=(x1-x0)*k,(y1-y0)*k
shot(f'__WORK__/out/ov_{tag}.png',(cx,0,cz),(x1-x0)*U,0,0,res=(W,H))
m=cv2.imread(f'__WORK__/out/ov_{tag}.png');r=cv2.resize(cv2.imread('ref.png')[y0:y1,x0:x1],(W,H),interpolation=cv2.INTER_CUBIC)
def grid_(im):
    im=im.copy()
    for yy in range(70,156,10): cv2.line(im,(0,(yy-y0)*k),(W,(yy-y0)*k),(180,160,60),1);cv2.putText(im,f'{1-(yy-11)*U:.3f}',(2,(yy-y0)*k-3),0,.4,(120,90,20),1)
    return im
g=cv2.cvtColor(r,cv2.COLOR_BGR2GRAY);bl=cv2.GaussianBlur(g,(0,0),14);ln=((bl.astype(int)-g)>26)&(g<175)
o=m.copy();o[ln]=(.25*o[ln]+.75*np.array([230,60,20])).astype(np.uint8)       # reference lines in blue
half=cv2.addWeighted(m,.5,r,.5,0)
cv2.imwrite(f'__WORK__/out/overlay_{tag}.png',np.hstack([grid_(r),grid_(m),grid_(o)]));cv2.imwrite(f'__WORK__/out/half_{tag}.png',half)
