"""one smooth height curve for the whole figure (from the overlay with the concept) -> raw/model.fbx ; raw/model0.fbx stays untouched"""
import sys;sys.path.insert(0,'__WORK__')
import bpy,numpy as np
from scipy.interpolate import PchipInterpolator as PC
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath='raw/model0.fbx')
o=bpy.data.objects[0];me=o.data;isl=np.load('isl.npy');col=np.load('fcol.npy');cid=np.load('cid.npy');cen=np.load('fcen.npy')
V=np.array([v.co[:] for v in me.vertices]);z=V[:,2].copy()
m=PC([-.1,0,.30,.47,.53,.72,.8055,.90,.935,.966,1.0,1.1],[-.1,0,.30,.483,.543,.733,.8187,.913,.9445,.970,1.0,1.1])
V[:,2]=m(z)
# hair ends: the concept has them a little higher
HAIR=np.isin(isl,[146,145]);hv=sorted({v for i in np.where((cid==1)&(cen[:,2]<.70)&(cen[:,1]>.03)&(np.abs(col[:,0]-col[:,2])<40)&(col[:,0]>col[:,2]+4))[0] for v in me.polygons[int(i)].vertices})
hv=np.array(hv);t=np.clip((.62-z[hv])/.32,0,1);V[hv,2]+=.032*t**1.5
print('hair verts',len(hv),V[hv].min(0),V[hv].max(0))
me.vertices.foreach_set('co',V.ravel());me.update()
bpy.ops.export_scene.fbx(filepath='raw/model.fbx',path_mode='STRIP',mesh_smooth_type='OFF',apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y')
