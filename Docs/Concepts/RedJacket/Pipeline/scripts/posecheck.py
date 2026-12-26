"""stress poses on the finished rig, no clips needed -> out/poses_rig.png (whole body) and out/poses_close.png (hips, shoulders, hands, head)"""
import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,math
from mathutils import Matrix,Quaternion,Vector
M,obs,ao,nmap=A.setup();s,cam=scene(spp=10,world=(.80,.81,.88),sun=2.4);PB=ao.pose.bones;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
order=[];todo=['Hips']
while todo: b=todo.pop(0);order.append(b);todo+=[c for c,p in A.PAR.items() if p==b and c in nmap]
def pose(turn,drop=0.):
    """turn: bone -> list of (axis in character space, degrees). X is her left, -Y forward, Z up. Children follow."""
    W={}
    for b in order:
        p=A.PAR.get(b);R=W[p][0] if p else Matrix.Identity(3)
        for ax,d in turn.get(b,[]): R=R@Matrix.Rotation(math.radians(d),3,Vector(ax))
        at=(W[p][1]+W[p][0]@(rest[b].translation-rest[p].translation)) if p else rest[b].translation+Vector((0,0,-drop))
        W[b]=(R,at)
    for sd in('Left','Right'):                                      # the crease bone: half way between the pelvis and the thigh
        if sd+'Hip' in W: W[sd+'Hip']=(W['Hips'][0].to_quaternion().slerp(W[sd+'UpLeg'][0].to_quaternion(),.5).to_matrix(),W[sd+'UpLeg'][1])
    for b in order:
        m=(W[b][0]@rest[b].to_3x3()).to_4x4();m.translation=W[b][1];p=A.PAR.get(b)
        if p: q=(W[p][0]@rest[p].to_3x3()).to_4x4();q.translation=W[p][1];l=(rest[p].inverted()@rest[b]).inverted()@(q.inverted()@m)
        else: l=rest[b].inverted()@m
        PB[nmap[b]].matrix_basis=l
    bpy.context.view_layer.update();return W
X,Y,Z=(1,0,0),(0,1,0),(0,0,1)
def both(b,l,r=None): r=[(a,(-d if a!=X else d)) for a,d in l] if r is None else r;return {'Left'+b:l,'Right'+b:r}
fist={}
for f in('Index','Middle','Ring','Pinky'):
    for j in(1,2,3): fist.update(both(f'Hand{f}{j}',[(Y,72)]))
P={'T':({},0),'arms down':(both('Arm',[(Y,72)]),0),'arms up':({**both('Shoulder',[(Y,-18)]),**both('Arm',[(Y,-62)])},0),
 'elbows':({**both('Arm',[(Z,-55)]),**both('ForeArm',[(Z,-125)]),**fist},0),
 'squat':({**both('Arm',[(Y,55)]),'Spine':[(X,28)],**both('UpLeg',[(X,-105),(Y,-14)]),**both('Leg',[(X,125)]),**both('Foot',[(X,-22)])},.55),
 'run':({'Spine':[(X,18)],'LeftUpLeg':[(X,-85)],'LeftLeg':[(X,95)],'RightUpLeg':[(X,30)],'RightLeg':[(X,75)],'LeftArm':[(Y,65),(X,40)],'RightArm':[(Y,-65),(X,-40)],**both('ForeArm',[(Z,-70)])},0),
 'side kick':({'Hips':[(Y,-25)],'LeftUpLeg':[(Y,-75)],**both('Arm',[(Y,50)])},0),
 'twist':({'Spine':[(Z,18)],'Spine1':[(Z,18)],'Spine2':[(Z,18)],'Neck':[(Z,20)],'Head':[(Z,25),(X,12)],**both('Arm',[(Y,60)])},0)}
H=A.SC;a=[];c=[];k=0
for n,(t,d) in P.items():
    W=pose(t,d);h=W['Hips'][1]
    for y in(25,200): k+=1;f=f'__WORK__/out/pr_{k}.png';shot(f,(0,0,h.z-.10*H),1.32*H,y,5,res=(420,420),dist=6);a.append(f)
    for b,y,z in(('Hips',30,.30),('Hips',205,.30),('LeftArm',20,.22),('LeftHand',-20,.13),('Head',15,.20)): k+=1;f=f'__WORK__/out/pr_{k}.png';shot(f,W[b][1]+Vector((0,0,.045*H if b=='Head' else 0)),z*H,y,12,res=(320,320),dist=6);c.append(f)
    print(n,flush=True)
grid(a,'__WORK__/out/poses_rig.png',8);grid(c,'__WORK__/out/poses_close.png',10)
