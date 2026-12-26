"""armature with Mixamo names and axes, weights, real size. The rest axes of the X Bot are stored in mixamo_rest.json"""
import sys;sys.path.insert(0,'__WORK__')
import build as BL
from base import *;from lib import *
import numpy as np,pickle,json
from mathutils import Vector,Matrix,Quaternion
R=pickle.load(open('rig.pkl','rb'));SC=R['SC'];J={k:v*SC for k,v in R['J'].items()};PAR=R['PAR']
MX='mixamorig:'
def xbot_rest():
    d=json.load(open('mixamo_rest.json'));return {k:Matrix(m) for k,m in d['rot'].items()},{k:Vector(v) for k,v in d['head'].items()}
CH={'Hips':None,'Spine2':'Neck','Neck':'Head','Head':'HeadTop_End'}
def make_rig(obs):
    XR,XH=xbot_rest();ch={}
    for k,p in PAR.items(): ch.setdefault(p,[]).append(k)
    ad=bpy.data.armatures.new('Armature');ao=bpy.data.objects.new('Armature',ad);bpy.context.scene.collection.objects.link(ao)
    bpy.context.view_layer.objects.active=ao;bpy.ops.object.mode_set(mode='EDIT')
    bones=[b for b in J if not b.endswith('_end') and b not in('HeadTop_End',)];xb=set(XR)
    done={}
    ident={'Hips','Spine','Spine1','Spine2','Neck','Head','LeftFoot','RightFoot','LeftToeBase','RightToeBase'}
    for b in bones:
        nm=MX+b if (b in xb or b.endswith('Eye')) else b
        eb=ad.edit_bones.new(nm);c=[x for x in ch.get(b,[]) if not x.startswith(('Hair','Skirt','Sleeve'))] if not b.startswith(('Hair','Skirt','Sleeve')) else ch.get(b,[])
        tgt={'Hips':'Spine','Spine2':'Neck','Head':'HeadTop_End'}.get(b) or (c[0] if c else None)
        if b.endswith('Hand'): tgt=b+'Middle1'
        h=Vector(J[b]);t=Vector(J[tgt]) if tgt else h+Vector((0,-.03,0));L=max((t-h).length,.008)
        if b in xb:
            M_=XR[b]
            if tgt is None: M_=(done[PAR[b]]@XR[b]) if PAR.get(b) in done else XR[b]
            elif b not in ident:
                xt={'LeftHand':'LeftHandMiddle1','RightHand':'RightHandMiddle1'}.get(b,tgt);sd=(XH[xt]-XH[b]).normalized();td=(t-h).normalized();C_=(sd.rotation_difference(td)).to_matrix();done[b]=C_;M_=C_@XR[b]
            m=M_.to_4x4();m.translation=h;eb.head=h;eb.tail=h+M_.col[1]*L;eb.matrix=m;eb.length=L
        else: eb.head=h;eb.tail=h+(t-h).normalized()*L;eb.roll=0
    for b in bones:
        nm=MX+b if (b in xb or b.endswith('Eye')) else b;p=PAR.get(b)
        if p: ad.edit_bones[nm].parent=ad.edit_bones[MX+p if (p in xb) else p]
    bpy.ops.object.mode_set(mode='OBJECT');nmap={b:(MX+b if (b in xb or b.endswith('Eye')) else b) for b in bones}
    for n,o in obs.items():
        W=R['W'][n]
        for i,b in enumerate(R['bones']):
            if b not in nmap: 
                continue
            v=np.where(W[:,i]>0)[0]
            if not len(v): continue
            g=o.vertex_groups.new(name=nmap[b])
            for x in v: g.add([int(x)],float(W[x,i]),'REPLACE')
        o.parent=ao;m=o.modifiers.new('Armature','ARMATURE');m.object=ao
    return ao,nmap,XR,XH
def rescale(obs):
    for o in obs.values():
        me=o.data;n=len(me.vertices)
        if me.shape_keys:
            for k in me.shape_keys.key_blocks:
                c=np.zeros(n*3,np.float32);k.data.foreach_get('co',c);k.data.foreach_set('co',c*SC)
        c=np.zeros(n*3,np.float32);me.vertices.foreach_get('co',c);me.vertices.foreach_set('co',c*SC);me.update()
def setup():
    M,obs=BL.build();me=obs['Body'].data;me.vertices.foreach_set('co',R['bodyV'].astype(np.float32).ravel());me.update()
    rescale(obs);ao,nmap,XR,XH=make_rig(obs);return M,obs,ao,nmap
