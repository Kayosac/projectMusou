"""Жители: чибики из гладких тел. Каждая часть — своя сетка с осью в суставе. Лицом к −y (к камере)."""
import math, numpy as np, bpy
from skimage.measure import marching_cubes
from mathutils import Matrix
from solid import clear, export
def V(*a): return np.array(a, np.float32)
# ───── тела: функции расстояния ─────
def ball(c, r): 
    r = np.array(r if np.iterable(r) else (r, r, r), np.float32)
    def f(p): q = (p - V(*c)) / r; k = np.linalg.norm(q, axis=-1); g = np.linalg.norm(q / r, axis=-1) + 1e-6; return k * (k - 1) / g
    return f
def rod(a, b, ra, rb=None):
    a, b = V(*a), V(*b); rb = ra if rb is None else rb
    def f(p): d = b - a; t = np.clip(((p - a) @ d) / (d @ d), 0, 1); return np.linalg.norm(p - a - t[..., None] * d, axis=-1) - (ra + (rb - ra) * t)
    return f
def block(c, s, r, turn=0):
    c, s = V(*c), V(*s); ct, st = math.cos(turn), math.sin(turn)
    def f(p): q = p - c; q = np.stack([q[..., 0] * ct + q[..., 2] * st, q[..., 1], -q[..., 0] * st + q[..., 2] * ct], -1); d = np.abs(q) - s + r; return np.linalg.norm(np.maximum(d, 0), axis=-1) + np.minimum(d.max(-1), 0) - r
    return f
def disk(c, R, h, r=.01, axis=2):
    def f(p): q = p - V(*c); o = [i for i in range(3) if i != axis]; d = np.stack([np.hypot(q[..., o[0]], q[..., o[1]]) - R + r, np.abs(q[..., axis]) - h + r], -1); return np.linalg.norm(np.maximum(d, 0), axis=-1) + np.minimum(d.max(-1), 0) - r
    return f
def hoop(c, R, r, axis=2):
    def f(p): q = p - V(*c); o = [i for i in range(3) if i != axis]; return np.hypot(np.hypot(q[..., o[0]], q[..., o[1]]) - R, q[..., axis]) - r
    return f
def mix(k, *fs):
    def f(p):
        d = fs[0](p)
        for g in fs[1:]: e = g(p); h = np.clip(.5 + .5 * (e - d) / k, 0, 1); d = e * (1 - h) + d * h - k * h * (1 - h)
        return d
    return f
def cut(a, b, k=.01):
    def f(p): x, y = a(p), -b(p); h = np.clip(.5 + .5 * (x - y) / k, 0, 1); return x * h + y * (1 - h) + k * h * (1 - h)
    return f
def under(z, up=True): return lambda p: (p[..., 2] - z) * (1 if up else -1)  # полупространство ниже z
def mesh(name, tone, f, lo, hi, step=.0095, faces=1600, at=(0, 0, 0)):
    ax = [np.arange(a - .02, b + .02 + step, step, np.float32) for a, b in zip(lo, hi)]; p = np.stack(np.meshgrid(*ax, indexing="ij"), -1); v, t, _, _ = marching_cubes(f(p), 0, spacing=(step,) * 3)
    v += [a[0] for a in ax]; me = bpy.data.meshes.new(name); me.from_pydata((v - V(*at)).tolist(), [], t[:, ::-1].tolist()); me.materials.append(bpy.data.materials.get(tone) or bpy.data.materials.new(tone))
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.objects.active = o; o.select_set(True)
    if len(t) > faces: m = o.modifiers.new("d", "DECIMATE"); m.ratio = faces / len(t); bpy.ops.object.modifier_apply(modifier="d")
    me = o.data; me.polygons.foreach_set("use_smooth", [True] * len(me.polygons)); me.uv_layers.new(name="UVMap")
    bm = me; n = sum((p.center.dot(p.normal)) * p.area for p in bm.polygons)
    if n < 0: me.flip_normals()
    o.select_set(False); return o
def part(name, at, bits):
    """bits: (тон, тело, низ, верх[, граней]). Склеивает в одну часть с осью в at."""
    obs = [mesh(name + str(i), b[0], b[1], b[2], b[3], at=at, faces=b[4] if len(b) > 4 else 1500, step=b[5] if len(b) > 5 else .0095) for i, b in enumerate(bits)]
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.location = at; o.select_set(False); return o
HEAD, NECK = .70, (0, 0, .475)
def skull(): return mix(.05, ball((0, 0, HEAD), (.265, .245, .235)), ball((0, -.03, HEAD - .1), (.2, .19, .13)))
def eyes(shut):
    r = []
    for k in (-1, 1):
        x = k * .102
        if shut: r.append(("HoloInk", cut(hoop((x, -.225, HEAD - .03), .04, .009, 1), lambda p: -(p[..., 2] - (HEAD - .035))), (x - .07, -.26, HEAD - .1), (x + .07, -.18, HEAD + .03), 300, .005))
        else:
            r.append(("HoloInk", ball((x, -.232, HEAD - .035), (.041, .024, .066)), (x - .05, -.27, HEAD - .11), (x + .05, -.19, HEAD + .05), 400, .005)); r.append(("HoloSpark", ball((x + .013, -.258, HEAD - .008), (.0135, .008, .018)), (x - .01, -.28, HEAD - .04), (x + .04, -.23, HEAD + .02), 120, .004))
    return r
def limbs(boot, sleeve, glove):
    out = []
    for n, k in (("LegL", 1), ("LegR", -1)):
        x = k * .075; out.append(part(n, (x, 0, .2), [("HoloMid", rod((x, 0, .19), (x, 0, .1), .058, .055), (x - .08, -.08, .04), (x + .08, .08, .26), 500), (boot, mix(.03, rod((x, .005, .1), (x, .005, .055), .062, .066), ball((x, -.045, .045), (.066, .09, .046))), (x - .09, -.15, 0), (x + .09, .09, .15), 800)]))
    for n, k in (("ArmL", 1), ("ArmR", -1)):
        a, b = (k * .125, 0, .41), (k * .215, -.02, .285); out.append(part(n, a, [(sleeve, rod(a, b, .045, .05), (min(a[0], b[0]) - .07, -.1, .2), (max(a[0], b[0]) + .07, .08, .48), 600), (glove, mix(.02, ball((k * .235, -.028, .25), .052), ball((k * .205, -.065, .262), .022)), (k * .23 - .08, -.12, .18), (k * .23 + .08, .05, .32), 500)]))
    return out
def assemble(name, body, head, tool, arms, extra=()):
    clear(); obs = {}
    obs["Body"] = part("Body", (0, 0, .2), body)
    for o in limbs(*arms): obs[o.name] = o
    obs["Head"] = part("Head", NECK, head); obs["EyesOpen"] = part("EyesOpen", NECK, eyes(False)); obs["EyesShut"] = part("EyesShut", NECK, eyes(True)); obs["Tool"] = part("Tool", (-.235, -.028, .25), tool)
    for e in extra: o = part(*e); obs[o.name] = o
    def tie(c, p): o, q = obs[c], obs[p]; bpy.context.view_layer.update(); m = o.matrix_world.copy(); o.parent = q; o.matrix_parent_inverse = Matrix.Identity(4); o.location = m.translation - q.matrix_world.translation; bpy.context.view_layer.update()
    for c in ("Head", "ArmL", "ArmR"): tie(c, "Body")
    for c in ("EyesOpen", "EyesShut"): tie(c, "Head")
    tie("Tool", "ArmR")
    for e in extra: tie(e[0], "Head" if e[0] == "Tail" else "Body")
    export(f"out/{name}.fbx", list(obs.values())); bpy.ops.wm.save_as_mainfile(filepath=f"/home/claude/base/out/{name}.blend"); print(name, sum(len(o.data.polygons) for o in obs.values()), "граней")
B0, B1 = (-.2, -.2, .15), (.2, .2, .5); H0, H1 = (-.34, -.34, .42), (.34, .34, 1.05)
torso = mix(.04, rod((0, 0, .26), (0, 0, .4), .13, .098), ball((0, 0, .24), (.135, .12, .085)))
def mechanic():
    straps = cut(cut(torso_g(.012), under(.33), .004), lambda p: -(np.abs(np.abs(p[..., 0]) - .062) - .02), .004)
    bib = lambda p: np.maximum(torso_g(.014)(p), np.maximum(np.maximum(p[..., 2] - .395, np.abs(p[..., 0]) - .082), p[..., 1]))
    pants = lambda p: np.maximum(torso_g(.01)(p), p[..., 2] - .3)
    belt = hoop((0, 0, .285), .128, .021)
    pouch = mix(.008, block((.115, -.075, .255), (.04, .035, .045), .012), block((-.115, -.075, .255), (.04, .035, .045), .012))
    body = [("HoloLight", torso, B0, B1), ("HoloMid", lambda p: np.minimum(np.minimum(bib(p), pants(p)), straps(p)), B0, B1, 1800), ("HoloDark", belt, B0, B1, 700), ("HoloDark", pouch, B0, B1, 500), ("HoloSpark", ball((0, -.128, .35), (.02, .012, .02)), (-.03, -.15, .32), (.03, -.1, .38), 100, .004)]
    # кепка козырьком назад, вихры, очки-гогглы на лбу
    cap = cut(ball((0, .012, HEAD + .035), (.283, .268, .243)), under(HEAD + .075), .01); visor = mix(.02, disk((0, .27, HEAD + .085), .15, .014, .012), disk((0, .2, HEAD + .09), .16, .016, .012)); button = ball((0, .012, HEAD + .28), .026)
    tuft = mix(.02, *[rod((x, -.2, HEAD + .1), (x * 1.18 + d, -.262, HEAD + .015 + abs(x) * .1), .038, .008) for x, d in ((-.17, -.01), (-.1, .02), (-.03, -.02), (.05, .03), (.12, .0), (.18, .01))], *[rod((k * .245, -.02 + o, HEAD + .07), (k * .272, -.02 + o * 1.3, HEAD - .07), .04, .012) for k in (-1, 1) for o in (-.06, .02, .1)])
    nape = cut(cut(ball((0, .015, HEAD), (.28, .262, .25)), block((0, -.26, HEAD - .1), (.3, .24, .3), .05), .02), under(HEAD - .13), .01)
    strap = lambda p: np.maximum(cut(ball((0, .012, HEAD + .035), (.294, .279, .255)), ball((0, .012, HEAD + .035), (.272, .257, .232)), .004)(p), np.abs(p[..., 2] - (HEAD + .12) + p[..., 1] * .12) - .02)
    cups = mix(.006, *[cut(disk((k * .088, -.262, HEAD + .15), .074, .036, .012, 1), disk((k * .088, -.3, HEAD + .15), .052, .03, .005, 1), .004) for k in (-1, 1)]); glass = lambda p: np.minimum(disk((.088, -.272, HEAD + .15), .054, .012, .006, 1)(p), disk((-.088, -.272, HEAD + .15), .054, .012, .006, 1)(p))
    ears = lambda p: np.minimum(ball((.258, .0, HEAD - .05), (.03, .04, .05))(p), ball((-.258, .0, HEAD - .05), (.03, .04, .05))(p)); mouth = cut(hoop((0, -.212, HEAD - .1), .032, .0075, 1), under(HEAD - .108, False), .002)
    head = [("HoloLight", lambda p: np.minimum(skull()(p), ears(p)), H0, H1, 2200), ("HoloMid", lambda p: np.minimum(np.minimum(cap(p), visor(p)), button(p)), H0, (.34, .46, 1.05), 2200), ("HoloDark", lambda p: np.minimum(tuft(p), nape(p)), H0, H1, 1900), ("HoloDark", strap, H0, H1, 900), ("HoloDark", cups, (-.2, -.34, HEAD + .04), (.2, -.2, HEAD + .26), 1200, .006), ("HoloSpark", glass, (-.2, -.32, HEAD + .06), (.2, -.24, HEAD + .24), 400, .006), ("HoloInk", mouth, (-.06, -.24, HEAD - .16), (.06, -.18, HEAD - .06), 200, .004)]
    x, y, z = -.235, -.05, .25; w = mix(.012, block((x, y - .13, z), (.019, .19, .024), .012), ball((x, y - .34, z), (.034, .075, .078)), ball((x, y + .075, z), (.028, .05, .05))); jaw = lambda p: np.minimum(block((x, y - .42, z), (.05, .07, .034), .006)(p), ball((x, y + .08, z), (.05, .024, .024))(p))
    assemble("Chibi_mechanic", body, head, [("HoloDark", cut(w, jaw, .006), (x - .06, y - .44, z - .1), (x + .06, y + .15, z + .1), 1000, .007)], ("HoloDark", "HoloLight", "HoloDark"))
def torso_g(g): return lambda p: torso(p) - g
def mapper():
    coat = mix(.03, rod((0, 0, .25), (0, 0, .4), .15, .105), disk((0, 0, .2), .158, .03, .02)); open_ = lambda p: np.maximum(np.abs(p[..., 0]) - .022 - np.clip(.3 - p[..., 2], 0, 1) * .4, p[..., 1])
    scarf = mix(.02, hoop((0, .0, .455), .098, .042), rod((.05, .1, .45), (.13, .2, .33), .034, .046)); strap = lambda p: np.maximum(coat(p) - .012, np.abs((p[..., 0] + (p[..., 2] - .33) * 1.1)) - .015)
    bag = mix(.008, block((.165, .0, .235), (.045, .085, .06), .018), block((.17, .0, .27), (.05, .09, .028), .014)); roll = lambda p: np.minimum(rod((-.17, .165, .33), (.17, .165, .39), .04)(p), rod((-.1, .165, .342), (.1, .165, .378), .046)(p)); 
    body = [("HoloLight", torso, B0, B1, 700), ("HoloMid", cut(coat, open_, .008), B0, B1, 2000), ("HoloSpark", scarf, (-.2, -.2, .24), (.22, .28, .53), 1100), ("HoloDark", strap, B0, B1, 700), ("HoloDark", bag, (.08, -.12, .15), (.25, .12, .33), 700), ("HoloLight", roll, (-.24, .1, .26), (.24, .23, .46), 700)]
    hair = cut(mix(.03, cut(ball((0, .01, HEAD + .01), (.292, .275, .262)), block((0, -.26, HEAD - .1), (.2, .15, .17), .05), .02), *[rod((x, -.2, HEAD + .085), (x * 1.15 + d, -.268, HEAD + .015 + abs(x) * .12), .042, .01) for x, d in ((-.18, 0), (-.11, .02), (-.04, .03), (.04, .04), (.11, .03), (.18, .01))], *[rod((k * .25, -.05, HEAD), (k * .262, -.085, HEAD - .19), .045, .014) for k in (-1, 1)]), under(HEAD - .24), .01)
    brim = lambda p: disk((0, .01, 0), .39, .016, .014)(np.stack([p[..., 0], p[..., 1], p[..., 2] - (HEAD + .135) - .28 * np.hypot(p[..., 0], p[..., 1]) ** 2 * np.abs(p[..., 0]) / (np.hypot(p[..., 0], p[..., 1]) + 1e-3) * 1.6 + .03 * p[..., 1]], -1)) * .8
    crown = mix(.03, cut(ball((0, .02, HEAD + .16), (.232, .232, .2)), under(HEAD + .13), .01), ball((0, .02, HEAD + .16), (.2, .2, .17))); crown = cut(crown, ball((0, .0, HEAD + .42), (.05, .2, .08)), .03); band = hoop((0, .02, HEAD + .175), .226, .021)
    mouth = ball((0, -.214, HEAD - .115), (.017, .012, .013))
    head = [("HoloLight", skull(), H0, H1, 1800), ("HoloDark", hair, H0, H1, 2600), ("HoloMid", lambda p: np.minimum(brim(p), crown(p)), (-.42, -.42, HEAD + .05), (.42, .44, 1.1), 2600), ("HoloSpark", band, (-.27, -.25, HEAD + .13), (.27, .29, HEAD + .22), 700), ("HoloInk", mouth, (-.04, -.24, HEAD - .15), (.04, -.19, HEAD - .08), 120, .004)]
    t = lambda p: np.minimum(rod((.0, .14, HEAD - .12), (.0, .27, HEAD - .3), .05, .055)(p), rod((.0, .29, HEAD - .36), (.0, .3, HEAD - .47), .05, .012)(p)); tie_ = hoop((0, .283, HEAD - .325), .03, .024)
    x, y, z = -.235, -.05, .25; scope = lambda p: np.minimum(np.minimum(rod((x, y + .06, z), (x, y - .1, z), .03)(p), rod((x, y - .1, z), (x, y - .22, z), .038)(p)), np.minimum(disk((x, y - .22, z), .05, .016, .006, 1)(p), disk((x, y - .1, z), .046, .012, .005, 1)(p)))
    assemble("Chibi_mapper", body, head, [("HoloDark", scope, (x - .07, y - .26, z - .07), (x + .07, y + .1, z + .07), 900, .007), ("HoloSpark", disk((x, y - .237, z), .034, .006, .003, 1), (x - .05, y - .25, z - .05), (x + .05, y - .22, z + .05), 120, .005)], ("HoloDark", "HoloMid", "HoloLight"), [("Tail", (0, .16, HEAD - .1), [("HoloDark", t, (-.08, .05, HEAD - .5), (.08, .38, HEAD - .04), 700), ("HoloSpark", tie_, (-.08, .2, HEAD - .4), (.08, .36, HEAD - .26), 300)])])
if __name__ == "__main__": mechanic(); mapper()
