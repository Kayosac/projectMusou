import sys;sys.path.insert(0,'__WORK__')
from base import *;from lib import *
B=pickle.load(open('body1.pkl','rb'));bpy.ops.wm.read_factory_settings(use_empty=True)
import cv2
m=bpy.data.materials.new('t');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load('__WORK__/up_base.png');nt.links.new(t.outputs[0],b.inputs['Base Color']);b.inputs['Roughness'].default_value=.7
m.use_backface_culling=True
for k in B: mkmesh(k,B[k]['V'],B[k]['F'],B[k]['UV'],mat=m)
X=pickle.load(open('extras.pkl','rb'))
CO=dict(slate=(74,80,96),slate2=(104,112,130),pad=(52,56,68),teal=(128,200,202),teal2=(196,232,228),pink=(248,122,166),pink2=(255,190,210),white=(246,240,240),gloss=(255,255,255),band=(74,80,96),band2=(104,112,130),ring=(96,70,86))
cm={}
for k,c in CO.items():
    q=bpy.data.materials.new(k);q.use_nodes=True;z=q.node_tree.nodes['Principled BSDF'];z.inputs['Base Color'].default_value=(*[(v/255)**2.2 for v in c],1);z.inputs['Roughness'].default_value=.45;q.use_backface_culling=True;cm[k]=q
for p in X['parts']:
    if p['name'].startswith('lining'): mkmesh(p['name'],p['V'],p['F'],p['UV'],mat=m);continue
    o=mkmesh(p['name'],p['V'],p['F']);ks=list(X['SW']);A=np.array([X['SW'][k] for k in ks])
    for k in ks: o.data.materials.append(cm[k])
    o.data.polygons.foreach_set('material_index',[int(np.abs(A-u[0]).sum(1).argmin()) for u in p['UV']])
H=pickle.load(open('head4.pkl','rb'))
for n,v,f,u in H['parts']:
    c=dict(skin=(.93,.72,.62),eye=(.95,.95,.97),hl=(1,1,1),lash=(.01,.01,.012),brow=(.12,.09,.085)).get(n)
    if c is None: continue
    q=bpy.data.materials.new(n);q.use_nodes=True;z=q.node_tree.nodes['Principled BSDF'];z.inputs['Base Color'].default_value=(*c,1);z.inputs['Roughness'].default_value=.6;o=mkmesh(n,v,f,mat=q)
    if n=='eye':
        for c2 in((.55,.06,.17),(.04,0,.012)):
            q=bpy.data.materials.new('i');q.use_nodes=True;q.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(*c2,1);o.data.materials.append(q)
        T=H['eyeT']
        for p in o.data.polygons: r=max(T[v][1] for v in p.vertices);p.material_index=2 if r<=2 else 1 if r<=5 else 0
s,cam=scene(spp=12,world=(.9,.9,.95),sun=1.6);P=[]
for i,(c,z,y,p) in enumerate((((0,-.03,.90),.21,0,0),((0,-.03,.90),.21,-40,5),((0,-.03,.90),.21,90,0),((0,-.03,.90),.21,150,20),((0,-.03,.92),.21,10,60),((.2,-.03,.53),.16,60,-30),((0,-.05,.05),.17,25,20),((0,-.02,.5),1.04,0,0),((0,0,.12),.5,20,-35))): f=f'__WORK__/out/bv{i}.png';shot(f,c,z,y,p,res=(760,760));P.append(f)
grid(P,'out/bv.png',3)
