"""Объёмное железо базы: платы, модули, корпус вокруг. Пишет FBX в out."""
import math, json, random, sys, bpy
from mathutils import Matrix, Vector
from solid import Solid, clear, export
R = random.Random(5)
TH = .055    # толщина платы

# ───── детали ─────
def small(s, p, z=0):
    L, W = p["L"], p["W"]; a, b = (L, W) if p["turn"] % 180 == 0 else (W, L); h = W * (.9 if p["kind"] == "cap" else .45); body = "Ceramic" if p["kind"] == "cap" else "Black"; x, y = p["x"], p["y"]
    e = .24
    if a > b:
        s.box(x, y, z, a * (1 - 2 * e), b * .94, h * .97, body, 0); [s.box(x + k * a * (1 - e) / 2, y, z, a * e, b, h, "Tin", .004) for k in (-1, 1)]
    else:
        s.box(x, y, z, a * .94, b * (1 - 2 * e), h * .97, body, 0); [s.box(x, y + k * b * (1 - e) / 2, z, a, b * e, h, "Tin", .004) for k in (-1, 1)]
def leg(s, x, y, dx, dy, w, out, h, z):
    """Ножка чипа: из корпуса вниз и наружу."""
    a, b = (w, out * .5) if dx == 0 else (out * .5, w)
    s.box(x + dx * out * .25, y + dy * out * .25, z + h * .42, a, b, h * .14, "Tin", 0, bottom=False); a, b = (w, h * .16) if dx == 0 else (h * .16, w)
    s.box(x + dx * out * .5, y + dy * out * .5, z, a, b, h * .56, "Tin", 0); a, b = (w, out * .5) if dx == 0 else (out * .5, w); s.box(x + dx * out * .78, y + dy * out * .78, z, a, b, h * .16, "Tin", 0)
def chip(s, p, z=0):
    x, y, h = p["x"], p["y"], p["h"]; t = f"chip{p['text'] % 8}"
    if p["kind"] == "bga": s.box(x, y, z + .012, p["w"], p["d"], .02, "FR4", 0); s.box(x, y, z + .032, p["w"] * .9, p["d"] * .9, h, "Parts", .008, t, "black"); return
    if p["kind"] == "qfp":
        w = d = p["size"]; s.box(x, y, z + .01, w, d, h, "Parts", .012, t, "black")
        for i in range(p["legs"]):
            o = (i - (p["legs"] - 1) / 2) * p["step"]
            for dx, dy in ((0, -1), (1, 0), (0, 1), (-1, 0)): leg(s, x + (o if dx == 0 else dx * w / 2), y + (o if dy == 0 else dy * d / 2), dx, dy, p["step"] * .5, .1, h, z)
        return
    w, d = p["w"], p["d"]; vert = p["turn"] != 0
    s.box(x, y, z + .01, d if vert else w, w if vert else d, h, "Parts", .012, t, "black", 90 if vert else 0)
    for i in range(p["legs"]):
        o = (i - (p["legs"] - 1) / 2) * p["step"]
        for k in (-1, 1): leg(s, *((x + k * d / 2, y + o, k, 0) if vert else (x + o, y + k * d / 2, 0, k)), p["step"] * .5, .075, h, z)
def can(s, x, y, r, h, text=0, z=0, turn=0):
    s.box(x, y, z, r * 2.1, r * 2.1, .03, "Black", .008); s.lathe(x, y, [(r * .94, z + .03), (r * .94, z + .055), (r * .86, z + .068), (r, z + .085), (r, z + h - .02), (r * .93, z + h)], "Parts", 22, f"can{text % 2}", "steel", turn=turn)
def coil(s, x, y, w, z=0): s.box(x, y, z + .01, w, w * .96, w * .62, "Parts", .025, "coil", "black"); [s.box(x + k * w * .47, y, z, w * .1, w * .6, .03, "Tin", 0) for k in (-1, 1)]
def screw(s, x, y, r, z=0):
    s.lathe(x, y, [(r * 1.55, z), (r * 1.55, z + .008)], "Steel", 20); s.lathe(x, y, [(r * 1.2, z + .008), (r * 1.2, z + .03), (r * .95, z + .046)], "Steel", 20)
    for a, b in ((r * 1.3, r * .28), (r * .28, r * 1.3)): s.box(x, y, z + .0465, a, b, .0008, "Black", 0)
def header(s, p, z=0, plug=False):
    nx, ny, st = p["nx"], p["ny"], p["step"]; W, D = nx * st + .1, ny * st + .1; x, y = p["x"], p["y"]
    if p["shroud"]:
        s.box(x, y, z, W, D, .03, "Black", 0)
        for k in (-1, 1): s.box(x + k * (W / 2 - .012), y, z, .024, D, .17, "Black", .005); s.box(x, y + k * (D / 2 - .012), z, W, .024, .17, "Black", .005)
    else: s.box(x, y, z, W - .06, D - .06, .05, "Black", .006)
    for i in range(nx):
        for j in range(ny): s.box(x + (i - (nx - 1) / 2) * st, y + (j - (ny - 1) / 2) * st, z + .03, .02, .02, .13, "Gold", .006)
    if plug:
        s.box(x, y, z + .1, W - .06, D - .06, .2, "Black", .014)
        for i in range(nx): s.box(x + (i - (nx - 1) / 2) * st, y - D / 2 + .03, z + .13, st * .45, .02, .12, "Black", .004)
def socket(s, x, y, w, h):
    """Рамка гнезда: пластик, ряды контактов, прижимные скобы."""
    o, i, H = .13, .025, .15; X, Y = w / 2 + i, h / 2 + i
    for k in (-1, 1): s.box(x + k * (X + (o - i) / 2), y, 0, o - i, 2 * Y + 2 * (o - i), H, "Black", .014); s.box(x, y + k * (Y + (o - i) / 2), 0, 2 * X, o - i, H, "Black", .014)
    n = int(w / .05)
    for k in (-1, 1):
        for j in range(n): s.box(x + (j - (n - 1) / 2) * .05, y + k * (Y - .006), .05, .024, .02, .085, "Gold", .004)
    for k in (-1, 1): # скоба с защёлкой
        X2 = X + o - i + .03
        s.tube([(x + k * X2, y - Y * .8, .05), (x + k * X2, y + Y * .75, .05), (x + k * (X2 + .0), y + Y * .95, .09), (x + k * (X2 + .06), y + Y * 1.02, .1)], .012, "Steel", 8, 4)
        s.box(x + k * X2, y - Y * .82, 0, .06, .1, .085, "Steel", .01); s.box(x + k * X2, y + Y * .4, 0, .05, .07, .075, "Steel", .01)
def ring(x, y, w, h, name):
    s = Solid(); X, Y, t = w / 2 + .078, h / 2 + .078, .022
    for k in (-1, 1): s.box(x + k * X, y, .15, t, 2 * Y + t, .006, "Guide", 0); s.box(x, y + k * Y, .15, 2 * X - t, t, .006, "Guide", 0)
    return s.build("Ring " + name)
def circle(x, y, r, n=20): return [(x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n)) for i in range(n)]
def oval(x, y, w, h, n=8):
    r = min(w, h) / 2; c = [(x + w / 2 - r, y + h / 2 - r, 0), (x - w / 2 + r, y + h / 2 - r, 90), (x - w / 2 + r, y - h / 2 + r, 180), (x + w / 2 - r, y - h / 2 + r, 270)]
    return [(cx + r * math.cos(math.radians(a + 90 * i / n)), cy + r * math.sin(math.radians(a + 90 * i / n))) for cx, cy, a in c for i in range(n + 1)]
def body(name, d, ports=()):
    s = Solid(); s.slab(d["outline"], [circle(*h) for h in d["holes"]] + [oval(*o) for o in d["slots"]], -TH, 0, "PCB_" + name, "FR4", d["w"], d["h"])
    for p in d["parts"]:
        k = p["kind"]
        if k in ("cap", "res"): small(s, p)
        elif k in ("qfp", "bga", "soic"): chip(s, p)
        elif k == "can": can(s, p["x"], p["y"], p["r"], p["h"], p["text"], turn=p["turn"])
        elif k == "coil": coil(s, p["x"], p["y"], p["s"])
        elif k == "header": header(s, p, plug=True)
    for x, y, r in d["holes"]: screw(s, x, y, r); s.lathe(x, y, [(r * 1.5, -.45), (r * 1.5, -TH)], "Brass", 6)
    return s

# ───── платы ─────
def work1(d):
    s = body("Board_work1", d); out = []
    for n, x, y, w in (("A", -2.05, .65, 1.1), ("B", -.2, .65, 1.1), ("C", 2.05, .65, 1.1), ("D", -.2, -1.2, 2.3)): socket(s, x, y, w, 1.1); out.append(ring(x, y, w, 1.1, n))
    # радиатор на ключах питания
    for i in range(9): s.box(-.8 + i * .0, 0, -9, .01, .01, .01, "Black", 0) if False else None
    # ответная часть ножевого разъёма и шлейфы от неё вниз, под плату
    for k in (-1, 1): s.box(-.175, -2.36 + k * .085 + .02, -.16, 2.72, .07, .24, "Black", .016)
    for k in (-1, 1): s.box(-.175 + k * 1.4, -2.34, -.2, .12, .3, .3, "Black", .02)
    # кабель питания: от J1 дугой за край платы
    for i in range(9):
        x = 1.95 + (i - 4) * .09; q = R.uniform(-.04, .04)
        s.tube([(x, 1.71, .28), (x, 1.76, .42 + q * .4), (x * .97 + .08 + q, 2.15, .52 + q), (x * .8 + .45 + q, 2.9, .1 + q), (x * .55 + .95 + q * 2, 3.6, -.34), (x * .5 + 1.1, 4.7, -.36)], .034, ["CableBlack", "CableRed", "CableBlack", "CableYellow"][i % 4], 8, 7)
    for t, z in ((.2, 0),): s.box(1.98, 2.24, .4, .92, .06, .14, "Black", .02)
    s.box(2.05, -1.1, .001, .34, .14, .001, "Parts", 0, "warn")
    # дорожки соседства: золочёные шины, их зажигает игра
    def strips(name, x, y, w, h, along):
        q = Solid()
        for i in range(4):
            o = (i - 1.5) * .06
            q.box(x + (0 if along == "x" else o), y + (o if along == "x" else 0), .001, w if along == "x" else .032, .032 if along == "x" else h, .008, "Track", .003)
        return q.build(name)
    out += [strips("Track A-B", -1.125, .65, .46, 0, "x"), strips("Track B-D", -.2, -.275, 0, .42, "y")]
    return [s.build("Board")] + out
def work2(d):
    s = body("Board_work2", d); out = []
    for n, x, y, w in (("E", -.95, 1.65, 1.1), ("F", -.35, -.05, 2.3), ("G", -.35, -1.75, 2.3)): socket(s, x, y, w, 1.1); out.append(ring(x, y, w, 1.1, n))
    for i in range(7): # питание сзади
        x = .82 + (i - 3) * .09; q = R.uniform(-.04, .04)
        s.tube([(x, 2.4, .28), (x, 2.45, .42 + q * .4), (x + .05 + q, 2.85, .5 + q), (x + .2 + q, 3.5, .05 + q), (x * .7 + .7 + q * 2, 4.2, -.34), (x * .6 + 1.0, 5.2, -.36)], .034, ["CableBlack", "CableYellow", "CableBlack", "CableRed"][i % 4], 8, 7)
    s.box(.9, 2.95, .38, .74, .06, .14, "Black", .02)
    for name, x, y in (("Track E-F", -.95, .8), ("Track F-G", -.35, -.9)):
        q = Solid()
        for i in range(4): q.box(x + (i - 1.5) * .06, y, .001, .032, .28, .008, "Track", .003)
        out.append(q.build(name))
    return [s.build("Board")] + out
def core(s, x, y, lid, heart=True, burnt=False):
    """Впаянный модуль: подложка, ножки, никелевая крышка, окно с кристаллом."""
    s.box(x, y, .015, .94, .94, .05, "FR4", 0)
    for k in (-1, 1):
        for i in range(13): o = (i - 6) * .064; leg(s, x + k * .47, y + o, k, 0, .034, .08, .07, 0); leg(s, x + o, y + k * .47, 0, k, .034, .08, .07, 0)
    n = len(s.v); z = .065; w = .86; f = .24
    lo, mi, hi = [[(x + a * r, y + b * r, h) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for r, h in ((w / 2, z), (w / 2, z + .1), (w / 2 - .03, z + .125))]
    for a, b in ((lo, mi), (mi, hi)):
        for i in range(4): j = (i + 1) % 4; s.face([a[i], a[j], b[j], b[i]], "Parts", s.swatch("steel", 4) if lid == "lid" else [s.cell(lid, [(.1, .1)], 0, 0, 1, 1)[0]] * 4)
    # крышка с круглым окном
    m = 16; cy = y + .08; ringp = [(x + f * math.cos(2 * math.pi * i / 32 + math.pi / 4), cy + f * math.sin(2 * math.pi * i / 32 + math.pi / 4)) for i in range(32)]; top = z + .125; W = w / 2 - .03
    loops = [[Vector((x + a * W, y + b * W, 0)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [Vector((*p, 0)) for p in ringp]]; flat = loops[0] + loops[1]
    from mathutils.geometry import tessellate_polygon
    for t in tessellate_polygon(loops):
        p = [flat[i] for i in t]
        if (p[1] - p[0]).cross(p[2] - p[0]).z < 0: p = p[::-1]
        s.face([(q.x, q.y, top) for q in p], "Parts", s.cell(lid, [(q.x, q.y) for q in p], x - W, y - W, 2 * W, 2 * W))
    s.lathe(x, cy, [(f, top), (f + .0, top + .012), (f - .03, top + .012), (f - .045, z + .05)], "Steel", 32, cap=False)
    s.lathe(x, cy, [(f - .045, z + .05)], "Black", 32)
    for a in (-1, 1):
        for b in (-1, 1): s.lathe(x + a * .35, y + b * .35 + (0 if b < 0 else 0), [(.03, top), (.03, top + .008), (.022, top + .014)], "Steel", 10)
    return n
def sealed(d):
    s = body("Board_sealed", d); out = []; T = .19
    spots = [(-.7, .85), (.7, .85), (-.7, -.3), (.7, -.3), (-.7, -1.45), (.7, -1.45)]
    a = core(s, *spots[0], "lidburnt")
    # обгорел: крышку повело, угол вспучился и оплыл
    for i in range(a, len(s.v)):
        v = s.v[i]; dx, dy = v.x + .55, v.y - .75; k = math.exp(-(dx * dx + dy * dy) * 5); h = max(v.z - .06, 0)
        v.z += k * h * (-.9 + 1.5 * math.sin(dx * 13 + 1) * math.cos(dy * 11)) + (.05 * h / .13) * (v.x + 1.1) * .7; v.x += k * h * .5 * math.sin(dy * 17); v.y += k * h * .4 * math.cos(dx * 15)
    for _ in range(16): r = R.uniform(.02, .07); s.lathe(-.6 + R.gauss(0, .2), .8 + R.gauss(0, .2), [(r, .12), (r * .9, .17 + r * .3), (r * .4, .2 + r * .5)], "Char", 9)
    core(s, *spots[1], "lid")
    for p in spots[2:]: core(s, *p, "lidold")
    def heart(name, x, y, mat):
        q = Solid(); cy = y + .08; q.lathe(x, cy, [(.19, .1), (.19, .13), (.15, .165), (.07, .185)], mat, 28); return q.build(name)
    out += [heart("Alive", .7, .85, "Heart")] + [heart(f"Dead{i}", *p, "DeadGlass") for i, p in enumerate(spots[2:])] + [heart("Ember", -.72, .84, "Ember")]
    # старые кабели: обрублены
    for i in range(5): x = -.1 + i * .05; s.tube([(x, 1.98, .03), (x + .02 * i, 2.25, .12), (x - .1 + .05 * i, 2.55, -.1 - .03 * i), (x - .1 + .1 * i, 2.75 + .05 * i, -.3)], .024, "CableBlack", 7, 6)
    return [s.build("Board")] + out

# ───── модули ─────
def card(name, d, x):
    """Плата модуля стоит на разъёме. Низ на нуле."""
    s = Solid(); w, z = d["w"] , .13; big = "chance" in name or "partner" in name; W = 2.24 if big else 1.04
    s.box(0, 0, .02, W - .16, .8, z - .05, "Black", 0); s.slab(d["outline"], [], z - .035, z, "PCB_" + name, "CardEdge", d["w"], d["h"])
    s.at = Matrix.Translation((0, 0, z))
    for p in d["parts"]: small(s, p) if p["kind"] in ("cap", "res") else chip(s, p)
    sw = 1.42 if big else .9; s.box(0, -.345, 0, sw, .19, .006, "Parts", 0, "st_" + x, "beige")
    q = Solid(); q.at = Matrix.Translation((0, 0, z))
    for k in (-1, 1): q.box(k * (W / 2 - .02), -.02, .0, .026, .84, .045, "Guide", .008); s.box(k * (W / 2 - .045), -.02, 0, .018, .88, .05, "Black", .004)
    return s, q, z
def drum(d):
    s, q, z = card("Card_drum", d, "drum"); cy = .13
    s.lathe(0, cy, [(.375, 0), (.375, .03), (.36, .045)], "Alu", 40)
    for i in range(8): a = math.pi * 2 * (i + .5) / 8; can(s, .265 * math.cos(a), cy + .265 * math.sin(a), .088, .33, 0, .03, 0)
    s.lathe(0, cy, [(.15, .04), (.15, .2), (.14, .215)], "Copper", 28); [s.lathe(0, cy, [(.154, .055 + i * .022), (.158, .062 + i * .022), (.154, .069 + i * .022)], "Copper", 28, cap=False) for i in range(7)]
    s.lathe(0, cy, [(.05, .21), (.05, .27), (.035, .285)], "Steel", 6)
    s.lathe(0, cy, [(.362, .2), (.372, .2), (.372, .235), (.362, .235)], "Steel", 40, cap=False)
    return [s.build("Card"), q.build("Guide")]
def mechanic(d):
    s, q, z = card("Card_mechanic", d, "mechanic"); x, y, w, h = -.14, .13, .66, .2; r = .295
    for zz, t in ((.01, .028), (h - .03, .03)):
        o = [(x - w / 2 + .03, y - w / 2), (x + w / 2 - .03, y - w / 2), (x + w / 2, y - w / 2 + .03), (x + w / 2, y + w / 2 - .03), (x + w / 2 - .03, y + w / 2), (x - w / 2 + .03, y + w / 2), (x - w / 2, y + w / 2 - .03), (x - w / 2, y - w / 2 + .03)]
        s.slab(o, [circle(x, y, r, 40)] + [circle(x + a * .28, y + b * .28, .02, 10) for a in (-1, 1) for b in (-1, 1)], zz, zz + t, "Black", "Black")
    n = 40
    for i in range(n): a, b = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n; p = lambda t, R_, zz: (x + R_ * math.cos(t), y + R_ * math.sin(t), zz); s.face([p(b, r, .02), p(a, r, .02), p(a, r, h - .02), p(b, r, h - .02)], "Black"); s.face([p(a, r + .02, .02), p(b, r + .02, .02), p(b, r + .02, h - .02), p(a, r + .02, h - .02)], "Black")
    for a in range(4): t = a * math.pi / 2 + .5; s.box(x + .2 * math.cos(t), y + .2 * math.sin(t), .012, .03 if a % 2 else .22, .22 if a % 2 else .03, .015, "Black", 0)
    for a in (-1, 1):
        for b in (-1, 1): s.lathe(x + a * .28, y + b * .28, [(.03, h), (.03, h + .008), (.02, h + .014)], "Steel", 10)
    s.box(.36, .12, 0, .0, .0, .0, "Black", 0) if False else None
    for i in range(3): s.tube([(x + w / 2 - .05, y + .2 - i * .03, .12), (x + w / 2 + .04, y + .22 - i * .03, .14), (.4, .43 - i * .03, .06), (.45, .43 - i * .03, .02)], .011, ["CableRed", "CableBlack", "CableYellow"][i], 6, 5)
    f = Solid(); f.lathe(0, 0, [(.115, -.06), (.115, .035), (.105, .045)], "Parts", 28, "hub", "black")
    for i in range(7):
        a0 = 2 * math.pi * i / 7; rows = []
        for k in range(6):
            rr = .11 + (.283 - .11) * k / 5; sweep = .42 * k / 5; half = (.3 + .13 * k / 5)
            rows.append([(rr * math.cos(a0 + sweep + half * u), rr * math.sin(a0 + sweep + half * u), -.045 + .075 * (u * .5 + .5)) for u in (-1, -.33, .33, 1)])
        for k in range(5):
            for j in range(3): g = [rows[k][j], rows[k + 1][j], rows[k + 1][j + 1], rows[k][j + 1]]; f.face(g, "Black"); f.face([(a, b, c - .006) for a, b, c in g[::-1]], "Black")
    fan = f.build("Fan", weld=False); fan.location = (x, y, z + .12)
    return [s.build("Card"), q.build("Guide"), fan]
def mapper(d):
    s, q, z = card("Card_mapper", d, "mapper"); s.box(-.12, .13, 0, .64, .64, .03, "Alu", .008); s.box(-.12, .13, .03, .58, .58, .1, "Parts", .012, "patch", "beige"); s.lathe(-.12, .06, [(.018, .13), (.018, .137), (.01, .142)], "Tin", 12)
    s.box(.37, .3, 0, .18, .18, .035, "Gold", .01); s.lathe(.37, .3, [(.066, .035), (.066, .075), (.055, .08), (.055, .09)], "Gold", 6); s.lathe(.37, .3, [(.05, .09)] + [(.05 + (.004 if i % 2 else 0), .09 + i * .011) for i in range(1, 12)] + [(.036, .215)], "Gold", 18, cap=False)
    s.lathe(.37, .3, [(.036, .215), (.036, .12)], "Gold", 18, cap=False); s.lathe(.37, .3, [(.034, .19)], "Beige", 18); s.lathe(.37, .3, [(.008, .19), (.008, .225)], "Gold", 8)
    s.box(-.02, .43, .0, .0, .0, .0, "Tin", 0) if False else None
    return [s.build("Card"), q.build("Guide")]
def chance(d):
    s, q, z = card("Card_chance", d, "chance"); x, y = -.66, .12
    s.lathe(x, y, [(.4, 0), (.4, .05), (.385, .06)], "Black", 44); s.lathe(x, y, [(.355, .055), (.355, .15), (.34, .165)], "Parts", 44, "coin", "steel")
    s.lathe(x, y, [(.405, .0), (.405, .09), (.37, .09)], "Black", 44, cap=False)
    s.box(x - .395, y, 0, .05, .2, .2, "Steel", .01); s.box(x - .27, y, .18, .3, .13, .016, "Steel", .006); s.box(x + .4, y, 0, .05, .16, .13, "Black", .01)
    # радиатор
    X, Y, W = .7, .12, .7; s.box(X, Y, .0, W * .72, W * .72, .05, "Parts", .008, "chip7", "black"); s.box(X, Y, .05, W, W, .05, "Alu", .006)
    for i in range(12): s.box(X + (i - 5.5) * .0575, Y, .1, .019, W, .24, "Alu", .004)
    for k in (-1, 1): s.lathe(X + k * .29, Y - k * .29, [(.04, .1), (.04, .36), (.03, .37)], "Brass", 14)
    for i in range(2): s.tube([(x + .4, y + .03 - i * .06, .1), (x + .55, y + .06 - i * .04, .14), (.0 - .12, .42 - i * .03, .09), (.02, .43 - i * .03, .02)], .013, ["CableRed", "CableBlack"][i], 6, 6)
    return [s.build("Card"), q.build("Guide")]

def swap(d):
    """Переброс: два поворотных переключателя и красная гребёнка, как жребий, который крутят руками."""
    s, q, z = card("Card_swap", d, "swap")
    for k, t in ((-1, 36), (1, 160)):
        x, y = k * .225, .255; s.box(x, y, 0, .4, .4, .15, "Black", .02); s.lathe(x, y, [(.185, .15), (.185, .17), (.18, .175)], "Parts", 30, "dial", "black", turn=t)
        s.lathe(x, y, [(.12, .175), (.12, .235), (.105, .25)], "Beige", 10); old = s.at; s.at = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(t), 4, "Z"); s.box(.02, 0, .248, .16, .034, .006, "Black", 0); s.box(.09, 0, .1, .1, .05, .152, "Beige", .01); s.at = old
        for i in range(3): s.box(x + (i - 1) * .1, y + .21, 0, .03, .05, .06, "Tin", 0); s.box(x + (i - 1) * .1, y - .21, 0, .03, .05, .06, "Tin", 0)
    s.box(0, -.09, 0, .66, .24, .13, "Parts", .012, "dip", "black")
    for i in range(6):
        x = -.275 + .105 * i; up = i in (0, 2, 3); s.box(x, -.095, .13, .05, .12, .002, "Black", 0); s.box(x, -.095 + (.03 if up else -.03), .13, .042, .05, .035, "Beige", .006)
    return [s.build("Card"), q.build("Guide")]
def rush(d):
    """Форсаж: медный радиатор с тепловыми трубками, под ним силовые ключи."""
    s, q, z = card("Card_rush", d, "rush"); y = .13
    for k in (-1, 1): [s.box(k * .3, y - .24 + i * .16, 0, .16, .13, .05, "Black", .008) for i in range(4)]
    s.box(0, y, .05, .74, .62, .05, "Copper", .006); n = 13
    for i in range(n): s.box((i - (n - 1) / 2) * .055, y, .1, .016, .62, .2, "Copper", .003)
    for i, o in enumerate((-.2, 0, .2)): # трубки: снизу дугой наверх и вдоль рёбер
        s.tube([(-.36, y + o, .075), (-.43, y + o, .1), (-.44, y + o, .2), (-.42, y + o, .3), (-.34, y + o, .325), (0, y + o, .33), (.34, y + o, .325), (.42, y + o, .3), (.44, y + o, .2), (.43, y + o, .1), (.36, y + o, .075)], .03, "Copper", 12, 6)
    for a in (-1, 1): s.box(0, y + a * .1, .3, .66, .028, .02, "Steel", .004)
    return [s.build("Card"), q.build("Guide")]
def cure(d):
    """Аптечка: два стеклянных баллона с красной жидкостью в стальных обоймах."""
    s, q, z = card("Card_cure", d, "cure"); X = -.14
    s.box(X, .13, 0, .64, .64, .05, "Alu", .01)
    for y in (.29, -.03):
        old = s.at; s.at = Matrix.Translation((X, y, z + .19)) @ Matrix.Rotation(math.pi / 2, 4, "Y")
        s.lathe(0, 0, [(.118, -.2), (.118, .2)], "Fluid", 28, cap=False)
        for k in (-1, 1): s.lathe(0, 0, [(.06, .2), (.138, .2), (.138, .27), (.12, .285), (.05, .285), (.05, .31), (.0, .31)] if k > 0 else [(0, -.31), (.05, -.31), (.05, -.285), (.12, -.285), (.138, -.27), (.138, -.2), (.06, -.2)], "Steel", 28, cap=False)
        for r in (-.06, .06): s.lathe(0, 0, [(.119, r - .012), (.124, r - .012), (.124, r + .012), (.119, r + .012)], "Steel", 28, cap=False)
        s.at = old
        for k in (-1, 1): s.box(X + k * .235, y, .05, .06, .2, .08, "Black", .008)
    s.tube([(X + .31, .29, .19), (X + .37, .29, .19), (X + .39, .22, .19), (X + .39, .04, .19), (X + .37, -.03, .19), (X + .31, -.03, .19)], .026, "Copper", 10, 6)
    s.lathe(X + .39, .13, [(.045, .2), (.045, .26), (.03, .275)], "Brass", 6)
    return [s.build("Card"), q.build("Guide")]
def partner(d):
    """Напарник: глаз робота, его процессор и разъёмы под моторы."""
    s, q, z = card("Card_partner", d, "partner"); x, y = -.62, .13
    s.box(x, y, 0, .74, .74, .07, "Alu", .012); s.box(x, y, .07, .64, .64, .05, "Black", .03)
    s.lathe(x, y, [(.3, .12), (.3, .2), (.285, .205), (.285, .225), (.3, .23), (.3, .3), (.275, .315)], "Black", 48, cap=False); s.lathe(x, y, [(.31, .235), (.316, .24), (.316, .285), (.31, .29)], "Steel", 48, cap=False)
    s.lathe(x, y, [(.275, .315)], "Parts", 48, "lens", "black"); s.lathe(x, y, [(.21, .3151), (.21, .322), (.2, .325), (.19, .318)], "Steel", 48, cap=False)
    s.lathe(x, y, [(.19, .317), (.17, .335), (.12, .352), (.06, .36)], "Glass", 40)
    for a in (-1, 1):
        for b in (-1, 1): s.lathe(x + a * .32, y + b * .32, [(.028, .07), (.028, .085), (.018, .092)], "Steel", 10)
    s.box(.62, .27, 0, .34, .34, .06, "Black", .01) # гироскоп: латунный барабан в стальной раме
    s.lathe(.62, .27, [(.15, .06), (.15, .19), (.13, .21), (.05, .215), (.05, .24)], "Brass", 30); s.lathe(.62, .27, [(.156, .1), (.162, .105), (.162, .135), (.156, .14)], "Steel", 30, cap=False)
    for j in range(4): # разъёмы моторов с проводами
        yy = .37 - j * .15; s.box(.94, yy, 0, .16, .12, .1, "Beige", .01)
        for i in range(3): s.tube([(.95, yy + (i - 1) * .03, .07), (1.0, yy + (i - 1) * .03, .13), (1.03, yy + (i - 1) * .03 - .02, .06), (1.05, yy + (i - 1) * .03 - .04, .01)], .011, ["CableRed", "CableBlack", "CableYellow"][i], 6, 5)
    s.tube([(-.3, .3, .1), (-.2, .36, .13), (-.08, .36, .1), (-.03, .33, .03)], .018, "CableBlack", 8, 6)
    return [s.build("Card"), q.build("Guide")]

# ───── корпус сервера вокруг ─────
def case():
    s = Solid(); F = -.45; g = Solid(); s2 = Solid(); g2 = Solid() # второе — правый край: отъезжает, когда плат больше
    s.face([(-15, -9, F), (22, -9, F), (22, 11, F), (-15, 11, F)], "Floor", [(-15, -9), (22, -9), (22, 11), (-15, 11)])
    for y in (-2.86, 2.86): # рельсы под платами
        s.box(3.5, y, F, 35, .16, .1, "Rail", .02)
        for i in range(70): s.lathe(-13.75 + i * .5, y, [(.03, F + .1), (.03, F + .112), (.02, F + .118)], "Steel", 8)
    # пенал для лежащих модулей: резина в стальной рамке
    s.box(5, -3.72, F, 22.4, 1.5, .02, "Rubber", 0)
    for k in (-1, 1): s.box(5, -3.72 + k * .78, F, 22.7, .07, .08, "Rail", .012); s.box(5 + k * 11.32, -3.72, F, .07, 1.6, .08, "Rail", .012)
    # задняя стена: вентиляторы и полки с накопителями
    B = 6.4
    for i, x in enumerate((-8.6, -4.3, 0, 4.3, 8.6, 12.9)):
        s.box(x, B + .5, F, 4.1, .9, 4.1, "Rail", .06); old = s.at; s.at = Matrix.Translation((x, B + .04, F + 2.05)) @ Matrix.Rotation(math.pi / 2, 4, "X")
        s.lathe(0, 0, [(1.86, -.06), (1.86, .06), (1.7, .06), (1.7, -.05)], "Black", 48, cap=False); s.lathe(0, 0, [(1.7, -.05)], "Black", 48)
        for r in (.55, .85, 1.15, 1.45): s.lathe(0, 0, [(r - .02, .05), (r - .02, .08), (r + .02, .08), (r + .02, .05)], "Steel", 48, cap=False)
        for a in range(4): t = a * math.pi / 4 + .3; s.tube([(1.7 * math.cos(t), 1.7 * math.sin(t), .065), (0, 0, .07), (-1.7 * math.cos(t), -1.7 * math.sin(t), .065)], .02, "Steel", 6, 2)
        s.lathe(0, 0, [(.5, .0), (.5, .07), (.46, .09)], "Black", 32); s.at = old
    # боковые башни: блок питания слева, пластины памяти справа
    s.box(-9.4, 1.2, F, 3.6, 5.6, 2.1, "Rail", .06); s.box(-7.58, .2, F + .55, .02, 1.5, 1.0, "Black", 0)
    s.box(-8.6, -.4, F + 2.1, 1.5, 1.0, .006, "Parts", 0, "st_psu"); s.box(-10.1, -.4, F + 2.1, 1.1, .55, .006, "Parts", 0, "warn")
    for i in range(16): s.box(-9.4, 1.0 + i * .16, F + 2.1, 2.8, .06, .012, "Black", 0)
    for i in range(9):
        y = -1.4 + i * .62; s2.box(8.9, y, F, 3.2, .2, .3, "Black", .03); s2.box(8.9, y, F + .2, 2.9, .05, 1.25, "FR4", 0); s2.box(8.9, y, F + .45, 2.94, .13, 1.0, "Alu", .02)
        for k in range(5): g2.box(7.62 + k * .09, y, F + 1.45, .05, .05, .02, "LedAmber" if (i * 5 + k) % 7 == 0 else "LedBlue", 0)
    # радиаторы за платами
    for x, w in ((-5.6, 2.2), (5.5, 1.8)):
        s.box(x, 4.4, F, w, 1.7, .25, "Alu", .02); n = int(w / .11)
        for i in range(n): s.box(x + (i - (n - 1) / 2) * .11, 4.4, F + .25, .035, 1.7, .95, "Alu", .006)
        for j in (-.4, .4): s.tube([(x - w / 2 - .3, 4.4 + j, F + .15), (x - w / 2 - .15, 4.4 + j, F + .75), (x, 4.4 + j, F + .8), (x + w / 2 + .15, 4.4 + j, F + .75), (x + w / 2 + .3, 4.4 + j, F + .15)], .06, "Copper", 10, 8)
    # жгуты
    def loom(pts, n, r, spread, mats, s=s):
        for i in range(n):
            a = 2 * math.pi * i / max(n, 1); dx, dz = spread * math.cos(a) * R.uniform(.5, 1), spread * (math.sin(a) + 1) * R.uniform(.5, 1)
            s.tube([(x + dx + R.gauss(0, .03), y + dx + R.gauss(0, .03), z + dz) for x, y, z in pts], r, mats[i % len(mats)], 7, 7)
    loom([(-7.4, .4, F + .9), (-6.6, .5, F + .55), (-5.9, 1.8, F + .1), (-5.2, 3.1, F + .08), (-2, 3.55, F + .08), (1.2, 3.9, F + .08), (2.1, 4.7, F + .08), (3.0, 6.2, F + .3)], 9, .045, .13, ["CableBlack", "CableBlack", "CableRed", "CableBlack", "CableYellow"])
    loom([(-7.4, -.2, F + .8), (-6.5, -.6, F + .3), (-6.3, -2.4, F + .08), (-6.9, -4.6, F + .08), (-6.4, -7, F + .08)], 7, .05, .12, ["CableBlack", "CableBlue", "CableBlack"])
    loom([(7.3, 2.4, F + .3), (6.6, 1.6, F + .08), (6.3, -.6, F + .08), (6.7, -2.4, F + .08), (7.6, -4.4, F + .08), (7.2, -7.5, F + .08)], 8, .05, .13, ["CableBlack", "CableBlack", "CableBlue"], s2)
    for x, y in ((-3.6, 3.5), (-5.6, 2.5), (.6, 3.85), (6.33, .3), (6.5, -1.9), (-6.3, -2.2)): (s2 if x > 6 else s).box(x, y, F, .34, .34, .3, "Black", .05)
    # свет: полосы по краям рамы
    for x in (-5.95, 5.95): (s2 if x > 0 else s).box(x, 1.2, F, .16, 9.6, .12, "Rail", .02)
    g.box(-5.84, 1.2, F + .03, .03, 9.2, .05, "Strip", 0); g2.box(5.84, 1.2, F + .03, .03, 9.2, .05, "Strip", 0); g.box(3, 5.88, F + .05, 26, .03, .07, "Strip", 0); s.box(3, 5.95, F, 30, .12, .18, "Rail", .02)
    for i in range(26): g.box(-9 + i * .19 if i < 13 else 4 + i * .19, 5.94, F + 4.0 - .2, .07, .02, .04, "LedAmber" if i % 5 == 0 else "LedBlue", 0) if False else None
    return [s.build("Case"), g.build("Lights"), s2.build("Right"), g2.build("Right Lights")]

if __name__ == "__main__":
    P = json.load(open("out/parts.json"))
    for name, make, key in (("Board_work1", work1, "Board_work1"), ("Board_sealed", sealed, "Board_sealed"), ("Board_work2", work2, "Board_work2"), ("Module_drum", drum, "Card_drum"), ("Module_mechanic", mechanic, "Card_mechanic"), ("Module_mapper", mapper, "Card_mapper"), ("Module_chance", chance, "Card_chance"), ("Module_swap", swap, "Card_swap"), ("Module_rush", rush, "Card_rush"), ("Module_cure", cure, "Card_cure"), ("Module_partner", partner, "Card_partner"), ("Case", None, None)):
        if len(sys.argv) > 1 and name not in sys.argv[1:]: continue
        clear(); obs = case() if key is None else make(P[key]); export(f"out/{name}.fbx", obs); bpy.ops.wm.save_as_mainfile(filepath=f"/home/claude/base/out/{name}.blend")
        print(name, [o.name for o in obs], sum(len(o.data.polygons) for o in obs), "граней")
