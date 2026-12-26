import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,math,motion as K,numpy as np
from mathutils import Matrix,Vector
from motion import rot,X,Y,Z
def basis(rest,ao,nmap,W,sc):
    PB=ao.pose.bones
    for b,(R,P) in W.items():
        m=(Matrix(R.tolist())@rest[b].to_3x3()).to_4x4();m.translation=Vector(P*sc);p=A.PAR.get(b)
        if p and p in W: Rq,Pq=W[p];q=(Matrix(Rq.tolist())@rest[p].to_3x3()).to_4x4();q.translation=Vector(Pq*sc);l=(rest[p].inverted()@rest[b]).inverted()@(q.inverted()@m)
        else: l=rest[b].inverted()@m
        PB[nmap[b]].matrix_basis=l
    bpy.context.view_layer.update()
if __name__=='__main__':
    M,obs,ao,nmap=A.setup();s,cam=scene(spp=10,world=(.86,.86,.90),sun=1.8);s.cycles.use_denoising=True;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap};H=A.SC
    T={}
    T['rest']={}
    T['T']=dict(turn={'LeftArm':rot(Y,-60),'RightArm':rot(Y,60)})
    T['up']=dict(turn={'LeftShoulder':rot(Y,-15),'RightShoulder':rot(Y,15),'LeftArm':rot(Y,-115),'RightArm':rot(Y,115)})
    T['clasp']=dict(hands={'Left':dict(pos=(.030,-.118,.628),f=(-.75,-.25,-.55),p=(-.25,.95,0)),'Right':dict(pos=(-.030,-.126,.624),f=(.75,-.25,-.55),p=(.25,.95,0))},curl={'Left':22,'Right':22})
    T['headset']=dict(hands={'Right':dict(pos=(-.100,-.075,.800),f=(.15,.12,1),p=(1,.1,0),pole=(-.7,.1,-1)),'Left':dict(pos=(.030,-.118,.690),f=(-.8,-.2,.3),p=(-.2,1,0))},curl={'Left':25,'Right':14})
    T['step']=dict(feet={'Left':((.034,-.16,.060),-12,0),'Right':((-.034,.10,.075),32,0)},turn={'Spine':rot(X,3)},root=(0,0,-.012))
    T['sit']=dict(feet={'Left':((.04,-.20,.056),0,0),'Right':((-.04,-.20,.056),0,0)},root=(0,0,-.22),turn={'Spine':rot(X,8)})
    T['twist']=dict(turn={'Spine':rot(Z,14),'Spine1':rot(Z,14),'Spine2':rot(Z,12),'Neck':rot(Z,18),'Head':rot(Z,22)@rot(X,10)})
    a=[];c=[];k=0
    for n,t in T.items():
        W=K.solve(**t);sw=K.Sway();S=sw.run(W,W,True)
        for _ in range(40): S=sw.run(W,W)
        W.update(S);basis(rest,ao,nmap,W,H)
        for y in(20,205): k+=1;f=f'__WORK__/out/pr_{k}.png';shot(f,(0,0,(.5+W['Hips'][1][2]-.53)*H),1.12*H,y,3,res=(420,480),dist=6);a.append(f)
        for y,z,cc in((10,.34,W['Spine2'][1]),(70,.34,W['Spine2'][1])): k+=1;f=f'__WORK__/out/pr_{k}.png';shot(f,Vector(cc)*H,z*H,y,8,res=(420,420),dist=6);c.append(f)
        print(n,flush=True)
    grid(a,'__WORK__/out/poses_rig.png',8);grid(c,'__WORK__/out/poses_close.png',8)
