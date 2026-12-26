"""Сборка сеток из простых тел с фаской. z вверх. Каждый материал — свой слот."""
import math, bpy, numpy as np
from mathutils import Matrix, Vector
from mathutils.geometry import tessellate_polygon
from atlas import CELL

class Solid:
    def __init__(self): self.v, self.f, self.uv, self.m, self.mats, self.at = [], [], [], [], [], Matrix.Identity(4)
    def mat(self, n):
        if n not in self.mats: self.mats.append(n)
        return self.mats.index(n)
    def face(self, pts, mat, uv=None, scale=1.0):
        pts = [self.at @ Vector(p) for p in pts]; b = len(self.v); self.v += pts; self.f.append(list(range(b, b + len(pts)))); self.m.append(self.mat(mat))
        if uv is None:
            n = (pts[1] - pts[0]).cross(pts[2] - pts[0]); a = max(range(3), key=lambda i: abs(n[i])); i, j = [(1, 2), (0, 2), (0, 1)][a]; uv = [(p[i] * scale, p[j] * scale) for p in pts]
        self.uv += uv
    @staticmethod
    def cell(name, pts, x0, y0, w, h, turn=0):
        cx, cy, cw, ch = CELL[name]; out = []
        for p in pts:
            u, v = (p[0] - x0) / w, (p[1] - y0) / h
            for _ in range(turn // 90): u, v = v, 1 - u
            out.append((cx + u * cw, 1 - (cy + (1 - v) * ch)))
        return out
    def swatch(self, name, n): cx, cy, cw, ch = CELL[name]; return [(cx + cw / 2, 1 - cy - ch / 2)] * n
    def box(self, x, y, z, w, d, h, mat, b=None, top=None, side=None, turn=0, bottom=False):
        """x, y — середина, z — низ, b — фаска сверху, top — клетка листа."""
        b = min(w, d, h) * .18 if b is None else b; X, Y = w / 2, d / 2
        r = lambda X, Y, z: [(x - X, y - Y, z), (x + X, y - Y, z), (x + X, y + Y, z), (x - X, y + Y, z)]
        lo, mi, hi = r(X, Y, z), r(X, Y, z + h - b), r(X - b, Y - b, z + h); sw = lambda: self.swatch(side, 4) if side else None
        for i in range(4):
            j = (i + 1) % 4; self.face([lo[i], lo[j], mi[j], mi[i]], mat, sw())
            if b > 0: self.face([mi[i], mi[j], hi[j], hi[i]], mat, sw())
        self.face(hi, mat, self.cell(top, hi, x - X, y - Y, w, d, turn) if top else sw())
        if bottom: self.face(lo[::-1], mat, sw())
    def lathe(self, x, y, prof, mat, n=20, top=None, side=None, cap=True, turn=0, base=False):
        """prof — пары (радиус, высота) снизу вверх."""
        ring = [[(x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n), z) for i in range(n)] for r, z in prof]
        for k in range(len(prof) - 1):
            for i in range(n):
                j = (i + 1) % n; q = [ring[k][i], ring[k][j], ring[k + 1][j], ring[k + 1][i]]
                L = 2 * math.pi * prof[k][0]; self.face(q, mat, self.swatch(side, 4) if side else [(i / n * L, prof[k][1]), ((i + 1) / n * L, prof[k][1]), ((i + 1) / n * L, prof[k + 1][1]), (i / n * L, prof[k + 1][1])])
        if cap: R = prof[-1][0]; self.face(ring[-1], mat, self.cell(top, ring[-1], x - R, y - R, 2 * R, 2 * R, turn) if top else (self.swatch(side, n) if side else None))
        if base: self.face(ring[0][::-1], mat, self.swatch(side, n) if side else None)
    def slab(self, outline, holes, z0, z1, top, edge, w=0, h=0, bottom=None):
        """Плита по контуру с дырками. Верх развёрнут по w × h от середины."""
        loops = [[Vector((*p, 0)) for p in outline]] + [[Vector((*p, 0)) for p in l] for l in holes]; flat = [p for l in loops for p in l]
        for t in tessellate_polygon(loops):
            p = [flat[i] for i in t]
            if (p[1] - p[0]).cross(p[2] - p[0]).z < 0: p = p[::-1]
            uv = [(q.x / w + .5, q.y / h + .5) for q in p] if w else None
            self.face([(q.x, q.y, z1) for q in p], top, uv); self.face([(q.x, q.y, z0) for q in p[::-1]], bottom or edge)
        for k, l in enumerate(loops):
            area = sum(l[i].x * l[(i + 1) % len(l)].y - l[(i + 1) % len(l)].x * l[i].y for i in range(len(l))); q = l if (area > 0) == (k == 0) else l[::-1]
            for i in range(len(q)): a, b = q[i], q[(i + 1) % len(q)]; self.face([(a.x, a.y, z0), (b.x, b.y, z0), (b.x, b.y, z1), (a.x, a.y, z1)], edge)
    def tube(self, pts, r, mat, n=8, smooth=8):
        """Кабель: гладкая кривая через точки."""
        P = [Vector(p) for p in pts]; P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]; path = []
        for i in range(1, len(P) - 2):
            for k in range(smooth):
                t = k / smooth; a, b, c, d = P[i - 1:i + 3]; path.append(.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
        path.append(P[-2]); up = Vector((.13, .2, 1)).normalized(); rings, dist = [], 0
        for i, p in enumerate(path):
            t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized(); s = t.cross(up)
            s = s.normalized() if s.length > 1e-4 else Vector((1, 0, 0)); up = s.cross(t).normalized()
            if i: dist += (p - path[i - 1]).length
            rings.append(([p + (s * math.cos(2 * math.pi * k / n) + up * math.sin(2 * math.pi * k / n)) * r for k in range(n)], dist))
        for (a, da), (b, db) in zip(rings, rings[1:]):
            for k in range(n): j = (k + 1) % n; self.face([a[j], a[k], b[k], b[j]], mat, [((k + 1) / n * r * 6, da), (k / n * r * 6, da), (k / n * r * 6, db), ((k + 1) / n * r * 6, db)])
    def build(self, name, angle=40, weld=True):
        me = bpy.data.meshes.new(name); me.from_pydata([tuple(p) for p in self.v], [], self.f)
        for n in self.mats: me.materials.append(bpy.data.materials.get(n) or bpy.data.materials.new(n))
        me.polygons.foreach_set("material_index", self.m); lay = me.uv_layers.new(name="UVMap"); lay.data.foreach_set("uv", [c for p in self.uv for c in p])
        if weld:
            import bmesh
            b = bmesh.new(); b.from_mesh(me); bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5); b.to_mesh(me); b.free()
        me.polygons.foreach_set("use_smooth", [True] * len(me.polygons)); me.set_sharp_from_angle(angle=math.radians(angle)); me.validate(); me.update()
        o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); return o

def clear(): bpy.ops.wm.read_factory_settings(use_empty=True)
def export(path, objects):
    """Unity повернёт вещь на пол-оборота, поэтому заранее крутим навстречу."""
    bpy.ops.object.select_all(action="DESELECT"); turn = Matrix.Rotation(math.pi, 4, "Z")
    for o in objects: o.select_set(True)
    for o in objects:
        if o.parent is None: o.matrix_world = turn @ o.matrix_world
    bpy.context.view_layer.update()
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="OFF", use_tspace=True, add_leaf_bones=False, bake_anim=False, object_types={"MESH", "EMPTY"})
    for o in objects:
        if o.parent is None: o.matrix_world = turn @ o.matrix_world
