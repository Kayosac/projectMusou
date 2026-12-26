import sys;sys.path.insert(0,'__WORK__')
import bpy;from lib import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
rawtex()
s,cam=scene()
P=[]
def S(n,*a,**k):
    shot(f'__WORK__/out/{n}.png',*a,**k);P.append(f'__WORK__/out/{n}.png')
for i,y in enumerate((0,90,180)): S(f'a{i}',(0,0,.5),1.02,y,res=(900,900))
grid(P,'out/full.png',3);P=[]
for i,(y,p) in enumerate(((0,0),(-35,0),(35,0),(90,0),(-90,0),(180,0),(0,-30),(0,40))): S(f'h{i}',(0,-.01,.93),.19,y,p,res=(700,700))
grid(P,'out/head.png',4)
