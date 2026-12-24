"""Sky shader, sea edge, silver spray, and the two viewing modes."""
from common import *
from shore import grid, Batch
import os
import numpy as np
import math
import random

class Nodes:
    def __init__(self,t):
        self.t=t; self.x=-1320;self.y=0
    def add(self,typ,x=None,y=None,label=''):
        n=self.t.nodes.new(typ);n.location=(self.x if x==None else x,self.y if y==None else y)
        if label:n.label=label
        self.y-=240
        if self.y<-1300:self.y=0;self.x+=230
        return n
    def wire(self,dst,v):
        if isinstance(v,bpy.types.NodeSocket):self.t.links.new(v,dst)
        else:dst.default_value=v
    def fn(self,kind,a,b=0,c=None):
        n=self.add('ShaderNodeMath');n.operation=kind;self.wire(n.inputs[0],a);self.wire(n.inputs[1],b)
        if c is not None:self.wire(n.inputs[2],c)
        return n.outputs[0]
    def vec(self,kind,a,b=None):
        n=self.add('ShaderNodeVectorMath');n.operation=kind;self.wire(n.inputs[0],a)
        if b is not None:self.wire(n.inputs[1],b)
        return n.outputs[1 if kind in ('DOT_PRODUCT','LENGTH','DISTANCE') else 0]
    def mix(self,f,a,b,kind='MIX'):
        n=self.add('ShaderNodeMixRGB');n.blend_type=kind
        for i,v in enumerate([f,a,b]):self.wire(n.inputs[i],v)
        return n.outputs[0]
    def map(self,val,a,b,c,d,smooth=False):
        n=self.add('ShaderNodeMapRange')
        if smooth:n.interpolation_type='SMOOTHSTEP'
        for i,v in enumerate([val,a,b,c,d]):self.wire(n.inputs[i],v)
        return n.outputs[0]
    def ramp(self,val,colors):
        n=self.add('ShaderNodeValToRGB')
        r=n.color_ramp
        for i,(k,c) in enumerate(colors):
            e=r.elements[i] if i<2 else r.elements.new(k)
            e.position=k;e.color=rgb(c) if type(c)==str else c
        self.wire(n.inputs[0],val)
        return n.outputs[0]
    def noise(self,p,s,d,r):
        n=self.add('ShaderNodeTexNoise')
        for i,v in zip(('Vector','Scale','Detail','Roughness'),(p,s,d,r)):self.wire(n.inputs[i],v)
        return n.outputs[0]
    def xyz(self,pos):
        n=self.add('ShaderNodeSeparateXYZ');self.wire(n.inputs[0],pos)
        return n.outputs
    def join(self,x,y,z):
        n=self.add('ShaderNodeCombineXYZ')
        for i,v in enumerate((x,y,z)):self.wire(n.inputs[i],v)
        return n.outputs[0]
    def em(self,col,strength=1):
        n=self.add('ShaderNodeEmission');self.wire(n.inputs[0],col);self.wire(n.inputs[1],strength)
        return n.outputs[0]
    def shaders(self,k,a,b):
        n=self.add('ShaderNodeMixShader')
        for i,v in enumerate([k,a,b]):self.wire(n.inputs[i],v)
        return n.outputs[0]

def tidy(t):
    # Arrange acyclic shader graphs in dependency order, including the sockets of nested groups.
    depths={}
    def walk(node,i):
        if depths.get(node,-1)>=i:return
        depths[node]=i
        for ip in node.inputs:
            for l in ip.links:walk(l.from_node,i+1)
    for n in t.nodes:
        if n.type in ('OUTPUT_MATERIAL','OUTPUT_WORLD','GROUP_OUTPUT'):walk(n,0)
    for d in set(depths.values()):
        y=0
        for n,k in depths.items():
            if k!=d:continue
            n.location=(490-317*k,y)
            y-=dict(TEX_NOISE=620,TEX_COORD=390,TEX_IMAGE=345,TEX_VORONOI=580,
                    BSDF_PRINCIPLED=680,GROUP=325,MATH=212,MAPPING=450,VALTORGB=325,
                    VECTOR_MATH=317,NEW_GEOMETRY=460,MAP_RANGE=355,LIGHT_PATH=486).get(n.type,280)

def sky():
    # The environment light is a procedural, silver overcast with a slit of warm sun.
    s=bpy.context.scene
    w=bpy.data.worlds.new('Northern squall   /   daylight')
    s.world=w;w.use_nodes=True;t=w.node_tree;t.nodes.clear()
    g=Nodes(t)
    d=g.vec('MULTIPLY',g.add('ShaderNodeTexCoord').outputs['Generated'],(1.,1.,1.))
    x,y,z=g.xyz(d)
    p=g.vec('MULTIPLY',d,(5.,5.,9.))
    wisps=g.noise(p,1.,8,.57)
    swell=g.noise(g.vec('ADD',p,(5.,9.,3.)),2.7,7,.58)
    clouds=g.fn('ADD',g.fn('MULTIPLY',wisps,.66),g.fn('MULTIPLY',swell,.34))
    skycol=g.ramp(clouds,[(.29,'#242633'),(.407,'#404553'),(.48,'#626879'),(.535,'#878b97'),(.568,'#c9c5c4'),(.603,(1.45,1.34,1.28,1)),(.645,(3.8,3.15,2.65,1))])
    skycol=g.mix(g.map(z,.081,-.043,0.,1.,True),skycol,(.56,.60,.71,1))
    # Radial shafts below the break in the clouds.
    sun=Vector((.379,1.,.118)).normalized()
    dist=g.vec('DISTANCE',d,sun)
    xdif=g.fn('SUBTRACT',x,sun.x);zdif=g.fn('SUBTRACT',z,sun.z+.006)
    angle=g.fn('ARCTAN2',xdif,zdif)
    noise=g.noise(g.join(angle,0.,0.),4.,4.,.55)
    rays=g.fn('MULTIPLY',g.map(noise,.38,.66,0.,1.,True),g.map(dist,.01,.18,.74,0.,True))
    rays=g.fn('MULTIPLY',rays,g.map(swell,.28,.67,.35,1.,True))
    halo=g.fn('ADD',g.map(dist,0.,.067,1.17,0.,True),g.map(dist,.001,.012,2.25,0.,True))
    skycol=g.mix(g.fn('ADD',rays,g.fn('MINIMUM',1.,halo)),skycol,(.465,.353,.302,1),'ADD')
    skycol=g.mix(g.map(dist,.0008,.014,1.,0.,True),skycol,(8.,6.7,5.2,1),'ADD')
    light=g.add('ShaderNodeLightPath')
    strength=g.fn('ADD',1.12,g.fn('MULTIPLY',light.outputs['Is Diffuse Ray'],1.18))
    bg=g.add('ShaderNodeBackground');g.wire(bg.inputs[0],skycol);g.wire(bg.inputs[1],strength)
    out=g.add('ShaderNodeOutputWorld')
    g.wire(out.inputs['Surface'],bg.outputs[0])
    tidy(t)
    col=group('01   •   Light   /   squall')
    def light(name,location,aim,kind,color,energy,size):
        data=bpy.data.lights.new(name,kind);ob=bpy.data.objects.new(name,data);col.objects.link(ob)
        ob.location=location
        ob.rotation_euler=(Vector(aim)-Vector(location)).to_track_quat('-Z','Y').to_euler()
        data.color=color;data.energy=energy
        if kind=='SUN':data.angle=size
        else:data.shape='DISK';data.size=size
        if name.startswith('Wet horizon'):
            data.shape='ELLIPSE';data.size_y=19.7
    light('Sun   /   break in the clouds',(55,102,63),(0,30,0),'SUN',(1.,.835,.666),3.6,.06)
    light('Sky   /   port side bounce',(-17,34,19),(7,52,3),'AREA',(1.,.9,.84),8300,19.)
    light('High haze   /   eastern edge',(44,58,28),(13,48,3),'AREA',(1.,.91,.81),11500,23.)
    light('Wet horizon   /   sea sheen',(-7.5,135,19),(-3,44,0),'AREA',(1.,.84,.68),715,1.7)

def falls():
    col=group('30   •   The drop   /   seawater and spindrift')
    # Arclength over the lip and down the curtain. Dense tessellation near the breaking wave.
    u=np.linspace(-1840,942,1123)[None,:]
    v=np.concatenate([np.linspace(-1.7,-.17,64,endpoint=False),np.linspace(-.17,.25,87,endpoint=False),np.linspace(.25,1.9,90)])[:,None]
    sn,cs=np.sin,np.cos
    sincos=lambda x: sn(x*1.279)+cs(x*1.735)+.72*sn(x*2.786)-.52*cs(x*3.129)
    crest=150+.084*np.maximum(-420,u)+.003*np.maximum(0,u)*.009*u+6*sn(.009*u)*cs(.015*u)
    t=(800-np.maximum(u,-625))/800
    scale=np.maximum(.105,(.23+.77*t))
    y=167./np.maximum(.237,.32+.68*t)+0*v
    cam=(H*.5-crest)/F
    x=y*(u-W*.5)/F/(C+S*cam)
    z=EYE+y*(C*cam-S)/(C+S*cam)
    swell=.56*sincos(.045*u+sn(.017*u)*.6+v*2)+.26*sincos(u*.115-v*3.7)+.18*sincos(u*.31+v*8.1)
    foam=sn(.086*u+v*3.71+.57*sn(.034*u))*.5+.33*cs(u*.274-v*9)+.22*sn(u*.65+sn(v*15))
    drape=(np.sqrt(v*v+.0016)-v)*.5
    arc=np.sqrt(np.maximum(v,0)+.009)
    dx=3.24*arc-26*drape+swell*.32
    x=x+dx
    y=y-.62*dx+6*drape
    z=z-21.*(v+drape)+swell*(.38+.03*np.maximum(0,-v))+.122*foam-.05*cs(u*.75)+4.3*drape
    m=material('Ocean   |   Veil of water','#3b9c95',.16,.06)
    ob=grid(col,'01   |   Cascade   •   sheared crest',x,y,z,m)
    me=ob.data
    a=me.attributes.new('sheet','FLOAT','POINT')
    a.data.foreach_set('value',np.broadcast_to(v,x.shape).astype('f').ravel())
    a=me.attributes.new('crest','FLOAT','POINT')
    a.data.foreach_set('value',((foam*.46+swell*.36)*.5+.5).astype('f').ravel())
    t=m.node_tree;p=t.nodes.get('Principled BSDF')
    g=Nodes(t)
    def attr(s):
        a=g.add('ShaderNodeAttribute');a.attribute_name=s;return a.outputs['Fac']
    sheet=attr('sheet');froth=attr('crest')
    P=g.add('ShaderNodeNewGeometry').outputs[0]
    streak=g.vec('MULTIPLY',P,(1.8,2.,.195))
    sh=g.noise(streak,1.,5,.67)
    noise=g.noise(P,1.5,6.,.67)
    alpha=g.fn('ADD',g.fn('MULTIPLY',froth,.63),g.fn('MULTIPLY',sh,.37))
    foamk=g.fn('ADD',g.map(g.fn('ABSOLUTE',sheet),.0,.122,.205,0.,True),alpha)
    col1=g.ramp(alpha,[(.12,'#132e31'),(.43,'#1e5d5a'),(.63,'#42b2a1'),(.86,'#9de9d8')])
    col1=g.mix(g.map(sheet,-.11,.045,1.,0.,True),col1,(.017,.046,.056,1))
    col1=g.mix(g.map(foamk,.688,.83,0.,1.,True),col1,(.75,.94,.98,1))
    drips=g.fn('ADD',sheet,g.fn('MULTIPLY',sh,.53))
    spray=g.map(drips,.439,1.06,0.,1.,True)
    col1=g.mix(spray,col1,(.44,.49,.55,1))
    g.wire(p.inputs[0],col1);g.wire(p.inputs['Emission Color'],col1)
    g.wire(p.inputs['Emission Strength'],g.map(drips,.38,1.,.24,.81))
    g.wire(p.inputs['Roughness'],g.map(foamk,.59,.9,.159,.43))
    p.inputs['IOR'].default_value=1.333
    b=g.add('ShaderNodeBump');g.wire(b.inputs['Height'],g.fn('ADD',noise,sh))
    b.inputs['Distance'].default_value=.24;b.inputs['Strength'].default_value=.39
    g.wire(p.inputs['Normal'],b.outputs[0]);tidy(t)
    # Tiny curled foam beads in clusters where breakers crest.
    rnd=random.Random(667);a=Batch()
    for k in range(215):
        i=rnd.randrange(390,1033);j=rnd.randrange(73,106)
        for _ in range(rnd.randint(4,22)):
            r=rnd.uniform(.025,.18)
            q=i+rnd.randrange(-4,5)
            X,Y,Z=x[j,q]+rnd.uniform(-.28,.28),y[j,q]+rnd.uniform(-.52,.52),z[j,q]+abs(rnd.gauss(.24,.53))
            aa=a.put([(X+r,Y,Z),(X,Y+r,Z),(X-r,Y,Z),(X,Y-r,Z),(X,Y,Z+r*1.6),(X,Y,Z-r)])
            for k in range(4):
                a.face([aa[k],aa[(k+1)%4],aa[-2]],0);a.face([aa[(k+1)%4],aa[k],aa[-1]],0)
    a.obj(col,'02   |   Spindrift', [material('Ocean   |   Salt foam','#e3fffa',.27)],True)

def interface(t,name,io,kind):
    return t.interface.new_socket(name=name,in_out=io,socket_type='NodeSocket'+kind)

def depth_pass(scene):
    """Record the first surface along the calibrated rays. No image overlay in the compositor."""
    before=scene.world
    layer=scene.view_layers[0]
    tmp=bpy.data.worlds.new('Z pass   |   Infinity')
    scene.world=tmp;tmp.use_nodes=True
    bg=tmp.node_tree.nodes.get('Background');bg.inputs[0].default_value=(1,1,1,1)
    sh=bpy.data.materials.new('Z pass   |   Metric depth')
    sh.use_nodes=True;g=Nodes(sh.node_tree)
    g.t.nodes.clear()
    l=g.add('ShaderNodeLightPath')
    path=g.fn('DIVIDE',l.outputs['Ray Length'],1150.)
    em=g.em((1,1,1,1),path)
    out=g.add('ShaderNodeOutputMaterial')
    g.wire(out.inputs[0],em)
    layer.material_override=sh
    r=scene.render
    scene.view_settings.view_transform='Raw';scene.view_settings.look='None'
    scene.view_settings.exposure=0
    r.resolution_percentage=200
    r.image_settings.file_format='PNG'
    r.image_settings.color_mode='BW';r.image_settings.color_depth='16'
    scene.cycles.samples=1;scene.cycles.use_denoising=False
    r.dither_intensity=0
    r.filter_size=.47
    r.filepath=os.path.join(os.environ.get('TMPDIR','/tmp'),'exposed-seabed-front-depth.png')
    bpy.ops.render.render(write_still=True,scene=scene.name)
    z=bpy.data.images.load(r.filepath)
    z.name='Registration   /   Distance • 1 km'
    z.colorspace_settings.name='Non-Color';z.pack()
    layer.material_override=None;scene.world=before
    bpy.data.materials.remove(sh);bpy.data.worlds.remove(tmp)
    r.image_settings.color_mode='RGB';r.image_settings.color_depth='8'
    scene.cycles.use_denoising=True;r.dither_intensity=1.;r.filter_size=1.15
    r.resolution_percentage=100
    return z

def calibration(source,z):
    # A fixed perspective projector. Its aperture is restricted by a first-hit depth pass,
    # so switching off a vessel or moving it cannot imprint the ship on the sand behind it.
    t=bpy.data.node_groups.new('01   •   Camera mapping   /   front surfaces only','ShaderNodeTree')
    interface(t,'Ray from survey eye','INPUT','Vector')
    interface(t,'Angle gate','INPUT','Float')
    interface(t,'Radiance','OUTPUT','Color')
    interface(t,'Coverage','OUTPUT','Float')
    g=Nodes(t);n=g.add('NodeGroupInput')
    d=n.outputs[0]
    x,y,h=g.xyz(d)
    q=g.vec('DOT_PRODUCT',d,(0,C,-S))
    v=g.vec('DOT_PRODUCT',d,(0,S,C))
    u=g.fn('MULTIPLY_ADD',g.fn('DIVIDE',x,q),F/W,.5)
    v=g.fn('MULTIPLY_ADD',g.fn('DIVIDE',v,q),F/H,.5)
    uv=g.join(u,v,0.)
    def tex(img,coords=uv):
        node=g.add('ShaderNodeTexImage')
        node.image=img;node.extension='EXTEND';node.interpolation='Closest'
        g.wire(node.inputs['Vector'],coords)
        return node.outputs[0]
    ref=tex(source)
    depth=g.fn('MULTIPLY',tex(z),1150.)
    real=g.vec('LENGTH',d)
    diff=g.fn('ABSOLUTE',g.fn('SUBTRACT',real,depth))
    # Thin rails and wire edges can fall on different subsamples on a second render.
    # Match one of four adjacent rays within half a source texel at silhouettes.
    for dx,dy in ((-1,0),(0,-1),(1,0),(0,1)):
        adjacent=g.vec('ADD',uv,(.5*dx/W,.5*dy/H,0.))
        zside=g.fn('MULTIPLY',tex(z,adjacent),1150.)
        diff=g.fn('MINIMUM',diff,g.fn('ABSOLUTE',g.fn('SUBTRACT',real,zside)))
    allowed=g.fn('MULTIPLY_ADD',real,.028,.65)
    vis=g.fn('LESS_THAN',diff,allowed)
    attr=g.add('ShaderNodeAttribute')
    attr.attribute_type='VIEW_LAYER';attr.attribute_name='project_concept'
    coverage=g.fn('MULTIPLY',g.fn('MULTIPLY',n.outputs[1],vis),attr.outputs['Fac'])
    coverage=g.fn('MULTIPLY',coverage,g.fn('GREATER_THAN',q,0))
    edge=g.fn('MAXIMUM',g.fn('ABSOLUTE',g.fn('SUBTRACT',u,.5)),g.fn('ABSOLUTE',g.fn('SUBTRACT',v,.5)))
    coverage=g.fn('MULTIPLY',coverage,g.fn('LESS_THAN',edge,.5003))
    out=g.add('NodeGroupOutput')
    g.wire(out.inputs[0],ref);g.wire(out.inputs[1],coverage)
    tidy(t);return t

def air(cam,projected=False):
    s=bpy.context.scene;projector=None
    if projected:
        path=os.path.realpath(os.path.join(os.path.dirname(__file__),'../../ExposedSeabed-Wide-PBR.png'))
        source=bpy.data.images.load(path)
        source.pack()
        z=depth_pass(s)
        projector=calibration(source,z)
        # The sky uses only pixels marked as infinity in the visibility pass.
        t=s.world.node_tree;g=Nodes(t)
        d=g.add('ShaderNodeTexCoord').outputs['Generated']
        d=g.vec('MULTIPLY',d,(1150.,1150.,1150.))
        a=g.add('ShaderNodeGroup');a.node_tree=projector
        g.wire(a.inputs[0],d)
        transform=g.add('ShaderNodeVectorTransform')
        transform.vector_type='POINT';transform.convert_from='CAMERA';transform.convert_to='WORLD'
        transform.inputs[0].default_value=(0,0,0)
        eye=g.vec('DISTANCE',transform.outputs[0],(0.,0.,10.))
        g.wire(a.inputs[1],g.fn('MULTIPLY',g.add('ShaderNodeLightPath').outputs['Is Camera Ray'],g.map(eye,.004,.16,1.,0.,True)))
        output=next(x for x in t.nodes if x.type=='OUTPUT_WORLD')
        orig=output.inputs[0].links[0].from_socket
        image_bg=g.add('ShaderNodeBackground')
        g.wire(image_bg.inputs[0],a.outputs[0])
        mix=g.shaders(g.fn('MULTIPLY',a.outputs[1],.953),orig,image_bg.outputs[0])
        g.wire(output.inputs[0],mix);tidy(t)
    t=bpy.data.node_groups.new('02   •   Littoral air   /   mist and salt spray','ShaderNodeTree')
    interface(t,'Surface','INPUT','Shader')
    interface(t,'Surface','OUTPUT','Shader')
    g=Nodes(t);inp=g.add('NodeGroupInput')
    geo=g.add('ShaderNodeNewGeometry')
    pos=geo.outputs[0];light=g.add('ShaderNodeLightPath')
    camera=light.outputs['Is Camera Ray'];r=light.outputs['Ray Length']
    x,y,h=g.xyz(pos)
    # Strata of moist air. Sea spray rises higher on the rift side.
    distant=g.map(r,48.,590.,0.,.309)
    low=g.map(h,16.,-.9,.006,.14,True)
    low=g.fn('MULTIPLY',low,g.map(r,78.,264.,0.,1.,True))
    turbulence=g.noise(g.vec('MULTIPLY',pos,(.17,.129,.245)),1.,5.,.56)
    offshore=g.map(x,-33.,-65.,0.,1.,True)
    drift=g.fn('MULTIPLY_ADD',turbulence,5.,-2.5)
    plume=g.map(g.fn('SUBTRACT',h,drift),-.38,-11.,0.,1.,True)
    plume=g.fn('MULTIPLY',plume,g.map(x,-8.,-18.,0.,1.))
    coast=g.fn('MULTIPLY',offshore,g.map(h,14.,-1.,.002,.41,True))
    k=g.fn('ADD',g.fn('ADD',low,distant),g.fn('ADD',coast,plume))
    k=g.fn('MINIMUM',k,.92)
    k=g.fn('MULTIPLY',camera,k)
    fog=g.mix(turbulence,(.32,.355,.413,1),(.622,.646,.705,1))
    sh=g.shaders(k,inp.outputs[0],g.em(fog))
    if projector:
        delta=g.vec('SUBTRACT',pos,(0.,0.,10.))
        # Cycles starts each primary ray on the clip plane. Query the optical centre directly.
        transform=g.add('ShaderNodeVectorTransform')
        transform.vector_type='POINT';transform.convert_from='CAMERA';transform.convert_to='WORLD'
        transform.inputs[0].default_value=(0,0,0)
        eye=g.vec('SUBTRACT',transform.outputs[0],(0.,0.,10.))
        vis=g.fn('MULTIPLY',camera,g.map(g.vec('LENGTH',eye),.004,.16,1.,0.,True))
        a=g.add('ShaderNodeGroup');a.node_tree=projector
        g.wire(a.inputs[0],delta);g.wire(a.inputs[1],vis)
        factor=g.fn('MULTIPLY',a.outputs[1],.955)
        sh=g.shaders(factor,sh,g.em(a.outputs[0]))
    out=g.add('NodeGroupOutput');g.wire(out.inputs[0],sh);tidy(t)
    for m in bpy.data.materials:
        if not m.node_tree:continue
        for node in list(m.node_tree.nodes):
            if node.type!='OUTPUT_MATERIAL' or not node.inputs[0].is_linked:continue
            surf=node.inputs[0].links[0].from_socket
            wrapper=m.node_tree.nodes.new('ShaderNodeGroup');wrapper.node_tree=t
            wrapper.label='Sea mist   /   Camera mapping';wrapper.width=211
            wrapper.location=node.location
            node.location.x+=275
            m.node_tree.links.new(surf,wrapper.inputs[0]);m.node_tree.links.new(wrapper.outputs[0],node.inputs[0])
