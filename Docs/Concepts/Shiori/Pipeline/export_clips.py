"""clips on her own skeleton: one FBX per clip, armature only, 30 fps, sway of hair, skirt and sleeves is already inside"""
import sys;sys.path.insert(0,'__WORK__')
import armature as A;from char import NAME;import bpy,pickle,numpy as np,os,re,hashlib
from posecheck import basis
O='__WORK__/deliver/Animations';os.makedirs(O,exist_ok=True);M,obs,ao,nmap=A.setup();H=A.SC;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
for o in list(obs.values()): bpy.data.objects.remove(o)
s=bpy.context.scene;s.render.fps=30;PB=ao.pose.bones
for p in PB: p.rotation_mode='QUATERNION'
LEN=dict(Walk=40)
for n in ['Idle','Talk','Walk','Greet','Twirl','Worry','Point']:
    W,_=pickle.load(open(f'clip_{n}.pkl','rb'));L=LEN.get(n,120);s.frame_start=0;s.frame_end=L;ao.animation_data_clear();last={}
    for a in list(bpy.data.actions): bpy.data.actions.remove(a)
    for t in range(L+1):
        basis(rest,ao,nmap,W[t%120],H)
        for p in PB:
            q=p.rotation_quaternion.copy()
            if p.name in last and q.dot(last[p.name])<0: q.negate();p.rotation_quaternion=q
            last[p.name]=q;p.keyframe_insert('rotation_quaternion',frame=t)
            if p.name.endswith('Hips'): p.keyframe_insert('location',frame=t)
    for x in bpy.context.selected_objects: x.select_set(False)
    ao.select_set(True);bpy.context.view_layer.objects.active=ao
    bpy.ops.export_scene.fbx(filepath=f'{O}/{NAME}_{n}.fbx',use_selection=True,object_types={'ARMATURE'},apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=True,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=False,bake_anim_force_startend_keying=True,bake_anim_simplify_factor=0,path_mode='STRIP',primary_bone_axis='Y',secondary_bone_axis='X',armature_nodetype='NULL')
    print(n,os.path.getsize(f'{O}/{NAME}_{n}.fbx'),flush=True)
