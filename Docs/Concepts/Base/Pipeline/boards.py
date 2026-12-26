"""Какие платы бывают и что на них стоит."""
from pcb import Board

def work1():
    o = [(-2.95, 1.7), (-2.5, 2.2), (-0.95, 2.2), (-0.85, 2.02), (0.35, 2.02), (0.45, 2.2), (2.25, 2.2), (2.95, 1.5), (2.95, -1.15), (2.6, -1.35), (2.6, -1.78), (2.25, -2.1),
         (1.1, -2.1), (1.05, -2.36), (-1.4, -2.36), (-1.45, -2.1), (-2.45, -2.1), (-2.95, -1.6), (-2.95, -0.62), (-2.78, -0.5), (-2.78, -0.24), (-2.95, -0.12)]
    b = Board("Board_work1", 5.9, 4.72, [(x, y) for x, y in o], holes=[(-2.72, 1.55, .075), (2.62, 1.5, .075), (2.36, -1.72, .075), (-2.62, -1.62, .075), (0.93, 1.72, .075)], slots=[(1.02, 0.55, .13, .8)], seed=7)
    A, B, C = b.socket("A", -2.05, .65, 1.1, 1.1), b.socket("B", -.2, .65, 1.1, 1.1), b.socket("C", 2.05, .65, 1.1, 1.1)
    D = b.socket("D", -.2, -1.2, 2.3, 1.1)
    g = [A, B, C, D]
    # каналы под дорожки соседства: их ставит игра, здесь только место
    b.block += [(-1.125, .65, .46, .34), (-.2, -.275, .34, .4)]; b.flat += [(-1.125, .65, .3, .26), (-.2, -.275, .26, .3)]
    # питание вверху: дроссели, ключи, банки
    for i in range(4): b.coil(-2.2 + i * .3, 1.97, .23)
    b.bank(-1.75, 1.7, 14)
    u1 = b.qfp(-.25, 1.71, .34, 14, 1); u2 = b.soic(.34, 1.74, .3, .2, 5, 5); u3 = b.soic(-.84, 1.74, .3, .2, 5, 6)
    for i in range(4): b.can(1.28 + i * .23, 2.0, .09, .24, i % 2)
    j1 = b.header(1.95, 1.67, 9, 2)
    b.can(.7, 1.62, .075, .2); b.can(.92, 1.42, .065, .17); b.can(.92, 1.24, .065, .17)
    b.bank(.92, .02, 4); u4 = b.qfp(1.7, -.56, .3, 11, 2); u5 = b.soic(2.6, -.62, .3, .2, 5, 7, 90)
    b.bank(-1.13, -.32, 5); b.bank(-2.35, -.3, 6); b.bank(2.2, -.34, 5); b.bank(1.32, -.98, 6, along="y", turn=0); b.bank(1.45, -1.97, 6); b.bank(-1.95, -1.98, 8); b.bank(-2.84, -1.05, 5, along="y", turn=0)
    edge = []
    for i in range(38):
        x = -1.32 + i * .0625
        if 15 <= i <= 16: continue
        edge.append((b.pad(x, -2.235, .042, .2, True), x, -2.15))
    S = b.side
    b.bus(S("A", "r"), S("B", "l"), 1, (.44, .86)); b.bus(S("B", "b"), [p for p in S("D", "t") if -.85 < p[1] < .45], 0, (-.42, .02)); b.bus(S("D", "b"), edge, 0)
    b.bus(S("C", "t"), [p for p in j1 if p[2] < 1.67], 0); b.bus(S("B", "t"), [p for p in u1 if p[2] < 1.52], 0)
    b.bus([p for p in S("D", "r") if p[2] > -1.2], [p for p in u4 if p[1] < 1.52], 1); b.bus(S("C", "b"), [p for p in u4 if p[2] > -.4], 0); b.bus(S("C", "r")[:8], u5[:8], 1)
    b.web([A, B, C, D, u1, u2, u3, u4, u5, j1, edge], .7, 2.6)
    b.text("A", -2.8, 1.36, .2, True); b.text("B", -.98, 1.4, .2, True); b.text("C", 1.2, 1.45, .2, True); b.text("D", 1.27, -.6, .2, True)
    b.text("РАБОЧАЯ 1", -2.72, -.56, .17, True, 0)
    b.text("РЕВ 1.3   НЕ ВСКРЫВАТЬ ПОД ТОКОМ", 1.25, -1.82, .055, align=0); b.text("ТОК +12", 2.52, 1.62, .06)
    b.silk.append(("box", 2.05, -1.1, .36, .16))
    return b

def work2():
    """Узкая и высокая: малый порт наверху, под ним два больших. Справа коридор для жителей."""
    o = [(-1.6, 2.65), (-.1, 2.65), (.0, 2.5), (.3, 2.5), (.4, 2.65), (1.35, 2.65), (1.85, 2.15), (1.85, 1.15), (1.7, 1.0), (1.7, .55), (1.85, .4), (1.85, -1.95), (1.6, -2.2), (1.6, -2.4), (1.35, -2.65),
         (-.2, -2.65), (-.3, -2.5), (-.75, -2.5), (-.85, -2.65), (-1.5, -2.65), (-1.85, -2.3), (-1.85, -1.05), (-1.72, -.95), (-1.72, -.75), (-1.85, -.65), (-1.85, .75), (-1.72, .85), (-1.72, 1.0), (-1.85, 1.1), (-1.85, 2.4)]
    b = Board("Board_work2", 3.7, 5.3, o, holes=[(-1.68, 2.45, .065), (1.42, 2.38, .07), (1.62, -2.0, .065), (-1.62, -2.42, .065)], slots=[(1.02, .8, .5, .11)], mask=(16, 68, 46), seed=11)
    E, F, G = b.socket("E", -.95, 1.65, 1.1, 1.1), b.socket("F", -.35, -.05, 2.3, 1.1), b.socket("G", -.35, -1.75, 2.3, 1.1)
    b.block += [(-.95, .8, .34, .24), (-.35, -.9, .34, .24)]; b.flat += [(-.95, .8, .26, .2), (-.35, -.9, .26, .2)]
    j1 = b.header(.82, 2.36, 7, 2); u1 = b.qfp(.32, 1.62, .4, 16, 7); u2 = b.soic(.12, 1.06, .3, .2, 5, 3); u3 = b.soic(1.52, -.35, .3, .2, 5, 5, 90)
    for i in range(3): b.coil(.02 + 0 * i, 2.3 - i * 0, .2) if i == 0 else None
    b.can(1.62, 1.72, .08, .2); b.can(1.62, 1.52, .08, .2, 1); b.can(1.62, 1.32, .08, .2)
    b.bank(.32, 2.03, 6); b.bank(1.0, 1.05, 5); b.bank(1.62, .1, 4, along="y", turn=0); b.bank(1.62, -.85, 6, along="y", turn=0); b.bank(1.3, -2.42, 5); b.bank(-1.45, .8, 4); b.bank(-1.3, -.9, 7); b.bank(.5, -.9, 8)
    S = b.side
    b.bus(S("E", "r"), [p for p in u1 if p[1] < .1], 1); b.bus(S("E", "b"), [p for p in S("F", "t") if p[1] < -.3], 0, (-1.16, -.74)); b.bus(S("F", "b"), S("G", "t"), 0, (-.56, -.14))
    b.bus([p for p in S("F", "t") if p[1] > -.2], u2, 0); b.bus([p for p in j1 if p[2] < 2.36], [p for p in u1 if p[2] > 1.8], 0); b.bus(S("F", "r")[:9], u3[:5], 1)
    b.web([E, F, G, j1, u1, u2, u3], .7, 2.8)
    b.text("E", -.2, 2.2, .2, True); b.text("F", 1.02, .52, .2, True); b.text("G", 1.02, -1.02, .2, True)
    b.text("РАБОЧАЯ 2", .02, 1.27, .13, True, 0) if False else b.text("РАБОЧАЯ 2", 1.36, -2.1, .17, True, 0, 90)
    b.text("РЕВ 2.0   НЕ ВСКРЫВАТЬ ПОД ТОКОМ", -1.4, -2.56, .055, align=0); b.text("ТОК +12", 1.28, 2.2, .055)
    return b

def sealed():
    o = [(-1.65, 1.9), (-1.4, 2.2), (.1, 2.2), (.18, 2.02), (.62, 2.02), (.7, 2.2), (1.1, 2.2), (1.65, 1.65), (1.65, .32), (1.5, .2), (1.5, -.14), (1.65, -.26), (1.65, -2.2), (.34, -2.2), (.22, -2.06), (-.62, -2.06), (-.74, -2.2), (-1.3, -2.2), (-1.65, -1.85), (-1.65, -.62), (-1.48, -.5), (-1.48, .02), (-1.65, .14)]
    b = Board("Board_sealed", 3.3, 4.4, o, holes=[(-1.42, 1.72, .07), (1.32, 1.68, .07), (1.46, -2.02, .065), (-1.3, -2.0, .065)], mask=(14, 58, 38), seed=21, silk=(196, 194, 178))
    g = []
    for i, (x, y) in enumerate([(-.7, .85), (.7, .85), (-.7, -.3), (.7, -.3), (-.7, -1.45), (.7, -1.45)]):
        b.flat.append((x, y, 1.02, 1.02)); b.block.append((x, y, .9, .9)); ends = []
        for s in (-1, 1):
            for k in range(13):
                o_ = (k - 6) * .064
                ends.append((b.pad(x + s * .5, y + o_, .09, .034), x + s * .5, y + o_)); ends.append((b.pad(x + o_, y + s * .5, .034, .09), x + o_, y + s * .5))
        g.append(ends)
    g.append(b.qfp(-.62, 1.74, .3, 11, 3)); g.append(b.soic(-.05, 1.72, .3, .2, 5, 5)); g.append(b.soic(.72, 1.7, .3, .2, 5, 6))
    b.can(-1.1, 1.85, .075, .18); b.can(-1.1, 1.62, .075, .18); b.bank(0, .85, 6, along="y", turn=0); b.bank(0, -.3, 6, along="y", turn=0); b.bank(0, -1.45, 6, along="y", turn=0)
    b.bank(.3, 1.5, 5)
    b.web(g, .8, 3.2)
    b.text("ЗАПАЯННАЯ", -.2, -2.0, .001)
    b.burns = [(-.55, .85, .62, 1.0), (-.95, .35, .3, .55)]
    return b

def card(name, large, seed):
    w = 2.24 if large else 1.04; h = 1.04; x, y = w / 2, h / 2
    o = [(-x, y - .06), (-x + .06, y), (x - .06, y), (x, y - .06), (x, -y + .05), (x - .05, -y), (-x + .05, -y), (-x, -y + .05)]
    b = Board(name, w, h, o, mask=(20, 23, 28), seed=seed, silk=(214, 214, 208))
    for s in (-1, 1):
        for i in range(int((w - .2) / .05)):
            b.pad(-w / 2 + .125 + i * .05, s * (h / 2 - .035), .034, .07, True)
    return b

def cards():
    """Модули: внизу полоса под наклейку, остальное под железо."""
    def fingers(b): return [(p[5], p[0], p[1]) for p in b.pads if p[4]]
    r = []
    b = card("Card_drum", False, 31); b.block += [(0, .13, .72, .66), (0, -.34, .92, .2)]; f = fingers(b)
    b.bank(-.42, -.12, 3, along="y", turn=0); b.bank(.42, -.12, 3, along="y", turn=0); b.bank(-.42, .38, 2, along="y", turn=0); b.bank(.42, .38, 2, along="y", turn=0); b.web([f[:19], f[19:]], .5, 3); r.append(b)
    b = card("Card_mechanic", False, 32); b.block += [(-.14, .13, .64, .64), (0, -.34, .92, .2)]; f = fingers(b); g = [f, b.soic(.36, .3, .22, .13, 4, 6, 90)]; b.bank(.36, -.03, 3, along="y", turn=0); b.web(g, .9, 2); r.append(b)
    b = card("Card_mapper", False, 33); b.block += [(-.12, .13, .62, .62), (0, -.34, .92, .2)]; f = fingers(b); g = [f, b.soic(.36, -.04, .22, .13, 4, 7, 90)]; b.web(g, .9, 2); r.append(b)
    b = card("Card_chance", True, 34); b.block += [(-.66, .12, .8, .74), (.7, .12, .7, .7), (0, -.34, 1.5, .2)]; f = fingers(b); g = [f, b.qfp(.02, .16, .28, 10, 4)]; b.bank(.02, -.14, 5); b.web(g, .9, 2); r.append(b)
    b = card("Card_swap", False, 35); b.block += [(-.2, .25, .4, .34), (.24, .25, .4, .34), (.0, -.08, .7, .26), (0, -.34, .92, .2)]; f = fingers(b); b.bank(-.44, -.08, 2, along="y", turn=0); b.bank(.44, -.08, 2, along="y", turn=0); b.web([f[:19], f[19:]], .6, 3); r.append(b)
    b = card("Card_rush", False, 36); b.block += [(0, .13, .8, .66), (0, -.34, .92, .2)]; f = fingers(b); b.web([f[:19], f[19:]], .6, 3); r.append(b)
    b = card("Card_cure", False, 37); b.block += [(-.14, .13, .66, .66), (0, -.34, .92, .2)]; f = fingers(b); g = [f, b.soic(.38, .3, .22, .13, 4, 2, 90)]; b.bank(.38, -.03, 3, along="y", turn=0); b.web(g, .9, 2); r.append(b)
    b = card("Card_partner", True, 38); b.block += [(-.62, .13, .74, .74), (.62, .24, .3, .4), (.92, .1, .24, .5), (0, -.34, 1.5, .2)]; f = fingers(b); g = [f, b.qfp(.12, .17, .32, 12, 7), b.soic(.62, -.08, .3, .16, 5, 6)]; b.bank(-.12, -.13, 4); b.bank(-.15, .33, 3, along="y", turn=0); b.web(g, .9, 2); r.append(b)
    return r

if __name__ == "__main__":
    import json, time
    parts = {}
    import sys
    if len(sys.argv) > 1: parts = json.load(open("out/parts.json"))
    for b in [b for b in ([] if len(sys.argv) > 1 else [work1(), sealed()]) + [work2()] + cards() if len(sys.argv) < 2 or b.name in sys.argv[1:]]:
        t = time.time(); b.route(); b.paint("out", .5 if "sealed" in b.name else .08 if "Card" in b.name else .22); print("  ", round(time.time() - t, 1), "с", b.W, b.H)
        parts[b.name] = dict(w=b.W / 480, h=b.H / 480, outline=b.outline, holes=b.holes, slots=b.slots, parts=b.parts)
    json.dump(parts, open("out/parts.json", "w"))
