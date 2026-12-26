import sys;sys.path.insert(0,'__WORK__')
from base import *;from ras import *;import cv2
from scipy import ndimage as ni
V,F,UV,isl,cid=load()
S=4096;id,b,T,src=raster(F,UV,S,ex=0)
np.savez_compressed('ras4k.npz',id=id,b=b,T=T,src=src)
im=cv2.cvtColor(cv2.imread('up_base.png'),cv2.COLOR_BGR2RGB).astype(int)
ii=np.where(id>=0,isl[src[np.maximum(id,0)]],-1)
br=(im.min(2)>95)&np.isin(ii,[43,41,42,44,47,86,10,92,170,91,40,93,137,94,169,133,84,174,26,167])
lab,n=ni.label(cv2.dilate(br.astype(np.uint8),np.ones((9,9))))
m,P=interp(id,b,T,V);PM=np.zeros((S,S,3),np.float32);PM[m]=P
for k in range(1,n+1):
    q=(lab==k)&br;c=q.sum()
    if c<120: continue
    p=PM[q];yy,xx=np.where(q);print(k,c,'isl',np.unique(ii[q]),'px',int(xx.mean()),int(yy.mean()),'c',p.mean(0).round(4),'lo',p.min(0).round(4),'hi',p.max(0).round(4),'rgb',im[q].mean(0).round())
