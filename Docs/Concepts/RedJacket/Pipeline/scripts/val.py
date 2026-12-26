import sys;sys.path.insert(0,'__WORK__')
import bpy,numpy as np
from collections import Counter
bpy.ops.wm.read_factory_settings(use_empty=True)
import addon_utils;m=[x for x in addon_utils.modules() if x.__name__.endswith('io_scene_fbx')][0]
import importlib;pf=importlib.import_module(m.__name__+'.parse_fbx')
def head(p):
    r,_=pf.parse(p);gs=[e for e in r.elems if e.id==b'GlobalSettings'][0];d={}
    for e in gs.elems:
        if e.id==b'Properties70':
            for q in e.elems: d[q.props[0].decode()]=q.props[4:]
    ob=[e for e in r.elems if e.id==b'Objects'][0];mo=[]
    for e in ob.elems:
        if e.id==b'Model':
            pr={}
            for q in e.elems:
                if q.id==b'Properties70':
                    for z in q.elems: pr[z.props[0].decode()]=[round(float(v),3) if isinstance(v,(int,float)) else v for v in z.props[4:]]
            mo.append((e.props[1].split(b'\x00')[0].decode(),e.props[2].decode(),{k:pr.get(k) for k in('Lcl Scaling','Lcl Rotation','Lcl Translation')}))
    return {k:d.get(k) for k in('UpAxis','UpAxisSign','FrontAxis','FrontAxisSign','CoordAxis','CoordAxisSign','UnitScaleFactor','OriginalUnitScaleFactor')},mo[:4]
from char import NAME
P='deliver/'+NAME+'.fbx'
a,b=head(P);print(P,a);[print('   ',x) for x in b]
bpy.ops.import_scene.fbx(filepath=P)
for o in bpy.data.objects:
    if o.type=='ARMATURE': print('arm',o.name,len(o.data.bones),o.scale[:],[b.name for b in o.data.bones][:6])
    else:
        me=o.data;g=Counter(len(v.groups) for v in me.vertices);s=[abs(sum(x.weight for x in v.groups)-1) for v in me.vertices];w=o.matrix_world;P=np.array([w@v.co for v in me.vertices])
        me.calc_loop_triangles();print(o.name,len(me.vertices),'tris',len(me.loop_triangles),[m.name for m in me.materials],'keys',len(me.shape_keys.key_blocks)-1 if me.shape_keys else 0,'groups/vert',dict(g),'max weight err',round(max(s),4),'bbox',P.min(0).round(3),P.max(0).round(3),'uv',[u.name for u in me.uv_layers])
        e=Counter()
        for p in me.polygons:
            for k in p.edge_keys: e[k]+=1
        print('   nonmanifold',sum(v>2 for v in e.values()),'zero-area',sum(p.area<1e-10 for p in me.polygons),'loose',len(me.vertices)-len({v for p in me.polygons for v in p.vertices}))
