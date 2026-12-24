"""Fishing stores left on the first terrace.  Dimensions in metres."""
from math import pi, sin, cos, ceil, tau, radians
from random import Random

import bpy
from mathutils import Vector

from common import ground, group, material

Z = Vector((0, 0, 1))
YELLOW_XY = (1427, 757)
YELLOW_YAW = -57.5
YELLOW_DIMS = (1.024, .845, .562)


class Part:
    """Small batches of joined components keep the mesh editable per prop."""

    def __init__(self):
        self.v, self.f, self.mi, self.smooth = [], [], [], []

    def face(self, f, m, smooth=False):
        self.f.append(f)
        self.mi.append(m)
        self.smooth.append(smooth)

    def box(self, x, y, z, a, b, c, m=0):
        i = len(self.v)
        self.v.extend((x+a*s/2, y+b*t/2, z+c*u/2) for u in (-1, 1)
                      for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1)))
        self.face((i+3, i+2, i+1, i), m)
        self.face((i+4, i+5, i+6, i+7), m)
        self.bridge(i, i+4, 4, m, False)

    def bridge(self, i, j, n, m, smooth=True):
        for k in range(n):
            kk = (k+1) % n
            self.face((i+k, i+kk, j+kk, j+k), m if type(m) is int else m[k], smooth)

    def lathe(self, axis, rings, n):
        # Ring triples are axial station, radius, and material to the next ring.
        axis = Vector(axis).normalized()
        x = axis.orthogonal().normalized()
        y = axis.cross(x)
        ray = [x*cos(i*tau/n)+y*sin(i*tau/n) for i in range(n)]
        start = len(self.v)
        for t, r, m in rings:
            self.v.extend(axis*t+v*r for v in ray)
        for k, (_, _, m) in enumerate(rings):
            self.bridge(start+k*n, start+(k+1) % len(rings)*n, n, m)

    def cord(self, path, rad, mat=0, twisted=False):
        # Parallel-transport frames and a three-lobed cross-section make
        # the lay continue around kinks and hanging loops without flipping.
        n = 15 if twisted else 6
        path = [Vector(p) for p in path]
        first = len(self.v)
        phase = 0
        if twisted:
            colors = [mat+(2 if i % 5 == 4 else (1 if i < 5 else 0)) for i in range(n)]
            profile = [(0.80, 1.00, 1.08, 1.00, .80)[i % 5] for i in range(n)]
        else:
            colors = mat
            profile = [1]*n
        for k, pt in enumerate(path):
            t = (path[min(k+1, len(path)-1)]-path[max(0, k-1)]).normalized()
            if k == 0:
                a = t.orthogonal().normalized()
            else:
                a = (a-t*a.dot(t)).normalized()
                if twisted:
                    phase += (pt-path[k-1]).length * tau / (rad*8.4)
            b = t.cross(a)
            for i in range(n):
                theta = phase+tau*i/n
                self.v.append(pt+(a*cos(theta)+b*sin(theta))*rad*profile[i])
            if k:
                self.bridge(first+(k-1)*n, first+k*n, n, colors)
        self.face(tuple(reversed(range(first, first+n))), mat)
        self.face(tuple(range(len(self.v)-n, len(self.v))), mat)

    def send(self, name, mats, origin, yaw=0., bevel=0.):
        data = bpy.data.meshes.new(name)
        data.from_pydata(self.v, [], self.f)
        for mat in mats:
            data.materials.append(mat)
        data.polygons.foreach_set('material_index', self.mi)
        data.polygons.foreach_set('use_smooth', self.smooth)
        data.update()
        ob = bpy.data.objects.new(name, data)
        collection.objects.link(ob)
        ob.location = origin
        ob.rotation_euler.z = yaw
        if bevel:
            mod = ob.modifiers.new('Rolled injection edges', 'BEVEL')
            mod.width = bevel
            mod.segments = 2
            mod.harden_normals = True
        return ob


def crate(name, origin, yaw, w, d, h, palette, cover):
    # Alternating bars on two planes create real perforations and grip slots.
    g = Part()
    g.box(0, 0, .033, w-.024, d-.024, .053, 1)
    for face in range(4):
        s = -1 if face < 2 else 1
        swap = face % 2
        W, D = (d, w) if swap else (w, d)

        def bar(x, z, length, height, thick=.035, m=0, offset=0):
            y = s*(D/2 - .02 + offset)
            if swap:
                g.box(y, x, z, thick, length, height, m)
            else:
                g.box(x, y, z, length, thick, height, m)

        bar(0, .037, W, .069, .061)
        bar(0, h-.079, W+.025, .033, .081)
        bar(0, h-.043, W, .061, .035, 1)
        bar(0, h-.012, W+.026, .024, .085)
        for x in (-W/2+.032, W/2-.032):
            bar(x, h/2, .061, h, .057)
        for x in (-W*.217, W*.217):
            bar(x, h*.5, .045, h-.045, .076)
        for x in (-W*.338, W*.338):
            bar(x, h*.5, .035, h-.05, .057, 0, -.005)
        grip = .325*W
        bar(0, h-.184, grip+.06, .030, .051)
        for side in (-1, 1):
            bar(side*(W+grip)/4, h-.14, (W-grip)/2-.016, .092, .033, 1, -.015)
        rows = max(4, round((h-.25)/.052))
        for j in range(1, rows+1):
            bar(0, .055+j*(h-.225)/rows, W-.065, .017, .022, 1, -.021)
        count = round(W/.05)
        for j in range(1, count):
            bar((j/count-.5)*W, (h-.111)/2, .017, h-.216, .025, 1, -.010)
        for i in (-.37, -.16, 0, .16, .37):
            bar(W*i, h-.048, .019, .059, .062, 0, .002)
        if cover:
            bar(0, h+.008, W-.14, .025, .043, 0, -.069)

    if cover:
        g.box(0, 0, h-.019, w-.054, d-.054, .036, 1)
        for j in (-1, 1):
            g.box(0, j*d*.155, h+.002, w-.115, .024, .018)
        g.box(.018, 0, h+.006, .028, d-.12, .021)
        g.box(0, 0, h+.020, .232, .086, .019, 1)
    g.send('Fish box  /  '+name, palette, origin, radians(yaw), .006)


def floatball(name, pos, axis, r, paints):
    g = Part()
    # Closed perforated double shell, recessed belt, dark inner sleeve.
    rings = [(-.968, .134, 2), (-.986, .144, 2), (-.990, .155, 1),
             (-.990, .190, 1), (-.980, .208, 0)]
    for k in range(1, 17):
        theta = .212+(pi/2-.212-.043)*k/16
        rings.append((-cos(theta), sin(theta), 0))
    rings.extend([(-.038, 1.001, 0), (-.023, 1.006, 1), (-.018, .990, 1)])
    upper = [(-t, d, m) for t, d, m in reversed(rings)]
    rings.extend((t, d, upper[min(i+1, len(upper)-1)][2]) for i, (t, d, _) in enumerate(upper))
    rings.extend([(.94, .129, 2), (.84, .126, 2), (-.84, .126, 2)])
    g.lathe(axis, rings, 60)
    axis = Vector(axis).normalized()
    ex = axis.orthogonal().normalized()
    ey = axis.cross(ex)
    for i in range(6):
        a = i*tau/6+.28
        p = ex*cos(a)+ey*sin(a)
        g.lathe(p, [(.978, .067, 1), (1.009, .074, 2), (1.035, .057, 3),
                    (1.036, .031, 2), (1.014, .025, 2), (1.014, .001, 2)], 12)
    g.v = [p*r for p in g.v]
    g.send('Mooring float  /  '+name, paints, pos)


def smooth(points, gap=.02):
    out = []
    for j in range(len(points)-1):
        a, b, c, d = [points[min(len(points)-1, max(0, j+i))] for i in (-1, 0, 1, 2)]
        n = max(2, ceil((c-b).length/gap))
        for k in range(n):
            t = k/n
            out.append((b*2+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3)*.5)
    return out+[points[-1]]


def hawser(palette):
    origin = ground(1308, 807)
    ex = Vector((origin.y, -origin.x, 0)).normalized()
    ey = Z.cross(ex)
    g = Part()
    path = []
    # Start on the inside, turn outwards, then fold back over the first tier.
    for i in range(1081):
        f = i/1080
        t = pi*.5 + (1-f)*tau*4.42
        rad = .478 + min(f*2, 1)*.422 + max(f*2-1, 0)*(-.305)
        rad += .019*cos(t*3)+.012*sin(5*t+f*5)
        h = .052+.109*max(0, min(1, (f-.465)/.064))
        path.append((ex*cos(t)+ey*sin(t))*rad + Z*h)
    trail = [(1335,787,.18), (1351,782,.13), (1374,776,.09),
             (1395,769,.063), (1394,764,.064), (1376,761,.063),
             (1350,760,.063), (1342,756,.063), (1354,754,.063),
             (1374,756,.064), (1379,760,.178), (1376,764,.109),
             (1357,766,.065), (1327,763,.063), (1314,756,.063),
             (1320,750,.063), (1342,745,.063), (1366,742,.063), (1385,744,.064)]
    tail = smooth([path[-2], path[-1]]+[ground(u, v, z)-origin for u, v, z in trail])
    g.cord(path[:-2]+tail, .051, 0, True)
    g.send('Hawser  /  laid coil', palette, origin)


def nets(palette, hemp):
    rand = Random(941)
    left = ground(1450, 675, 1.5)
    turn = ground(1470, 684, 1.5)
    right = ground(1520, 698, 1.5)
    normal = Vector((-.942, -.336, 0))
    body = Part()
    hanks = Part()
    twine = Part()
    lines = Part()
    crate_ctr = ground(*YELLOW_XY)
    angle = radians(YELLOW_YAW)
    depth = Vector((-sin(angle), cos(angle), 0))
    side = Vector((cos(angle), sin(angle), 0))

    def drape(u, t, layer=0.):
        # t increases from the shelf, around the lip, to the sand below it.
        h = .014*sin(u*33+t*4)+.01*cos(t*6-12*u)
        fold = .042*cos(18*u+sin(t*5+u*7))+.027*sin(61*u+t*4)
        if t < .84:
            distance = t-.84
            z = 1.545+h+fold*.57+layer
        elif t < 1.11:
            a = pi*.5*(t-.84)/.27
            distance = (.186+fold+layer)*sin(a)
            z = 1.381+(.164+h+fold*.57+layer)*cos(a)
        elif t < 2.32:
            distance = .185+fold+layer+.039*sin(13*u+3*t)+.094*(t-1.11)
            z = 2.491-t
        elif t < 2.55:
            a = pi*.5*(t-2.32)/.23
            distance = .425-(.146-fold-layer)*cos(a)
            z = .171-(.135-layer)*sin(a)
        else:
            distance = .425+(t-2.55)*(.8+.31*cos(u*20))
            z = .036+layer+.011*sin(t*12+u*23)
        if t > 1.4:
            u += max(0, .4-u)*min(1, (t-1.4)/1.25)*.47
        p = left.lerp(turn, u/.378) if u < .378 else turn.lerp(right, (u-.378)/.622)
        pt = p+normal*distance+Z*(z-1.5)
        # Compress the hanging mesh behind the basket and release the free end.
        offset = pt-crate_ctr
        delta = max(0., YELLOW_DIMS[1]/2+.078-offset.dot(depth))
        lateral = max(0., abs(offset.dot(side))-YELLOW_DIMS[0]/2-.1)
        fade = max(0., min(1., (1.15-z)/.43))*max(0., 1.-lateral/.30)
        return pt+depth*(delta*fade)-left

    # Dense folds of the bundled cod end, edged with an open diamond mesh.
    cols, rows = 54, 60
    for j in range(rows+1):
        v = j/rows
        for i in range(cols+1):
            u = .07+.91*i/cols
            t = .12+(1.80+.255*sin(15*u)+.12*cos(37*u)+.241*u)*v
            body.v.append(drape(u, t, -.010))
            if i and j:
                k = j*(cols+1)+i
                body.face((k-cols-2, k-cols-1, k, k-1), i % 3, True)
    # Orient woven face out and duplicate the hem so it has thickness.
    body.f = [tuple(reversed(f)) for f in body.f]
    ob = body.send('Seine  /  folded cod end', palette, left)
    m = ob.modifiers.new('Canvas selvage', 'SOLIDIFY')
    m.thickness = .019
    for k in range(32):
        u = .07+.90*k/31
        stop = 1.80+.64*rand.random()+.155*cos(23*u)
        path = []
        for i in range(50):
            t = .03+stop*i/49
            w = u+.015*sin(6*t+u*17)
            path.append(drape(w, t, .018))
        hanks.cord(path, .014+.011*rand.random(), k % 3)
    for k in range(22):
        a = rand.uniform(.12, .89)
        w = rand.uniform(.045, .14)
        b = rand.uniform(1.32, 2.40)
        path = []
        for i in range(61):
            s = pi*i/60
            u = min(.993, max(.045, a+w*cos(s)-.10*sin(s)*cos(a*35)))
            t = .52+(b-.52)*sin(s)+.09*s
            path.append(drape(u, t, .035+.014*cos(k*1.4+s*4)))
        hanks.cord(path, .012+rand.uniform(.001, .011), k % 3)
    hanks.send('Seine  /  headline loops', palette, left)

    for direction in (-1, 1):
        for ribbon in range(-18, 17):
            line = []
            for i in range(104):
                t = .12+.028*i
                u = .046+ribbon*.085+.435*t*direction
                if .068 <= u <= .977 and t < 2.31+.42*u+.34*sin(u*7-2.1):
                    lift = .019+.005*direction*cos(t*32)
                    line.append(drape(u, t, lift))
                elif len(line) > 1:
                    twine.cord(line, .009, ribbon % 3)
                    line = []
            if len(line) > 1:
                twine.cord(line, .009, ribbon % 3)
    for k in range(8):
        path = []
        for i in range(55):
            a = pi*i/54
            u = .65+.042*k+.099*cos(a)+.017*sin(k*5+a*6)
            t = 1.83+(.73+.42*rand.uniform(.2, .4)+.18*sin(k*2))*sin(a)
            path.append(drape(u, t, .016+.009*sin(k)))
        twine.cord(path, .013, k % 3)
    # Loose bights trail across the wet ledge at the foot of the net.
    for index in range(7):
        end = .81+index*.061
        pts = []
        for i in range(53):
            a = pi*i/52
            u = end-.106*cos(a)+.014*cos(a*9+index)
            t = 2.38+.60*sin(a)+.072*sin(a*4+index)
            pts.append(drape(u, t, .036+.015*cos(7*a+index)))
        twine.cord(pts, .015, (index+1) % 3)
    twine.send('Seine  /  diamond net', palette, left)
    for idx, u in enumerate((.004, .094, .362)):
        path = []
        for i in range(105):
            t = .03+i*.0215
            w = u+.020*sin(t*5+1.3*idx)+.044*cos(t*1.93+idx*4)
            path.append(drape(w, t, .066))
        lines.cord(path, .047, 0, True)
    path = [drape(.56+.52*i/72, 2.70+.12*cos(i/12), .05) for i in range(73)]
    lines.cord(path, .026, 0, True)
    lines.send('Hawser  /  net ties', hemp, left)


def build():
    global collection
    collection = group('Fishing gear   •   Foreground')
    def paint(name, color, rough=.4, bump=.00065, met=0):
        return material('Gear · '+name, color, rough, met, bump)
    mustard = [paint('Ochre ABS', 'ffc43a'), paint('Ochre recess', 'bd750b')]
    steel = [paint('Pearl ABS', 'a49f97'), paint('Pearl recess', '6e6e6c')]
    slate = [paint('Smoke ABS', '6985a4'), paint('Smoke recess', '374b62')]
    paints = [paint('Signal vermilion', 'ff5213', .193, .0004),
              paint('Mould seam', 'b73715', .336),
              paint('Rubber socket', '2d251f', .397),
              paint('Lock pin', '816350', .293, .00037, .78)]
    for n in paints[0].node_tree.nodes:
        if n.type == 'VALTORGB':
            for e, f in zip(n.color_ramp.elements, (.83, 1.08)):
                e.color = tuple(c*f for c in paints[0].diffuse_color[:3])+(1.,)
    hemp = [paint('Wet hemp', 'c19366', .53, .0028),
            paint('Hemp highlight', 'd7b484', .54, .0021),
            paint('Lay groove', '755437', .59, .0026)]
    greens = [paint('Pine cord', '254c41', .403, .0017),
              paint('Pine cord worn', '426558', .455, .0022),
              paint('Pine shade', '17332c', .428, .0016)]

    crate('Sunflower', ground(*YELLOW_XY)+Z*.026, YELLOW_YAW, *YELLOW_DIMS, mustard, True)
    at = ground(1393, 735)
    crate('Oyster • base', at, -52, 1.244, 1.015, .403, steel, False)
    crate('Oyster • top', at+Z*.404, -53.5, 1.244, 1.015, .403, steel, True)
    crate('Slate', ground(1418, 694), -53, .878, .758, .667, slate, False)

    floatball('Tide line', ground(1375, 826, .425), (.625, -.055, .775), .389, paints)
    floatball('Port', ground(1495, 666, 1.932), (.025, .25, .97), .336, paints)
    floatball('Starboard', ground(1539, 677, 1.879), (.459, -.085, .849), .368, paints)
    hawser(hemp)
    nets(greens, hemp)
