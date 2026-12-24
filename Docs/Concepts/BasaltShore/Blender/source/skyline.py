"""Fragment of the coastal road, suspended basalt and exposed services."""
import math
import random
import bpy
from mathutils import Vector
from common import at_y, group, material

X, Y, Z = Vector((1,0,0)), Vector((0,1,0)), Vector((0,0,1))
TAU = math.tau


class Part:
    """Batch the disconnected pieces of one editable assembly into one mesh."""
    def __init__(self, collection, name, frame=lambda v:v):
        self.col = collection
        self.name = name
        self.frame = frame
        self.verts, self.faces, self.materials, self.ids = [], [], [], []

    def face(self, inds, mat):
        if mat not in self.materials:
            self.materials.append(mat)
        self.faces.append(tuple(inds))
        self.ids.append(self.materials.index(mat))

    def sweep(self, rings, mat, sides=None, cap=None):
        n = len(rings[0])
        a = len(self.verts)
        self.face(range(a+n-1,a-1,-1), cap or mat)
        for i,ring in enumerate(rings):
            self.verts.extend(self.frame(Vector(v)) for v in ring)
            if i > 0:
                b = a+n
                for j in range(n):
                    k = (j+1)%n
                    self.face((a+j,a+k,b+k,b+j), sides[j] if sides else mat)
                a = b
        self.face(range(a,a+n), cap or mat)

    def box(self, c, dims, mat):
        x,y,z = c
        a,b,d = (t*.5 for t in dims)
        self.sweep([[(x-a,y-b,h),(x+a,y-b,h),(x+a,y+b,h),(x-a,y+b,h)]
                    for h in (z-d,z+d)],mat)

    def pipe(self, path, radius, mat, n=8):
        path = [Vector(v) for v in path]
        rings = []
        for i,v in enumerate(path):
            t = (path[min(len(path)-1,i+1)]-path[max(0,i-1)]).normalized()
            if i == 0:
                side = t.cross(Y if abs(t.y)<.96 else X).normalized()
            side = (side-side.dot(t)*t).normalized()
            up = t.cross(side)
            rings.append([v+radius*(side*math.cos(TAU*j/n)+up*math.sin(TAU*j/n)) for j in range(n)])
        self.sweep(rings,mat)

    def finish(self, bevel=0.):
        mesh = bpy.data.meshes.new(self.name)
        center = sum(self.verts, Vector())/len(self.verts)
        mesh.from_pydata([v-center for v in self.verts],[],self.faces)
        for m in self.materials:
            mesh.materials.append(m)
        mesh.polygons.foreach_set('material_index', self.ids)
        mesh.update()
        obj = bpy.data.objects.new(self.name,mesh)
        obj.location = center
        self.col.objects.link(obj)
        if bevel:
            b = obj.modifiers.new('Worn bevel','BEVEL')
            b.width, b.segments, b.limit_method = bevel, 2, 'ANGLE'
            b.harden_normals = True
        return obj


def viaduct(col, rng):
    concrete = material('Viaduct • sea concrete','#777474',.63,0,.045)
    repair = material('Viaduct • patchwork','#595752',.68,0,.04)
    core = material('Viaduct • spalled core','#9a8b7c',.72,0,.05)
    asphalt = material('Viaduct • tar','#292b2b',.72,0,.021)
    steel = material('Viaduct • galvanised','#978e83',.33,.73,.008)
    iron = material('Viaduct • girders','#454647',.47,.74,.018)
    rust = material('Viaduct • rebar','#624335',.65,.55,.027)
    white = material('Viaduct • traffic white','#ece0c7',.46,.1,.01)
    red = material('Viaduct • signal red','#b23919',.38,.34,.008)
    rubber = material('Viaduct • cable jacket','#161919',.56,0,.007)
    glass = material('Viaduct • lamp glass','#fff4ce',.21,.08)
    bs = glass.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Emission Color'].default_value=(1,.79,.48,1)
    bs.inputs['Emission Strength'].default_value=2.0

    origin = at_y(788,75,229)
    along = (at_y(1074,10,232)-origin).normalized()
    across = (Z.cross(along).normalized()-.212*Z)
    across = (across-along*along.dot(across)).normalized()
    normal = along.cross(across)
    def frame(p):
        return origin+along*p.x+across*p.y+normal*p.z
    length, width = 33., 10.
    body = Part(col,'Causeway  /  spalled cantilever and slab',frame)
    # The uneven break traverses both lanes. Slab, surfacing and longitudinal
    # beams each stop at a different point on the exposed shear.
    fracture = [-2.68,-2.26,-2.42,-2.3,-1.9,-.65,-.54,-.96,-.4,-.51,-.92,
                -1.60,-1.3,-1.05,-1.62,-1.9,-1.13,-1.3,-.6,-.8,.12]
    for i,(lo,hi) in enumerate(zip(fracture,fracture[1:])):
        y0,y1 = i/2,(i+1)/2
        body.sweep([[(lo+dx,y0,z),(length,y0,z),(length,y1,z),(hi+dx,y1,z)]
                    for z,dx in ((-.85,rng.uniform(-.22,.25)),(-.15,0))],concrete,[concrete,concrete,concrete,core])
        body.sweep([[(lo,y0,z),(length,y0,z),(length,y1,z),(hi,y1,z)]
                    for z in (-.15,.015)],asphalt)
    for y in (.19,width-.19):
        body.box((16.5,y,.055),(33,.38,.175),repair)
        body.box((16.5,y,.16),(33,.44,.063),concrete)
    for y in (.88,width-.88):
        body.box((16.9,y,.021),(32.1,.12,.01),white)
    for i in range(6):
        body.box((2.8+i*5.4,5,.021),(2.85,.135,.01),white)
    body.finish(.012)

    rib = Part(col,'Causeway  /  box girders and expansion joints',frame)
    for i in range(6):
        y = .45+i*1.82
        x0 = (-2.42,-1.02,-.49,-1.19,-.7,.86)[i]
        l = length-x0
        mid = x0+l*.5
        rib.box((mid,y,-1.45),(l,.18,1.23),iron)
        for z in (-.92,-2.08):
            rib.box((mid,y,z),(l,.78,.15),iron)
        for j in range(12):
            x = 1.3+j*2.8
            rib.box((x,y,-1.47),(.08,.68,1.08),iron)
        if i in (0,5):
            for j in range(9):
                x = j*3.52+.72
                # chipped cladding on the outer web
                if j == 1 and not i:
                    continue
                rib.box((x+1.74,y+(.30 if i else -.30),-1.225),
                        (3.47,.32,1.50),repair if j in (0,5,8) else concrete)
        if i in (1,3):
            rib.box((mid,y+.77,-1.87),(l,2.93,.46),iron)
    for x in (2.,10.,18.,26.,32.5):
        rib.box((x,5,-1.47),(.21,8.7,1.02),iron)
        rib.box((x,5,-2.02),(.44,8.7,.14),iron)
    for x in (4.21,7.77,14.81,21.85,25.37,28.89):
        # Inspection plate and concrete expansion joint cover
        rib.box((x,-.036,-.997),(.156,.065,1.14),repair)
        for z in (-.52,-1.28):
            rib.pipe([(x,-.046,z),(x,-.112,z)],.052,steel,6)
    for x in (4.37,12.59,17.53,24.37,30.43):
        rib.box((x,-.085,-1.69),(.375,.23,.164),iron)
        rib.box((x,-.215,-1.67),(.251,.047,.091),core)
    rib.finish(.022)

    rail = Part(col,'Causeway  /  enamel guardrails, flashers and lamps',frame)
    for y in (.12,width-.12):
        # Low crash channel on both sides, tall posts only on sea side
        rail.box((1.02,y,.731),(.44,.34,1.06),iron)
        rail.box((1.03,y-.18,.89),(.26,.12,.58),red)
        for j in range(17):
            x = 1.0+1.97*j
            rail.box((x,y,.69),(.135,.13,1.05),rust if j%2 else steel)
            rail.box((x,y,.24),(.30,.29,.124),iron)
            rail.box((x,y,1.12),(.21,.22,.19),red if j%2 else white)
        for j in range(16):
            x = 1.985+1.97*j
            rail.box((x,y,.86),(1.965,.104,.32),red if j%2==0 else steel)
            rail.box((x,y,1.115),(1.965,.132,.106),steel)
            rail.box((x-.55,y-.061,.86),(.34,.019,.126),white if j%2==0 else red)
    for x,h in ((1.72,5.12),(11.28,4.64),(23.23,5.17),(32.1,4.6)):
        y=.3
        rail.box((x,y,.39),(.46,.45,.38),iron)
        rail.pipe([(x,y,.19),(x,y,1.28)],.16,steel,10)
        # Counter the tilt of the deck at the lamp base.
        p = Vector((x,y,1.1))
        a = p + Vector((.20,-.205,.99))*(h-1.1)
        b = a + Vector((.45,0,.46))
        c = b + Vector((1.21,0,.06))
        rail.pipe([p,a,a+Vector((.09,0,.24)),b,c],.089,iron,10)
        rail.box(c+Vector((.1,0,.05)),(.67,.34,.21),steel)
        rail.box(c+Vector((.11,0,-.092)),(.48,.29,.1),glass)
    rail.finish(.009)

    # Broken cover plates and aggregates along the shear and on the near fascia
    scar = Part(col,'Causeway  /  scar and exposed reinforcement',frame)
    for i in range(40):
        if i<23:
            x = fracture[i%20]
            y = i%20*.5+.38
            z = rng.uniform(-1.83,-.42)
        else:
            x,y,z=rng.uniform(4.55,7.87),.19,rng.uniform(-1.8,-.65)
        r=rng.uniform(.18,.68)
        phase=rng.random()
        outline = [Vector((math.cos(TAU*k/5+phase),math.sin(TAU*k/5+phase),0))*r*rng.uniform(.85,1.21) for k in range(5)]
        scar.sweep([[Vector((x,y,z+dz*r))+v*s+Z*rng.uniform(-.13,.13) for v in outline]
                    for dz,s in ((-1,.63),(0,1),(.9,.82))],rng.choice((core,concrete,repair)))
    for i in range(26):
        y = i*.375+.25
        x = fracture[int(y*2)]+.21
        z = rng.uniform(-1.1,-.4)
        stop = x-rng.uniform(.28,.94)
        scar.pipe([(x+.9,y,z),(x,y,z),(stop,y,z-rng.uniform(0,.4)),
                   (stop-.16,y+.1,z-rng.uniform(.6,1.9))],.035,rust,6)
    for j in range(7):
        x = rng.uniform(4.4,7.7)
        scar.pipe([(x,.39,-.91),(x,-.21,-1.32),(x-.12,-.24,-rng.uniform(1.58,3.99))],.04,rust,6)
    # A wedge still hangs from the near side by three bent rods.
    scar.sweep([[(x+s,y,z+k) for x,y,k in ((5.,-.45,0),(6.4,-.65,.36),
                 (6.47,.25,.15),(5.1,.32,-.12))]
                for s,z in ((-.43,-3.54),(.26,-2.7),(.18,-1.33))],repair,[repair,core,repair,core])
    for x in (5.22,5.62,6.1):
        scar.pipe([(x,.28,-1.28),(x,-.39,-1.64),(x-.31,-.54,-2.83),
                   (x-.36,-.66,-4.11),(x-.51,-.62,-4.51)],.068,rust,7)
    for a,b,z,t in ((-1.25,-.44,-2.11,-.77),(-.45,.31,-2.29,-.68),
                    (.21,.92,-2.35,-.44),(6.55,7.74,-1.27,-.33),
                    (4.12,5.21,-2.19,-.98)):
        scar.sweep([[(a+dx,-.14,h+.21),(b+dx,-.12,h-.06),
                     (b+dx,.68,h),(a+dx,.48,h)] for dx,h in ((-.58,z),(.06,t))],
                   repair,[repair,core,repair,iron])
    scar.finish(.014)

    # Loose polymer conduit hangs below the beams.
    wires = Part(col,'Causeway  /  hanging electrical conduits',frame)
    for x0,x1,y,drop in ((18.32,20.03,1.2,6.27),(20.,22.86,2.3,8.21),
                       (18.85,21.08,1.1,4.43),(1.56,2.93,6.82,3.77),
                       (2.31,4.07,4.19,1.29),(22.11,23.26,4.72,1.34)):
        path=[]
        for i in range(37):
            a=math.pi*i/36
            path.append(((x0+x1)*.5-(x1-x0)*.5*math.cos(a)-.204*drop*math.sin(a),
                         y+.33*math.sin(a),-1.55-drop*math.sin(a)))
        wires.pipe(path,.088,rubber,9)
        for x in (x0,x1):
            wires.box((x,y,-1.46),(.21,.21,1.65),iron)
    for x,y,l in ((1.24,8.5,1.63),(3.87,4.1,1.54),(-.61,5.52,2.43),
                  (6.06,.39,1.89),(23.42,.9,2.16),(22.34,2.5,1.36)):
        wires.pipe([(x,y,-1.48),(x,y,-2.35),(x-.24,y-.1,-2.18-l*.66),
                    (x-.15,y-.31,-2.18-l)],.066,rubber)
    wires.finish()


def fragments(col, rng):
    shades = [material('Suspended basalt • '+s,c,r,.095,.074)
              for s,c,r in [('iron','#282727',.41),('carbon','#1b1c1d',.39),('deep','#242426',.47),
                            ('vein','#353433',.36),('cleavage','#45413d',.37)]]
    def cluster(name, distance, shapes):
        # Each axis is surveyed at its own depth, with a second layer of
        # joints in the round. Profile width is specified at mid-height.
        mass = Part(col, name)
        scale=distance/1930
        def prism(a,b,r, taper, fine=False):
            t = (b-a).normalized()
            x = Y.cross(t).normalized()
            y = t.cross(x)
            n = rng.choice((5,6,6,7))
            off = rng.uniform(0,TAU)
            sides = []
            for i in range(n):
                angle = off + TAU*(i+rng.uniform(-.105,.105))/n
                sides.append((x*math.cos(angle)+y*math.sin(angle))*rng.uniform(.83,1.1)*r)
            rings = []
            f = rng.uniform(.21,.68)
            bevel = min(.05,r/(b-a).length*.26)
            for h,rad in ((0,taper*.71),(bevel,taper),(f,1.),(1-bevel,1.05),(1,.88)):
                center=a.lerp(b,h)+x*r*rng.uniform(-.081,.081)
                rings.append([center+v*rad*rng.uniform(.969,1.035)+t*r*rng.uniform(-.12,.12) for v in sides])
            base=rng.choice(shades[:3])
            mats=[rng.choice([base]*6+shades[:4]) for _ in range(n)]
            mass.sweep(rings,base,mats,rng.choice(shades[2:]))
            if fine:
                return
            # Parallel splinters and broken bevels along the grain
            for _ in range(4):
                i = rng.randrange(n)
                dx = sides[i].lerp(sides[(i+1)%n],rng.uniform(.03,.97))
                s = rng.uniform(.02,.66)
                e = min(.985,s+rng.uniform(.18,.77))
                def edge(k):
                    return a.lerp(b,k)+dx*(.91+(.92-taper)*min(0.,k/f-1.)+.075*k)
                prism(edge(s),edge(e),rng.uniform(.09,.24)*r,.65,True)
        for u,v,w,h,d,offset in shapes:
            z = distance+scale*offset
            a = at_y(u,v,z)
            b = at_y(w,h,z+scale*rng.uniform(-5.,8.))
            r = scale*d*.5
            prism(a,b,r,rng.uniform(.44,.85))
            prism(a.lerp(b,.05)+r*Y*1.22,b.lerp(a,.05)+r*Y*1.45,r*.94,.83,True)
        mass.finish(scale*.13)
    cluster('Shards  /  west monolith',356,[
        (503,161,546,24,10,6),(508,168,554,22,14,0),(516,164,562,23,19,14),
        (517,151,571,15,17,-3),(510,176,563,22,12,-7),(525,148,582,13,16,4),
        (530,141,587,11,16,0),(540,117,595,10,14,-10),(555,104,603,7,16,1),
        (571,61,613,10,14,8),(577,54,616,12,10,0)])
    cluster('Shards  /  road pier',237,[
        (808,189,858,93,13,4),(810,197,873,87,19,2),(820,179,880,86,16,-1),
        (834,163,894,83,19,5),(849,166,886,85,17,7),(853,153,901,81,17,1),
        (868,143,913,83,13,-1),(893,111,916,78,13,6)])
    cluster('Shards  /  high buttress',222,[
        (986,122,1035,-9,14,3),(991,130,1046,-11,19,0),(992,144,1053,-15,19,8),
        (994,167,1065,-10,16,11),(1008,150,1074,-16,20,4),(1024,115,1078,-9,17,-10),
        (1029,143,1095,-12,25,6),(1041,133,1103,-11,23,4),(1043,119,1116,-6,19,-4),
        (1052,128,1125,-20,17,6),(1070,121,1129,-10,20,12),(1090,102,1137,-8,16,5),
        (1113,48,1147,-14,19,0),(1089,69,1125,-9,13,-6),(997,102,1049,-7,14,-16)])
    cluster('Shards  /  eastern finger',399,[
        (654,171,679,100,11,5),(654,181,689,98,15,-2),(661,175,696,92,14,2),
        (667,163,703,89,11,-3),(677,154,705,102,9,8)])
    cluster('Shards  /  far crest',533,[
        (356,135,367,95,8,4),(362,145,374,94,13,7),(372,138,382,90,11,0),
        (377,129,389,94,7,-2),(476,145,485,113,8,1),(480,142,491,111,7,4),
        (620,182,634,151,7,0),(624,180,637,150,7,4),
        (698,198,710,171,13,7),(706,192,718,172,9,2),(716,199,730,180,12,6),
        (924,193,937,158,10,-1),(928,195,946,154,9,5),(937,187,950,161,8,1)])


def build():
    rng = random.Random(7941)
    viaduct(group('Skyline   •   Broken causeway'),rng)
    fragments(group('Skyline   •   Floating basalt'),rng)
