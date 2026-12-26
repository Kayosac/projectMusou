"""final FBX and .blend, nothing but the asset"""
import sys;sys.path.insert(0,'__WORK__')
import armature as A;from char import NAME;import bpy,numpy as np,os,cv2
O='__WORK__/deliver';os.makedirs(O+'/Textures',exist_ok=True)
ren={'tx_body_base.png':'Body_BaseColor','tx_body_normal.png':'Body_Normal','tx_body_mask.png':'Body_Mask','tx_face_base.png':'Face_BaseColor','tx_face_mask.png':'Face_Mask'}
ren={k:f'{NAME}_{v}.png' for k,v in ren.items()}
for a,b in ren.items(): cv2.imwrite(f'{O}/Textures/{b}',cv2.imread(a,-1),[cv2.IMWRITE_PNG_COMPRESSION,9])
M,obs,ao,nmap=A.setup();s=bpy.context.scene;s.render.fps=60;s.unit_settings.system='METRIC'
for m in bpy.data.materials: m.name=m.name.replace('RedJacket',NAME)
for im in bpy.data.images:
    n=os.path.basename(im.filepath)
    if n in ren: im.filepath=f'{O}/Textures/{ren[n]}';im.name=ren[n][:-4];im.reload()
for n,o in obs.items(): o.name=f'{NAME}_{n}';o.data.name=o.name
import bmesh
for o in obs.values():
    bm=bmesh.new();bm.from_mesh(o.data)
    nm=[e for e in bm.edges if len(e.link_faces)>2]
    if nm: bmesh.ops.split_edges(bm,edges=nm)
    z=[f for f in bm.faces if f.calc_area()<1e-10]
    if z: bmesh.ops.delete(bm,geom=z,context='FACES_ONLY')
    l=[v for v in bm.verts if not v.link_faces]
    if l: bmesh.ops.delete(bm,geom=l,context='VERTS')
    print(o.name,'fixed edges',len(nm),'empty faces',len(z),'loose',len(l));bm.to_mesh(o.data);bm.free();o.data.update()
for x in bpy.context.selected_objects: x.select_set(False)
for o in [ao]+list(obs.values()): o.select_set(True)
bpy.context.view_layer.objects.active=ao
bpy.ops.export_scene.fbx(filepath=f'{O}/{NAME}.fbx',use_selection=True,object_types={'ARMATURE','MESH'},apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',use_mesh_modifiers=False,mesh_smooth_type='OFF',use_tspace=False,add_leaf_bones=False,bake_anim=False,path_mode='STRIP',primary_bone_axis='Y',secondary_bone_axis='X',armature_nodetype='NULL')
print('fbx',os.path.getsize(f'{O}/{NAME}.fbx'))
bpy.ops.file.pack_all();bpy.ops.wm.save_as_mainfile(filepath=f'{O}/{NAME}.blend',compress=True)
