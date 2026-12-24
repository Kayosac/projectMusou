"""Volcanic coast. Units are metres. The strand, channel bed and water are separate meshes."""
import math, random
from math import sin,cos,tau,pi,sqrt,exp,atan2
import bpy
import numpy as np
from mathutils import Vector
from common import *

R=random.Random(8093)
U=R.uniform
def choice(x): return R.choice(x)
def mesh(col,name,verts,faces,mats,mi=None,smooth=False):
    me=bpy.data.meshes.new(name)
    me.from_pydata(verts,[],faces)
    for m in mats: me.materials.append(m)
    if mi is not None: me.polygons.foreach_set('material_index',np.array(mi,dtype=np.int32))
    if smooth: me.polygons.foreach_set('use_smooth',np.ones(len(faces),bool))
    me.update()
    ob=bpy.data.objects.new(name,me)
    col.objects.link(ob)
    return ob

def grid(col,name,x,y,z,mat):
    verts=np.stack(np.broadcast_arrays(x,y,z),axis=-1)
    h,w=verts.shape[:2]
    v=np.arange(h*w,dtype='i').reshape((h,w))[:-1,:-1]
    faces=np.stack((v,v+1,v+1+w,v+w),axis=-1)
    me=bpy.data.meshes.new(name)
    me.vertices.add(h*w)
    me.vertices.foreach_set('co',np.asarray(verts,dtype='f').ravel())
    me.loops.add(faces.size)
    me.loops.foreach_set('vertex_index',faces.ravel())
    me.polygons.add(v.size)
    me.polygons.foreach_set('loop_start',np.arange(0,faces.size,4,dtype='i'))
    me.polygons.foreach_set('use_smooth',np.ones(v.size,dtype=bool))
    me.materials.append(mat); me.update()
    ob=bpy.data.objects.new(name,me)
    col.objects.link(ob)
    return ob

def interp(x,points):
    if x<=points[0][0]: return points[0][1]
    for (a,b),(c,d) in zip(points,points[1:]):
        if x<c: return b+(x-a)*(d-b)/(c-a)
    return points[-1][-1]

# The inner limits of the column fields, surveyed on the sand datum.
WEST=[(-10,8),(20,6),(24,3.5),(26,.8),(28,-1.8),(31,-5),(33,-7.6),(35,-9.1),(38,-9.8),(40,-10.7),(43,-9.1),(46,-11),(49,-13.4),(53,-16.3),(56,-17),(59,-14.5),(63,-13.4),(68,-13.3),(70,-15.4),(74,-14.8),(80,-19.4),(86,-22.1),(94,-27.7),(103,-34),(112,-35.4),(128,-40.5),(150,-40.2),(166,-39),(177,-33),(200,-28),(226,-15.5),(247,-5),(300,2)]
EAST=[(-10,6),(20,10.3),(23,11.8),(27,11.6),(30,10.2),(31.9,10.35),(33,12.55),(35.3,11.95),(38,13.7),(40.4,13),(42,9.1),(44.3,9.6),(46,14.3),(48,13.8),(51,14.5),(55,17.4),(59,20),(62,22),(68,26),(74,32),(80,33),(88,28),(101,24),(111,17),(120,7.4),(128,5.6),(135,10),(145,15),(160,10.5),(171,7),(182,-1),(193,-8.8),(205,-11.4),(221,-11.1),(233,-8.5),(240,-13),(270,-28)]
def west(y): return interp(y,WEST)
def east(y): return interp(y,EAST)

def shingle():
    col=group('10   •   Intertidal flats   /   black sand and tide pools')
    sand=material('Littoral   |   Magnetite & silt','#30292a',.49,0,.015)
    t=sand.node_tree; p=t.nodes.get('Principled BSDF'); l=t.links.new
    # Low wet areas catch near-specular reflections.
    geo=t.nodes.new('ShaderNodeNewGeometry'); geo.location=(-1200,-580)
    sep=t.nodes.new('ShaderNodeSeparateXYZ'); sep.location=(-990,-680); l(geo.outputs[0],sep.inputs[0])
    wet=t.nodes.new('ShaderNodeMapRange'); wet.location=(-800,-560)
    l(sep.outputs[2],wet.inputs[0])
    for i,f in enumerate((-.021,.043,.32,.62),1): wet.inputs[i].default_value=f
    l(wet.outputs[0],p.inputs['Roughness'])
    p.inputs['Specular IOR Level'].default_value=.075; p.inputs['Coat Weight'].default_value=.006; p.inputs['Coat Roughness'].default_value=.28
    # Granular matte quartz over a dark magnetic substrate.
    from weather import Nodes,tidy
    g=Nodes(t)
    sandtone=p.inputs[0].links[0].from_socket
    flecks=g.noise(geo.outputs[0],67.,2.,.64)
    veins=g.noise(geo.outputs[0],5.1,6.,.7)
    tint=g.ramp(veins,[(.18,'#1b1718'),(.37,'#413636'),(.575,'#c6bdaf'),(.71,'#fff5d2')])
    color=g.mix(.89,sandtone,tint,'MULTIPLY')
    color=g.mix(g.map(flecks,.655,.81,0.,.39),color,(.43,.41,.4,1))
    g.wire(p.inputs['Base Color'],color)
    g.wire(p.inputs['Roughness'],g.fn('ADD',wet.outputs[0],g.fn('MULTIPLY_ADD',veins,.53,-.25)))
    tidy(t)
    water=material('Littoral   |   Silver film  •  tidal water','#433f3e',.085,.1)
    p=water.node_tree.nodes.get('Principled BSDF')
    p.inputs['IOR'].default_value=1.333
    p.inputs['Transmission Weight'].default_value=.42
    p.inputs['Emission Color'].default_value=(.097,.108,.134,1); p.inputs['Emission Strength'].default_value=.56
    p.inputs['Coat Weight'].default_value=.38
    p.inputs['Coat Roughness'].default_value=.06
    t=water.node_tree;l=t.links.new
    pos=t.nodes.new('ShaderNodeTexCoord');pos.location=(-1190,110)
    scale=t.nodes.new('ShaderNodeVectorMath');scale.operation='MULTIPLY';scale.location=(-950,100)
    scale.inputs[1].default_value=(5.7,12.,1.8);l(pos.outputs['Object'],scale.inputs[0])
    n=t.nodes.new('ShaderNodeTexNoise');n.location=(-700,100);l(scale.outputs[0],n.inputs[0])
    n.inputs['Scale'].default_value=1.;n.inputs['Detail'].default_value=3.7
    b=t.nodes.new('ShaderNodeBump'); b.location=(-460,0)
    b.inputs['Distance'].default_value=.014; b.inputs['Strength'].default_value=.57
    l(n.outputs[0],b.inputs['Height']);l(b.outputs[0],p.inputs['Normal']);l(b.outputs[0],p.inputs['Coat Normal'])
    # Pixel-space survey of the centre line and half-width of the main channel.
    course=[(248,875,120),(296,786,48),(312,702,37),(333,567,29),(344,513,22),(355,462,31),(368,520,67),(379,627,41),(387,664,46),(398,618,36),(405,630,31),(412,711,51),(421,775,43),(430,798,39),(443,734,46),(452,618,60),(463,525,45),(475,485,39),(483,487,37),(497,553,55),(503,557,58),(511,475,53),(536,423,40),(566,405,29),(586,363,43),(601,344,35),(616,358,46),(638,397,33),(660,473,39),(689,565,44),(707,552,39),(739,632,58),(753,650,70),(774,683,76),(804,823,82),(826,960,78),(850,1106,86),(895,1308,137),(935,1495,106),(1080,2014,95),(1510,1950,120)]
    def spline(x,knots):
        a,b=np.array(knots,float).T
        k=np.gradient(b,a)
        j=(np.searchsorted(a,x)-1).clip(0,len(a)-2)
        w=a[j+1]-a[j];r=np.clip((x-a[j])/w,0.,1.)
        return (1-r)**2*((1+2*r)*b[j]+r*w*k[j])+r*r*((3-2*r)*b[j+1]+(r-1)*w*k[j+1])
    y=np.concatenate([np.linspace(12,52,475,endpoint=False),np.linspace(52,96,285,endpoint=False),np.linspace(96,176,220,endpoint=False),np.linspace(176,260,120)])[:,None]
    left=np.interp(y,*zip(*WEST))-1.95-.004*y
    right=np.maximum(left+10,np.interp(y,*zip(*EAST))+np.minimum(6.,1.+y*.024))
    x=left+1.42+(right-left-1.42)*np.linspace(0,1,409)[None,:]
    t=C*y+S*EYE
    v=H*.5-F*(y*S-C*EYE)/t;u=W*.5+F*x/t
    sn,cs=np.sin,np.cos
    def tide(s): return (sn(s*(x+.58*y)+.78*cs(s*y))*cs(s*(y-.51*x))+sn(s*(x*.4-.852*y)-.67*sn(s*x))*cs(s*(.73*x+y*1.23)))*.59
    rough=(tide(.7)*.48+tide(2.75)*.23+tide(5.8)*.15+tide(13)*.09+tide(30)*.05)
    mid=spline(v,[(a,b) for a,b,c in course]); width=spline(v,[(a,c) for a,b,c in course])
    d=(np.abs(u-mid)-width)*t/F
    def pool(cx,cy,rx,ry,angle=0.):
        p=u-cx;q=v-cy
        return ((np.hypot((p+angle*q)/rx,q/ry)-1.)*min(rx,ry*2.8))*t/F
    for a in [(1065,743,283,51,-.55),(1213,830,158,34,-.48),(697,576,152,38,.6),(753,685,106,20,-2.1),(821,628,95,17,1.9),(494,552,136,11,4.4),(373,424,151,10,-.9),(993,388,230,7,-.2),(724,354,173,6,2.1),(1545,905,83,31,-2.3),(1290,700,115,10,-1.5),(300,571,95,10,-1)]:
        d=np.minimum(d,pool(*a))
    d=d+rough*1.42+.22*tide(1.86)
    z=np.clip(d*.092,-.13,.036)+rough*.036+.012*tide(3.65)+.007*tide(19.6)+.003*tide(50.)
    z+=np.clip(.022*tide(.35)+.016*tide(.159),-.021,.058)
    z+=np.clip(.066*(np.abs(x-left)-.7),0.,.01)
    grid(col,'01   |   Ripples in black volcanic sand',x,y,z,sand)
    for i in (0,-1):
        sx=x[:,i:i+1] if i==0 else x[:,-1:]
        sz=z[:,i:i+1] if i==0 else z[:,-1:]
        scarp=material('Littoral   |   Undercut','#2b2727',.58,.01,.039)
        grid(col,'00   |   Silt seam',sx+np.array([0.,-2.75]),y,sz+np.array([0.,-31.]),scarp)
    # Continuous thin water sheet under the exposed portions.
    w=x[:,::5]
    wave=.00224*(sn(w*2.6-y*13.1)+.55*sn(w*6.8+y*10.9)+.38*sn(w*4.5-y*21.4))
    grid(col,'02   |   Low tide  •  sea level',w,y,wave,water)

def stone_mats():
    mats=[material('Basalt   |   '+n,c,r,.045,.036) for n,c,r in [
        ('Coal','#363337',.42),('Dolerite','#464448',.38),('Pillar','#393739',.45),('Pewter','#555155',.37),('Lustre','#3e3b40',.29),('Dry joint','#2c2729',.54),('Flake','#655f5a',.39),('Wet plane','#494448',.31)]]
    for m in mats:
        t=m.node_tree; l=t.links.new
        noise=next(n for n in t.nodes if n.type=='TEX_NOISE')
        coord=next(n for n in t.nodes if n.type=='TEX_COORD')
        sc=t.nodes.new('ShaderNodeVectorMath');sc.operation='MULTIPLY';sc.location=(-1270,-135)
        coord.location=(-1560,-120);sc.inputs[1].default_value=(1.3,1.32,.51)
        l(coord.outputs['Object'],sc.inputs[0]);l(sc.outputs[0],noise.inputs[0])
        # Hairline mineral veins on the caps, down the striated faces.
        vor=t.nodes.new('ShaderNodeTexVoronoi');vor.feature='DISTANCE_TO_EDGE';vor.location=(-990,-545)
        vor.inputs['Scale'].default_value=1.17
        l(sc.outputs[0],vor.inputs[0])
        vein=t.nodes.new('ShaderNodeMapRange');vein.location=(-775,-560)
        vein.inputs['From Max'].default_value=.016;vein.inputs['To Max'].default_value=.34
        l(vor.outputs[0],vein.inputs[0])
        plus=t.nodes.new('ShaderNodeMath');plus.operation='ADD';plus.location=(-555,-565)
        l(vein.outputs[0],plus.inputs[0]);l(noise.outputs[0],plus.inputs[1])
        b=next(n for n in t.nodes if n.type=='BUMP')
        l(plus.outputs[0],b.inputs['Height'])
        p=t.nodes.get('Principled BSDF')
        p.inputs['Specular IOR Level'].default_value=.29;p.inputs['Coat Weight'].default_value=.085;p.inputs['Coat Roughness'].default_value=.27
        from weather import Nodes,tidy
        g=Nodes(t)
        coord=coord.outputs['Object']
        base=p.inputs[0].links[0].from_socket
        co=g.vec('MULTIPLY',coord,(2.9,3.2,.69))
        striae=g.noise(co,3.8,5.2,.7)
        grind=g.noise(coord,56.,2.4,.67)
        cut=g.ramp(striae,[(.3,'#3d3a39'),(.46,'#8a8280'),(.61,'#faf7f4'),(.68,(1.5,1.32,1.16,1))])
        w=g.mix(.79,base,cut,'MULTIPLY')
        w=g.mix(g.map(grind,.64,.79,0.,.21,True),w,(.78,.66,.55,1))
        w=g.mix(g.map(vein.outputs[0],0.,.26,.6,0.),w,(.0028,.0026,.003,1))
        g.wire(p.inputs[0],w)
        fine=g.add('ShaderNodeBump');g.wire(fine.inputs['Normal'],b.outputs[0])
        fine.inputs['Distance'].default_value=.014;fine.inputs['Strength'].default_value=.65
        g.wire(fine.inputs['Height'],g.fn('ADD',striae,g.fn('MULTIPLY',grind,.39)))
        g.wire(p.inputs['Normal'],fine.outputs[0]);g.wire(p.inputs['Coat Normal'],fine.outputs[0])
        tidy(t)
    return mats

class Batch:
    def __init__(self):
        self.v=[];self.f=[];self.m=[]
    def put(self,points):
        a=len(self.v);self.v.extend(points);return list(range(a,len(self.v)))
    def face(self,verts,mi):
        self.f.append(verts);self.m.append(mi)
    def strip(self,prev,nxt,mi,split=False):
        for i in range(len(prev)):
            m=mi[i] if isinstance(mi,list) else mi
            a,b,c,d=prev[i-1],prev[i],nxt[i],nxt[i-1]
            if split and R.random()<.46:
                self.face((a,b,c),m);self.face((a,c,d),m)
            else: self.face((a,b,c,d),m)
    def obj(self,col,name,mats,smooth=False):
        if not self.v:return
        return mesh(col,name,self.v,self.f,mats,self.m,smooth)

def cell(x,y,r,nearby):
    # Intersect the perpendicular bisectors of neighbouring joint centres.
    uv=[(-r,-r),(r,-r),(r,r),(-r,r)]
    for a,b in nearby:
        dx,dy=a-x,b-y
        d=(dx*dx+dy*dy)*.5
        if d<.00001 or d>1.8*r*r:continue
        out=[]
        e=uv[-1];h=e[0]*dx+e[1]*dy-d
        for p in uv:
            k=p[0]*dx+p[1]*dy-d
            if (h>0)!=(k>0):
                t=h/(h-k);out.append((e[0]+t*(p[0]-e[0]),e[1]+t*(p[1]-e[1])))
            if k<=0:out.append(p)
            e=p;h=k
        uv=out
    return uv

def prism(batch,x,y,h,bottom,poly,scale,lean,detail=1):
    # Fracture clipping, a split crown and a narrow lip for grazing highlights.
    r=R.random
    p=[]
    for i,a in enumerate(poly):
        b=poly[i-1]
        if (b[0]-a[0])**2+(b[1]-a[1])**2<scale**2*.002:continue
        if detail and r()<.63:
            t=U(.035,.16)
            p.extend([(a[0]+t*(c[0]-a[0]),a[1]+t*(c[1]-a[1])) for c in (b,poly[(i+1)%len(poly)])])
        else:p.append(a)
    if len(p)<3:p=poly
    slopex,slopey=U(-.065,.065),U(-.065,.065)
    bevel=min(.084,scale*U(.011,.041))
    hh=[a*slopex+b*slopey+U(-.014,.014)*scale for a,b in p]
    rad=[U(.977,1.025) for a in p]
    nib=[U(.25,1.65)*bevel*(2.3 if r()<.12 else 1.) for a in p]
    mat=choice([0,0,1,2,2,2,3,4,5,7])
    side=[mat if r()<.76 else choice([1,2,0,4,5]) for a in p]
    depth=max(.15,h-bottom)
    rings=[(depth,1.045),(min(depth*.76,scale*1.4),1.0)]
    if detail:rings.append((min(depth*.52,scale*.39),.994))
    rings.extend([(.0,.984),(-1.,.982)])
    prev=None
    for k,(level,sz) in enumerate(rings):
        vs=[]
        for i,(a,b) in enumerate(p):
            d=level if level>0 else (nib[i] if level==0 else .0)
            ss=sz*rad[i]
            if level<0:ss-=nib[i]/scale*1.53
            if level>0:ss+=U(-.023,.023)
            vs.append((x+a*ss-lean*d,y+b*ss-.021*d,h+hh[i]-d))
        ring=batch.put(vs)
        if prev:batch.strip(prev,ring,side if level>=0 else [choice([mat,1,7,3]) for a in p],detail)
        else:batch.face(ring[::-1],5)
        prev=ring
    cap=choice([mat,mat,1,3,7,7])
    if not detail:batch.face(prev,cap)
    else:
        mid=batch.put([(x+U(-.08,.08)*scale,y+U(-.08,.08)*scale,h+scale*U(-.011,.024))])[0]
        for i in range(len(p)):
            batch.face((prev[i-1],prev[i],mid),cap if r()<.91 else choice([1,7,3]))
    return (x,y,h,p,scale)

def terraces():
    global stones
    stones=stone_mats()
    col=group('20   •   Basalt   /   cooling joints and terraces')
    # Quasi-hexagonal seed field. Joint spacing grows along the valley.
    rows=[]; y=9.
    while y<283:
        s=interp(y,[(8,3.1),(25,2.91),(30,2.54),(36,1.86),(45,1.82),(60,2.07),(95,2.64),(148,3.26),(218,4.1),(285,5.3)])
        xx=-62-s*R.random();row=[]
        while xx<108:
            row.append((xx+U(-.28,.28)*s,y+U(-.29,.29)*s))
            xx+=s
        rows.append((s,row));y+=s*.874
    batches={}; crops=[]
    for j,(s,row) in enumerate(rows):
        adj=[p for size,rr in rows[max(0,j-3):j+4] for p in rr]
        for x,y in row:
            left=x-west(y);right=x-east(y)
            if left>1.3 and right<-.1:continue
            if y<36 and x>0 and right<.15: continue
            if y<40 and 9<x<13.4 and 32.05<y<38.55:continue
            if 37<y<41.9 and x<13.2 and x>7.3:continue
            if x>max(21,y*.55)+7 or x<-max(20,y*.49)-5:continue
            if y<19:continue
            if left<1.3:
                if left<-(5.+y*.025) and y>35:continue
                k='01  /  Rift   •   foreground' if y<36 else '02  /  Western precipice' if y<130 else '03  /  Outer reef'
                if y<36:
                    h=.15+max(0,min(1.82,-left*.292))+U(-.32,.33)
                    if y<31:h+=.34+.42*cos(13*x+8.1*y)
                    if y<33 and -14.0<x<-6. and y>27.3:
                        h=min(h,interp(y,[(27.,2.05),(28.2,1.79),(30.,1.41),(32.,1.23)]))
                    if 22<y<23.5 and -2.2<x<-.9:h=1.78
                    if 25<y<26 and -8.5<x<-7.3:h=1.21
                    if 26.5<y<28 and -9.7<x<-9.:h=2.39
                    if 21<y<22 and -10.2<x<-9.:h=2.53
                    if 23<y<24 and -.7<x<1.5:h=.45
                elif y<162:
                    h=U(.065,.64)+.115*max(0.,-left-1)
                    if left< -3.5: h-=max(0.,-left-3.5)*U(.4,1.65)
                    if left>.1:h*=.42
                else:h=.34+max(0,-left)*.57+U(-.33,.75)+max(0,(y-191)*.059)
                bot=-35. if y>=33 else -9.
                lean=.19 if y>=33 else .094
            else:
                k='04  /  Quayside' if y<54 else ('05  /  Dry terraces' if y<116 else '06  /  The escarpment')
                g=right+1.1*sin(.41*y)+.53*cos(x*1.5)
                if y<53:
                    h=.67+.4*int(max(0,g)/2.4)+U(-.27,.29)
                    if y<32.:h=.56+.62*int(max(0,g)/2)+U(-.19,.14)
                    if 10.9<x<12.2 and 30.75<y<32.3:h=.25
                    if 10.1<x<10.9 and 29.7<y<30.75:h=.67
                    if y<41 and x>14:h+=1.25
                    if 41.5<y<46:h+=.26
                elif y<81:
                    h=.84+1.55*int(max(0,g)/3.7)+U(-.22,.32)
                elif y<110:
                    h=1.15+2.82*int(max(0,g)/4.65)+U(-.43,.37)+(y-81)*.058
                else:
                    w=.46+.54*min(1,(y-93)/58)
                    h=(1.81+4.35*int(max(0,g)/7.7))*w+U(-.54,.76)+2.1*max(0.,sin(.142*y-.3))
                    if y>161: h*=.71
                    if y>205:h*=.84
                    if g<3:h*=.63
                h=min(h,interp(y,[(40,6),(73,8),(84,12),(103,16),(117,19),(126,17),(140,14),(158,13),(184,12.2),(230,13.6),(255,8),(280,9)])+.9*sin(y*.44+x*.18)+U(-.31,.48))
                bot=-4.;lean=.127
            if x<0 and y>120: h-=min(5.1,(y-120)*.095)*max(0,min(1,(-x-6)/14))
            if x>0 and y>140:h-=max(0,min(2.4,(y-140)*.056))
            if 32<y<54 and x<-11:h-=min(4,(y-32)*1.27)*min(1,(-x-11)/6.5)*max(0,min(1,(-left-1.)/3.))
            if left<1.3 and left>-2.45 and y>32:h=max(h,.14+.13*cos(y*1.36+x))
            if y>250:h-=.1*(y-250)
            poly=cell(x,y,s*1.1,adj)
            if len(poly)<3:continue
            b=batches.setdefault(k,Batch())
            a=prism(b,x,y,h,bot,poly,s,lean,1 if y<92 else 0)
            if h>.21 and ((left<1.3 and left>-3.9) or (right<5.2 and right>0) or (y>83 and right<18)):
                crops.append((a,1 if left<=1.3 else -1))
    # Rock supporting the two orange floats and the trawl net.
    lip=[(1450,675),(1470,684),(1515,697),(1556,707),(1610,697),(1625,671),(1580,643),(1505,642),(1453,658)]
    outline=[ground(u,v,1.5) for u,v in lip]
    bx=sum(p.x for p in outline)/len(lip);by=sum(p.y for p in outline)/len(lip)
    poly=[(p.x-bx,p.y-by) for p in outline]
    b=batches['04  /  Quayside']
    prism(b,bx,by,1.50,-3.,poly,2.1,.11)
    for k,b in sorted(batches.items()):
        b.obj(col,k,stones)
    return crops

def shorelife(crops):
    col=group('21   •   Strandline   /   holdfasts, limpets and shingle')
    palette=[material('Kelp   |   '+str(i),c,.225,.08,.0025) for i,c in enumerate(['#534110','#746019','#8b7324','#403508','#665313','#96813c'])]
    shells=[material('Balanus   |   '+str(i),c,.41,.02,.0009) for i,c in enumerate(['#ded1b9','#f8edd5','#a58976','#514033','#c3a17e'])]
    tufts=Batch(); shell=Batch();grit=Batch()
    def limpet(x,y,z,r,n=(0,0,1)):
        # Ribbed calcareous cone, lighter lip and an inset mantle.
        axis=Vector(n).normalized()
        u=axis.orthogonal().normalized();v=axis.cross(u)
        center=Vector((x,y,z))-axis*r*.34
        seg=9
        p=[r*U(.84,1.16)*(u*cos(i*tau/seg)+v*sin(i*tau/seg)) for i in range(seg)]
        shift=u*U(-.38,.38)+v*U(-.38,.38)
        prev=None
        for j,(s,h) in enumerate([(1.,0),(.87,.63),(.62,1.19),(.398,1.28),(.27,.77)]):
            ring=shell.put([tuple(center+(axis+shift)*(r*h*U(.94,1.06))+pt*s) for pt in p])
            if prev is not None:
                shell.strip(prev,ring,[[choice([2,2,4,3]) for _ in p],[choice([0,1,0,2,4]) for _ in p],1,2][j-1])
            prev=ring
        shell.face(prev,3)
    def colony(o,n,tangent,count=20):
        u=Vector(tangent);v=Vector(n).cross(u)
        for i in range(count):
            r=U(.024,.082)
            w=R.gauss(0,.24);q=R.gauss(0,.092)
            p=Vector(o)+u*w+v*q
            limpet(*p,r,n)
    def frond(edge,axis,depth,direction,s):
        # Blade bends down the joint under its own weight, then twists on the sand.
        count=R.randint(6,12)
        tangent=Vector((axis.y,-axis.x,0))
        for j in range(count):
            width=U(.058,.136)*s
            above=U(.32,.99)*s;below=U(.17,1.18)*s
            drop=min(depth,U(.48,1.43)*s)
            if drop<depth:below=0
            trail=above+drop+below
            w=U(-.35,.35)*s
            phase=U(0,tau); amp=U(.015,.089)
            p0=Vector(edge)+tangent*w
            rows=1+int(20*trail)
            prev=None
            m=choice([0,1,2,3,4]); rim=choice([m,5,2])
            for i in range(rows+1):
                t=i/rows;d=t*trail
                down=min(drop,max(0,d-above))
                top=min(0,d-above);foot=max(0,d-above-drop)
                f=phase+d*9.;k=sin(f+.6*sin(1.75*f))
                b=.046+abs(w)*.14+.046*sin(1.65*f)*sin(1.65*f)
                ctr=p0+axis*(top+foot+b)+tangent*(amp*sin(f*.81)+direction*t*.13)
                ctr.z+=-down+.043+amp*.53*k
                if 0<down<drop:ctr.z+=.04
                n=axis if 0<down<drop else Vector((0,0,1))
                tangent2=(tangent*cos(k*1.01)+n*sin(k*1.01))
                wt=(sin(pi*t)**.41+.038)*width*(1.+.19*sin(f*1.62))
                pts=[tuple(ctr+tangent2*wt*a+n*wt*(.16 if a==0 else -.07+sin(f*2.4+a*1.1)*.086)) for a in (-1,0,1)]
                ring=tufts.put(pts)
                if prev:
                    for idx in (0,1):tufts.face((prev[idx],prev[idx+1],ring[idx+1],ring[idx]),[m,rim][idx])
                prev=ring
    for (x,y,h,poly,s),side in crops:
        if y>197 or y<21:continue
        if x>9 and x<14.6 and y>30.7 and y<40:continue
        u,v=project((x,y,h))
        if u<-110 or u>1775 or v>1150:continue
        a,b=max(zip(poly[-1:]+poly[:-1],poly),key=lambda pair: sum((p[0]*side*.56-.81*p[1]) for p in pair))
        axis=Vector((b[1]-a[1],a[0]-b[0],0))
        length=axis.length
        if length<.35:continue
        axis.normalize()
        p=(x+.493*(a[0]+b[0]),y+.493*(a[1]+b[1]),h)
        if R.random()<(.208 if y<90 else .133):
            frond(p,axis,h,side,min(1.57,s*.51))
        if y<105 and R.random()<.48:
            o=Vector(p)-axis*.19
            colony(o,(0,0,1),(-axis.y,axis.x,0),R.randint(7,24))
        # scree banks, pieces buried in sand
        if h<2.9 and y<138 and R.random()<.56:
            for _ in range(R.randint(4,17)):
                a=U(-.92,.92)
                px=p[0]+axis.x*.37+a*axis.y;py=p[1]+axis.y*.37-a*axis.x
                size=U(.034,.184)
                pebble(grit,px,py,.028,size)
    # Distinct shell colonies at the water line.
    for u,v in [(1499,789),(1567,917),(1439,876),(1460,878),(1310,703),(1386,624),(1287,679),(353,694),(388,686),(824,916),(249,865),(403,511),(860,697),(318,575),(153,404),(1094,641),(1073,653)]:
        p=ground(u,v,.058)
        colony(p,(0,0,1),(1,0,0),R.randint(21,39))
    for i in range(2350):
        y=U(24.,107.);f=R.random()
        if f<.38:x=west(y)+abs(R.gauss(.1,1.6))
        elif f<.72:x=east(y)-abs(R.gauss(.1,1.2))
        elif f<.85:x=R.gauss(2.4,1.21);y=R.gauss(42.,2.5)
        else:x=U(west(y),east(y))
        if 7<x<13.7 and 29<y<40: continue
        pebble(grit,x,y,.029,U(.029,.195)*(.36 if f>.84 else 1.))
    for u,v,r in [(883,707,.69),(920,835,.49),(887,626,.57),(817,641,.36),(850,618,.73),(901,705,.35),(928,654,.51),(378,594,.42),(469,496,.58),(421,462,.45),(397,747,.54),(1190,682,.53)]:
        x,y,z=ground(u,v)
        pebble(grit,x,y,0,r)
        for j in range(12):
            pebble(grit,x+R.gauss(.04,r),y+R.gauss(.1,r*.55),.022,U(.047,r*.4))
    # Survey key strands directly on the rock face. Use the local surface normal
    # rather than the camera direction for the lifted edges of the blade.
    bpy.context.view_layer.update()
    deps=bpy.context.evaluated_depsgraph_get()
    eye=Vector((0,0,EYE))
    def surface(u,v):
        ray=(ground(u,v)-eye).normalized()
        ok,pos,nrm,idx,ob,_=bpy.context.scene.ray_cast(deps,eye,ray)
        if ok and nrm.dot(ray)>0:nrm=-nrm
        return (pos,nrm,ob) if ok else (None,None,None)
    trails=[
        [(254,748),(264,759),(272,782),(285,807),(305,846),(337,860),(369,869)],
        [(470,783),(490,791),(512,808),(454,815),(425,829)],
        [(571,816),(603,836),(639,861),(695,868),(740,886),(760,923),(791,945)],
        [(349,665),(377,674),(390,693),(431,699),(471,689)],
        [(333,567),(293,577),(266,587)],[(369,500),(391,503),(409,509)],
        [(1253,648),(1268,655),(1265,674),(1249,696)],
        [(1477,558),(1463,577),(1452,618),(1420,631)],
        [(1599,481),(1578,510),(1558,537),(1531,559)],
        [(1510,156),(1466,164),(1450,197)],[(1054,281),(1041,305),(1030,321)],
        [(951,249),(922,261),(917,291)],[(772,315),(750,329),(745,344)]]
    for guide in trails:
        for blade in range(R.randint(4,9)):
            pts=[];phase=U(0,tau);offset=U(-11,11);mw=U(.035,.107)
            for j,((u,v),(a,b)) in enumerate(zip(guide,guide[1:])):
                count=max(5,int(math.hypot(a-u,b-v)/5))
                for k in range(count):
                    t=k/count
                    q=(t+j)/(len(guide)-1)
                    px=u+(a-u)*t+offset+sin(q*19.+phase)*3.8
                    py=v+(b-v)*t+offset*.47+cos(q*28.+phase)*3.
                    p,n,o=surface(px,py)
                    if o is None:continue
                    if pts and (p-pts[-1][0]).length>1.65:
                        if len(pts)>8: break
                        pts=[]
                    pts.append((p,n))
            if len(pts)<6:continue
            prev=None;m=choice([0,1,2,3,4])
            for j,(p,n) in enumerate(pts):
                t=j/(len(pts)-1)
                tangent=(pts[min(j+1,len(pts)-1)][0]-pts[max(0,j-1)][0]).normalized()
                lateral=tangent.cross(n).normalized()
                w=(sin(t*pi)**.48+.036)*mw*(1+.23*cos(t*23+phase))
                c=p+n*(.047+.033*cos(23*t+phase))
                edge=lateral*w+n*(.55*w*sin(t*22+phase))
                ring=tufts.put([tuple(c-edge),tuple(c+n*w*.19),tuple(c+edge)])
                if prev and (pts[j-1][0]-p).length<1.48:
                    for k in (0,1):tufts.face((prev[k],prev[k+1],ring[k+1],ring[k]),m if not k else choice([m,m,m,m,1]))
                prev=ring
    for u,v in [(1622,813),(1450,864),(1557,915),(1519,797),(1579,579),(1664,607),(1315,702),(1564,902),(1391,621),(823,918),(255,852),(237,857),(1249,692),(408,498),(290,589),(199,408),(174,394),(958,317),(996,390)]:
        for i in range(R.randint(19,51)):
            p,n,o=surface(u+R.gauss(.0,14.),v+R.gauss(0,5.8))
            if p is None:continue
            limpet(*p,U(.035,.087),n)
    a=tufts.obj(col,'01  /  Oarweed   •   stranded ribbons',palette,True)
    m=a.modifiers.new('Blade • thickness','SOLIDIFY');m.thickness=.009
    shell.obj(col,'02  /  Barnacle colonies',shells)
    grit.obj(col,'03  /  Shingle   •   fractured basalt',stones)

def pebble(batch,x,y,z,r):
    ax=U(.42,.76)*r;ay=U(.41,.81)*r;az=r*U(.31,.72)
    sides=R.randint(5,8);angle=U(0,tau)
    pts=[(ax*cos(angle+i*tau/sides)*U(.88,1.23),ay*sin(angle+i*tau/sides)*U(.84,1.19)) for i in range(sides)]
    prev=None;mi=choice([0,2,2,3,4,5,7])
    for size,h in ((1.,-az*.39),(.81,az*.83),(.57,az)):
        ring=batch.put([(x+a*size+ax*h*.5,y+b*size,z+h*U(.84,1.15)) for a,b in pts])
        if prev:batch.strip(prev,ring,mi)
        else:batch.face(ring[::-1],mi)
        prev=ring
    batch.face(prev,choice([mi,mi,3,6]))
