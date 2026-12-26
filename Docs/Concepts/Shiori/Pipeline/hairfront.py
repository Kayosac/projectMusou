"""concept | old clip | new clip : head from the front"""
import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,pickle,numpy as np,cv2
from posecheck import basis
M,obs,ao,nmap=A.setup();H=A.SC;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
s,cam=scene(spp=12,world=(.95,.95,.97),sun=1.5);s.cycles.use_denoising=True
R=[]
for f in('clips_v1/clip_Idle.pkl','clip_Idle.pkl'):
    W,_=pickle.load(open(f,'rb'));w=dict(W[0]);h=w['Head'];Rn,Pn=h[0].copy(),h[1].copy()
    basis(rest,ao,nmap,w,H);o='__WORK__/out/hf.png';shot(o,(float(Pn[0])*H,0,.915*H),.25*H,0,0,res=(700,700));R.append(cv2.imread(o)[:,:,:3])
c=cv2.imread('ref.png')[:,:,:3];px=int(.25*1512);y=int(11+(1-.915)*1512);c=cv2.copyMakeBorder(c,200,200,200,200,cv2.BORDER_CONSTANT,value=(255,255,255));c=c[200+y-px//2:200+y+px//2,200+512-px//2:200+512+px//2]
cv2.imwrite('out/hairfront.jpg',np.hstack([cv2.resize(c,(700,700),interpolation=cv2.INTER_AREA)]+R))
