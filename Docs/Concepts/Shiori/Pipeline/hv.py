import sys;sys.path.insert(0,'__WORK__')
from base import *;from lib import *;from ids import *
V,F,UV,isl,cid=load()
bpy.ops.wm.read_factory_settings(use_empty=True)
def mat(n,c):
    m=bpy.data.materials.new(n);m.use_nodes=True;b=m.node_tree.nodes['Principled BSDF'];b.inputs['Base Color'].default_value=(*c,1);b.inputs['Roughness'].default_value=.7;return m
def add(n,ids,c):
    f=[F[i] for i in range(len(F)) if isl[i] in ids];mkmesh(n,V,f,mat=mat(n,c))
add('back',[146,145]+[i for i in HAIR if i in(33,34,35,36,37,38,39,65,66,67,68,69,70,71,72,73,74,86,110,111,112,127,144)],(.62,.55,.5));add('fr',[109,142,8,141],(.45,.65,.75));add('oth',[7,17,30,57,62,92,96,107,134],(.9,.3,.3));add('ah',[32],(.3,.7,.3))
H=pickle.load(open('head4.pkl','rb'))
for n,v,f,u in H['parts']:
    if n in('skin','scalp'): mkmesh(n,v,f,mat=mat(n,(.9,.7,.6) if n=='skin' else (.3,.3,.35)))
s,cam=scene(spp=10,world=(.9,.9,.95),sun=1.6);P=[]
for i,(y,p) in enumerate(((0,0),(50,0),(90,0),(0,50),(180,0),(130,0))): f=f'__WORK__/out/hv{i}.png';shot(f,(0,-.03,.90),.2,y,p,res=(760,760));P.append(f)
grid(P,'out/hv.png',3)
