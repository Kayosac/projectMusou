import sys;sys.path.insert(0,'__WORK__')
import build as B;from lib import *;import cv2,numpy as np,bpy
M,obs=B.build();s,cam=scene(spp=32,world=(.95,.93,.92),sun=1.4);s.cycles.use_denoising=True
shot('__WORK__/out/ovm.png',(0,0,.875),.17,0,0,res=(1100,1100));shot('__WORK__/out/ovf.png',(0,0,.5),1.04,0,0,res=(900,1572))
r=cv2.imread('ref.png');n=.17*1512;k=1100/n;R=cv2.warpAffine(r,np.array([[k,0,550-512*k],[0,k,550-(11+(1-.875)*1512)*k]]),(1100,1100),flags=cv2.INTER_LANCZOS4,borderValue=(255,255,255));m=cv2.imread('out/ovm.png')
g=cv2.cvtColor(R,cv2.COLOR_BGR2GRAY);bl=cv2.GaussianBlur(g,(0,0),14);ln=((bl.astype(int)-g)>26)&(g<165);o=m.copy();o[ln]=(230,60,20)
cv2.imwrite('/mnt/user-data/outputs/Shiori_face_overlay.jpg',np.hstack([R,m,o]),[cv2.IMWRITE_JPEG_QUALITY,92])
F=cv2.warpAffine(r,np.array([[1,0,450-512],[0,1,786-(11+.5*1512)]],float),(900,1572),borderValue=(255,255,255));raw=cv2.imread('out/m_full.png');cv2.imwrite('/mnt/user-data/outputs/Shiori_before_after.jpg',np.hstack([F,cv2.resize(cv2.imread('__WORK__ori/out/f0.png'),(978,1572))[:,39:939],cv2.imread('out/ovf.png')]),[cv2.IMWRITE_JPEG_QUALITY,92])
