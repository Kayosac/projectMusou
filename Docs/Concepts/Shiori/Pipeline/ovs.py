import cv2,numpy as np
r=cv2.imread('ref.png')
def lines(R,s,t=26,d=165): g=cv2.cvtColor(R,cv2.COLOR_BGR2GRAY);bl=cv2.GaussianBlur(g,(0,0),s);return ((bl.astype(int)-g)>t)&(g<d)
m=cv2.imread('out/m_full.png');R=cv2.warpAffine(r,np.array([[1,0,450-512],[0,1,786-(11+.5*1512)]],float),(900,1572),borderValue=(255,255,255));o=m.copy();o[lines(R,8,22,170)]=(230,60,20)
h=cv2.imread('out/m_head.png');H=cv2.imread('out/r_head.png');q=h.copy();q[lines(H,18)]=(230,60,20)
cv2.imwrite('out/ov3.png',np.hstack([o[:,100:800],cv2.resize(q,(1572,1572),interpolation=cv2.INTER_AREA)]))
