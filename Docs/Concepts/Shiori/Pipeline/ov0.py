import sys;sys.path.insert(0,'__WORK__')
import bpy,cv2,numpy as np;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath='raw/model.fbx');rawtex()
s,cam=scene(spp=10,world=(1,1,1),sun=1.2)
# model render at K px per height unit
K=1512*1.0
shot('__WORK__/out/m_full.png',(0,0,.5),1.04,0,0,res=(900,int(1512*1.04)))
shot('__WORK__/out/m_head.png',(0,0,.90),.22,0,0,res=(1600,1600))
