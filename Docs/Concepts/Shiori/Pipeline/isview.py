"""python3 isview.py out.png 'expr over (isl,cen,col,cid)' cx cy cz size yaw,pitch;yaw,pitch  -> chosen faces coloured by island + numbers"""
import sys;sys.path.insert(0,'__WORK__')
import bpy,bmesh,numpy as np,colorsys;from lib import *
isl=np.load('isl.npy');cen=np.load('fcen.npy');col=np.load('fcol.npy');cid=np.load('cid.npy');x,y,z=cen.T;r,g,b=col.T
k=eval(sys.argv[2]);bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
o=bpy.data.objects[0];me=o.data;s,cam=scene(spp=6,world=(1,1,1),sun=1)
ids=sorted(set(isl[k]))
def mat(c):
    m=bpy.data.materials.new('c');m.use_nodes=True;nt=m.node_tree;b=nt.nodes['Principled BSDF'];b.inputs['Roughness'].default_value=.8
    w=nt.nodes.new('ShaderNodeWireframe');w.use_pixel_size=True;w.inputs[0].default_value=.8
    mx=nt.nodes.new('ShaderNodeMix');mx.data_type='RGBA';mx.inputs['A'].default_value=(*c,1);mx.inputs['B'].default_value=(.02,.02,.05,1)
    nt.links.new(w.outputs[0],mx.inputs['Factor']);nt.links.new(mx.outputs['Result'],b.inputs['Base Color']);return m
me.materials.clear();mi=np.zeros(len(isl),np.int32)
for n,i in enumerate(ids): me.materials.append(mat(colorsys.hsv_to_rgb(n*.381966%1,.5,.9)));mi[isl==i]=n
me.polygons.foreach_set('material_index',mi)
bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();bmesh.ops.delete(bm,geom=[bm.faces[i] for i in np.where(~k)[0]],context='FACES');bm.to_mesh(me)
c=tuple(map(float,sys.argv[3:6]));size=float(sys.argv[6]);R=int(sys.argv[8]) if len(sys.argv)>8 else 900;P=[]
import cv2,math
for n,vp in enumerate(sys.argv[7].split(';')):
    yaw,pit=map(float,vp.split(','));f=f'__WORK__/out/_i{n}.png';shot(f,c,size,yaw,pit,res=(R,R));P.append(f)
    im=cv2.imread(f);a,p=math.radians(yaw),math.radians(pit);d=np.array([math.sin(a)*math.cos(p),-math.cos(a)*math.cos(p),math.sin(p)]);rt=np.array([math.cos(a),math.sin(a),0]);up=np.cross(d,rt);up=up if up[2]>=0 or abs(up[2])<1e-9 else -up
    for i in ids:
        q=k&(isl==i);
        if q.sum()<6: continue
        m=cen[q].mean(0);m=cen[q][((cen[q]-m)**2).sum(1).argmin()]-np.array(c);u,v=m@rt,m@up
        cv2.putText(im,str(i),(int((u/size+.5)*R)-14,int((.5-v/size)*R)+6),0,.5,(0,0,255),1,cv2.LINE_AA)
    cv2.imwrite(f,im)
grid(P,sys.argv[1],min(3,len(P)));print(ids)
