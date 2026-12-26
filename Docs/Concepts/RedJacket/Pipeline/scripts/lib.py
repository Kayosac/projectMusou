import bpy,math
from mathutils import Vector
def scene(world=(.75,.75,.8),sun=2.2,engine='CYCLES',spp=16):
    s=bpy.context.scene
    s.render.engine=engine
    if engine=='CYCLES':
        s.cycles.samples=spp; s.cycles.use_denoising=False; s.cycles.max_bounces=3
    s.view_settings.view_transform='Standard'
    w=bpy.data.worlds.new('w');s.world=w;w.use_nodes=True
    b=w.node_tree.nodes['Background'];b.inputs[0].default_value=(*world,1);b.inputs[1].default_value=.75
    l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN'));l.data.energy=sun;l.data.angle=.2;l.rotation_euler=(.9,.15,.5);s.collection.objects.link(l)
    cam=bpy.data.objects.new('cam',bpy.data.cameras.new('cam'));s.collection.objects.link(cam);s.camera=cam;cam.data.type='ORTHO'
    cam.data.clip_start=.001
    return s,cam
def shot(path,center,size,yaw=0,pitch=0,res=(700,700),dist=3):
    s=bpy.context.scene;cam=s.camera
    a=math.radians(yaw);p=math.radians(pitch)
    d=Vector((math.sin(a)*math.cos(p),-math.cos(a)*math.cos(p),math.sin(p)))
    c=Vector(center);cam.location=c+d*dist
    cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler()
    cam.data.ortho_scale=size;s.render.resolution_x,s.render.resolution_y=res
    s.render.filepath=path;bpy.ops.render.render(write_still=True)
def grid(paths,out,cols):
    import cv2,numpy as np
    I=[cv2.imread(p) for p in paths]
    h=max(i.shape[0] for i in I);w=max(i.shape[1] for i in I)
    I=[cv2.copyMakeBorder(i,0,h-i.shape[0],0,w-i.shape[1],cv2.BORDER_CONSTANT) for i in I]
    while len(I)%cols: I.append(np.zeros_like(I[0]))
    cv2.imwrite(out,np.vstack([np.hstack(I[k:k+cols]) for k in range(0,len(I),cols)]))

def rawtex():
    """the raw model looks for its textures under the generator's names: give it raw/tex/base.jpg"""
    import os
    for m in bpy.data.materials:
        if not m.node_tree: continue
        for l in m.node_tree.links:
            if l.to_socket.name=='Base Color' and l.from_node.type=='TEX_IMAGE': l.from_node.image=bpy.data.images.load(os.path.abspath('raw/tex/base.jpg'))
        for l in list(m.node_tree.links):
            if l.to_socket.name in('Normal','Roughness','Metallic') and l.to_node.type=='BSDF_PRINCIPLED': m.node_tree.links.remove(l)
        b=m.node_tree.nodes.get('Principled BSDF')
        if b: b.inputs['Roughness'].default_value=.6;b.inputs['Metallic'].default_value=0
