"""Metric camera rig and shared material construction for Exposed Seabed."""
from math import atan, cos, sin, pi
import bpy
from mathutils import Vector

W,H,F,HORIZON,EYE=1672,941,1900.,225.,10.
PITCH=atan((.5*H-HORIZON)/F)
C,S=cos(PITCH),sin(PITCH)

def ground(u,v,z=0):
    r=(H*.5-v)/F
    t=(EYE-z)/(S-C*r)
    return Vector(((u-.5*W)*t/F,(C+S*r)*t,z))

def at_y(u,v,y):
    r=(H*.5-v)/F
    t=y/(C+S*r)
    return Vector(((u-.5*W)*t/F,y,EYE+(C*r-S)*t))

def project(p):
    x,y,z=p
    t=C*y-S*(z-EYE)
    return W*.5+F*x/t,H*.5-F*(S*y+C*(z-EYE))/t

def group(name):
    col=bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col

def rgb(s):
    s=s.strip('#')
    if len(s)==3: s=''.join(x+x for x in s)
    def conv(n):
        return n/12.92 if n<.04045 else ((n+.055)/1.055)**2.4
    return tuple(conv(int(s[i:i+2],16)/255) for i in (0,2,4))+(1.,)

def material(name,hexcolor,rough=.5,metal=0,bump=0):
    m=bpy.data.materials.get(name)
    if m: return m
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    t=m.node_tree; p=t.nodes.get('Principled BSDF')
    color=rgb(hexcolor) if isinstance(hexcolor,str) else tuple(hexcolor[:3])+(1.,)
    m.diffuse_color=p.inputs['Base Color'].default_value=color
    m.roughness=p.inputs['Roughness'].default_value=rough
    m.metallic=p.inputs['Metallic'].default_value=metal
    if bump>0:
        def add(id,x,y):
            n=t.nodes.new(id); n.location=(x,y); return n
        l=t.links.new
        space=add('ShaderNodeTexCoord',-1280,-100)
        noise=add('ShaderNodeTexNoise',-1020,-100)
        noise.inputs['Scale'].default_value=max(1.,min(28.,.06/bump))
        noise.inputs['Detail'].default_value=5
        noise.inputs['Roughness'].default_value=.68
        l(space.outputs['Object'],noise.inputs['Vector'])
        b=add('ShaderNodeBump',-395,-370)
        b.inputs['Distance'].default_value=bump
        b.inputs['Strength'].default_value=.48
        l(noise.outputs['Fac'],b.inputs['Height'])
        l(b.outputs[0],p.inputs['Normal'])
        ramp=add('ShaderNodeValToRGB',-640,320)
        for e,s,f in zip(ramp.color_ramp.elements,(.28,.72),(.58,1.28)):
            e.position=s; e.color=tuple(c*f for c in color[:3])+(1.,)
        l(noise.outputs[0],ramp.inputs[0]); l(ramp.outputs[0],p.inputs[0])
        rg=add('ShaderNodeMapRange',-650,-40)
        rg.inputs['From Min'].default_value=.25; rg.inputs['From Max'].default_value=.75
        rg.inputs['To Min'].default_value=max(.035,rough-.125)
        rg.inputs['To Max'].default_value=min(1.,rough+.135)
        l(noise.outputs[0],rg.inputs[0]); l(rg.outputs[0],p.inputs['Roughness'])
    return m

def camera():
    data=bpy.data.cameras.new('Coast • 40.91 mm')
    cam=bpy.data.objects.new('01  /  Exposed Seabed',data)
    group('00   •   Camera').objects.link(cam)
    bpy.context.scene.camera=cam
    cam.location=(0,0,EYE)
    cam.rotation_euler=(pi/2-PITCH,0,0)
    data.sensor_fit='HORIZONTAL'; data.lens=36*F/W
    data.clip_start=.25; data.clip_end=3000
    r=bpy.context.scene.render
    r.resolution_x=W; r.resolution_y=H; r.resolution_percentage=100
    return cam
