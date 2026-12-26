import cv2,numpy as np
import sys
for k in (sys.argv[1:] or ['body','face']):
    p=f'__WORK__/tx_{k}_base.png';b=cv2.imread(p)
    a=cv2.resize(cv2.imread(f'__WORK__/ao_{k}.png',0),(b.shape[1],b.shape[0]),interpolation=cv2.INTER_CUBIC)
    w=.40 if k=="body" else .20
    lut=np.array([1-w*(1-min((i/255)/.92,1)) for i in range(256)],np.float32);m=lut[a]
    if k=='face':
        S=m.shape[0];m[int(.69*S):]=1;m[int(.52*S):int(.825*S),int(.314*S):int(.82*S)]=lut[a][int(.52*S):int(.825*S),int(.314*S):int(.82*S)]
    if k=='body': m[np.load('__WORK__/hair_own.npy')]=1     # paint_hair.py has its own tinted occlusion
    cv2.imwrite(p,(b.astype(np.float32)*m[...,None]).clip(0,255).astype(np.uint8))
