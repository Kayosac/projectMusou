import sys;sys.path.insert(0,'__WORK__')
from base import *;from lib import *
import numpy as np,pickle
H=pickle.load(open('head4.pkl','rb'))
bpy.ops.wm.read_factory_settings(use_empty=True)
COL=dict(skin=(.93,.70,.60),eye=(.9,.9,.92),hl=(1,1,1),lash=(.03,.02,.03),brow=(.16,.11,.10),cavity=(.30,.04,.05),teethU=(.92,.9,.88),teethL=(.92,.9,.88),tongue=(.75,.25,.25),blush=(.85,.2,.2),scalp=(.35,.3,.35))
def mat(n,c,e=0):
    m=bpy.data.materials.new(n);m.use_nodes=True;b=m.node_tree.nodes['Principled BSDF'];b.inputs['Base Color'].default_value=(*c,1);b.inputs['Roughness'].default_value=.6
    if e: b.inputs['Emission Color'].default_value=(*c,1);b.inputs['Emission Strength'].default_value=e
    return m
obs={}
for n,V,F,U in H['parts']:
    o=mkmesh(n,V,F,mat=mat(n,COL[n],.6 if n=='hl' else 0));obs[n]=o
    if n=='eye':
        o.data.materials.append(mat('iris',(.62,.08,.20)));o.data.materials.append(mat('pupil',(.05,0,.01)))
        T=H['eyeT']
        for p in o.data.polygons:
            r=max(T[v][1] for v in p.vertices);p.material_index=2 if r<=2 else 1 if r<=5 else 0
    o.shape_key_add(name='Basis')
    for k in H['names']:
        D=H['shapes'][k][n]
        if np.abs(D).max()<1e-7: continue
        s=o.shape_key_add(name=k);s.data.foreach_set('co',(V+D).ravel())
if '--hair' in sys.argv:
    pass
def setk(d):
    for o in obs.values():
        if o.data.shape_keys:
            for kb in o.data.shape_keys.key_blocks[1:]: kb.value=d.get(kb.name,0)
if __name__=='__main__':
    s,cam=scene(spp=10,world=(.9,.9,.95),sun=1.6)
    P=[]
    s.view_settings.view_transform='Standard'
    def S(nm,k,yaw=0,pitch=0,c=(0,-.05,.868),sz=.115,res=(800,800)):
        setk(k);p=f'__WORK__/out/{nm}.png';shot(p,c,sz,yaw,pitch,res=res);P.append(p)
    LR=lambda n:{n+'_L':1,n+'_R':1}
    S('n0',{});S('n35',{},35);S('n70',{},75);S('blink',LR('Blink'),20);S('joy',LR('EyeJoy'));S('ang',{**LR('EyeAngry'),'BrowAngry':1});S('wide',{**LR('EyeWide'),**LR('BrowUp')});S('half',LR('EyeHalf'))
    import cv2
    r=cv2.imread('__WORK__/ref.png');n=.115*1512;k=800/n;c=cv2.warpAffine(r,np.array([[k,0,400-512*k],[0,k,400-(11+(1-.868)*1512)*k]]),(800,800),flags=cv2.INTER_CUBIC);cv2.imwrite('__WORK__/out/rr.png',c);P.insert(0,'__WORK__/out/rr.png')
    grid(P,'out/shapes3.png',3)
