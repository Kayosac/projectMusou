import sys;sys.path.insert(0,'__WORK__')
from base import *;from lib import *
import numpy as np,pickle,cv2,os
def maps(res=4096):
    """mask images for the blender material: R metallic, G ao, A smoothness (HDRP layout)"""
    for k in('face','body'):
        rm=np.load(f'{k}_rm.npy');ao=cv2.imread(f'ao_{k}.png',0) if os.path.exists(f'ao_{k}.png') else None
        S=2048;rm=cv2.resize(rm.astype(np.float32),(S,S),interpolation=cv2.INTER_AREA)
        a=np.full((S,S),255,np.uint8) if ao is None else cv2.resize(ao,(S,S),interpolation=cv2.INTER_AREA)
        if k=='face': # eyeballs, teeth, tongue: baked with a closed mouth/lids, would go black under ambient light
            a=a.copy();a[int(.69*S):,:int(.315*S)]=255;a[int(.83*S):]=np.maximum(a[int(.83*S):],165)
        im=np.dstack([np.zeros((S,S),np.uint8),a,(rm[...,1]*255).astype(np.uint8),((1-rm[...,0])*255).clip(0,255).astype(np.uint8)])
        cv2.imwrite(f'tx_{k}_mask.png',im)
def material(name,k,ao=.6):
    m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF']
    def tex(p,cs):
        t=nt.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(os.path.abspath(p));t.image.colorspace_settings.name=cs;return t
    c=tex(f'tx_{k}_base.png','sRGB');nt.links.new(c.outputs[0],b.inputs['Base Color'])
    if os.path.exists(f'tx_{k}_normal.png'):
        n=tex(f'tx_{k}_normal.png','Non-Color');nn=nt.nodes.new('ShaderNodeNormalMap');nt.links.new(n.outputs[0],nn.inputs['Color']);nt.links.new(nn.outputs[0],b.inputs['Normal'])
    k_=tex(f'tx_{k}_mask.png','Non-Color');sp=nt.nodes.new('ShaderNodeSeparateColor');nt.links.new(k_.outputs[0],sp.inputs[0]);nt.links.new(sp.outputs[0],b.inputs['Metallic'])
    iv=nt.nodes.new('ShaderNodeMath');iv.operation='SUBTRACT';iv.inputs[0].default_value=1;nt.links.new(k_.outputs[1],iv.inputs[1]);nt.links.new(iv.outputs[0],b.inputs['Roughness'])
    b.inputs['Specular IOR Level'].default_value=.4
    return m
def build(shapes=True):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    M=pickle.load(open('mesh.pkl','rb'));mf=material('Shiori_Face','face');mb=material('Shiori_Body','body');obs={}
    for n in('Face','Body','Hair'):
        d=M[n];o=mkmesh(n,d['V'],d['F'],d['UV'],mf if n=='Face' else mb);obs[n]=o
        me=o.data
        # hard edges stay hard, the rest gets area-weighted normals
        bpy.context.view_layer.objects.active=o
        FN=fnormals(d['V'],d['F']);U=FN/np.maximum(np.linalg.norm(FN,axis=1,keepdims=True),1e-15)
        from collections import defaultdict
        ed=defaultdict(list)
        for i,f in enumerate(d['F']):
            for a,b in zip(f,f[1:]+f[:1]): ed[(min(a,b),max(a,b))].append(i)
        lim=np.cos(np.radians(75 if n=='Hair' else 52));sh=[]
        for e in me.edges:
            l=ed[(min(e.vertices),max(e.vertices))];sh.append(len(l)==2 and U[l[0]]@U[l[1]]<lim and not (n=='Face' and i<0))
        if n=='Face':
            skinf=d['part']=='skin';sh=[s and not all(skinf[i] for i in ed[(min(e.vertices),max(e.vertices))]) for s,e in zip(sh,me.edges)]
        a=me.attributes.new('sharp_edge','BOOLEAN','EDGE');a.data.foreach_set('value',[bool(t) for t in sh])
        w=o.modifiers.new('wn','WEIGHTED_NORMAL');w.keep_sharp=True;w.weight=50;w.mode='FACE_AREA_WITH_ANGLE'
        bpy.ops.object.modifier_apply(modifier='wn')
        if n=='Face' and shapes:
            o.shape_key_add(name='Basis')
            for k,D in d['shapes'].items(): s=o.shape_key_add(name=k,from_mix=False);s.value=0;s.data.foreach_set('co',(d['V']+D).ravel())
    return M,obs
if __name__=='__main__':
    maps();M,obs=build()
    s,cam=scene(spp=24,world=(.80,.80,.86),sun=2.6);P=[]
    kb=obs['Face'].data.shape_keys.key_blocks
    def S(nm,yaw=0,pitch=0,c=(0,0,.915),sz=.17,res=(900,900),**k):
        for x in kb[1:]: x.value=k.get(x.name,0)
        p=f'__WORK__/out/{nm}.png';shot(p,c,sz,yaw,pitch,res=res);P.append(p)
    s.cycles.use_denoising=True
    for a in sys.argv[1:] or ['A']:
        P.clear()
        if a=='A':
            h=(0,-.03,.89);S('r0',0,0,h,.2);S('r1',35,0,h,.2);S('r2',-60,5,h,.2);S('r3',180,8,(0,0,.80),.42);S('r4',0,0,(0,0,.5),1.04);S('r5',180,0,(0,0,.5),1.04);S('r6',60,0,(0,0,.5),1.04);S('r7',-90,0,(0,0,.5),1.04)
            grid(P,'out/tex1.png',4)
        if a=='B':
            S('s0',20,0,(.02,-.06,.870),.075);S('s1',0,0,(0,-.06,.76),.24);S('s2',60,-20,(.2,-.03,.53),.14);S('s3',25,20,(0,-.05,.05),.17);S('s4',30,-35,(0,0,.12),.5);S('s5',90,0,(0,0,.28),.36)
            grid(P,'out/tex2.png',3)
