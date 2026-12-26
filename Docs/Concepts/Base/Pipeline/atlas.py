"""Один лист на всю мелочь: верх чипов, банок, батарейка, наклейки. Клетки в CELL, доли листа."""
import math, random, numpy as np, cv2, cairocffi as cairo
from pcb import noise, FONT
N = 2048
CELL = {}
def cell(name, x, y, w, h): CELL[name] = (x / N, y / N, w / N, h / N)
for i in range(8): cell(f"chip{i}", (i % 8) * 256, 0, 256, 256)
cell("black", 8, 264, 48, 48); cell("steel", 72, 264, 48, 48)
for i in range(2): cell(f"can{i}", 256 + i * 256, 256, 256, 256)
cell("coil", 768, 256, 256, 256); cell("patch", 1024, 256, 256, 256); cell("hub", 1280, 256, 256, 256); cell("beige", 1540, 260, 200, 200); cell("lid", 0, 512, 512, 512); cell("coin", 512, 512, 512, 512); cell("lidold", 1024, 512, 512, 512); cell("lidburnt", 1536, 512, 512, 512)
for i, n in enumerate(["drum", "mechanic", "mapper"]): cell("st_" + n, 0, 1024 + i * 208, 920, 200)
cell("st_chance", 0, 1648, 1500, 200); cell("st_partner", 0, 1852, 1500, 192)
for i, n in enumerate(["swap", "rush"]): cell("st_" + n, 1508, 1648 + i * 100 , 460, 96)
cell("st_cure", 1508, 1852, 460, 96); cell("dial", 1500, 1290, 256, 256); cell("dip", 1500, 1040, 480, 200); cell("lens", 1770, 1290, 256, 256); cell("warn", 960, 1024, 512, 256); cell("st_psu", 960, 1290, 512, 340)

def main(folder):
    s = cairo.ImageSurface(cairo.FORMAT_RGB24, N, N); c = cairo.Context(s); m = cairo.ImageSurface(cairo.FORMAT_RGB24, N, N); k = cairo.Context(m)  # k: r металл, g гладкость
    rng = random.Random(4)
    def box(name, rgb, metal, smooth, inset=0):
        x, y, w, h = [v * N for v in CELL[name]]
        for ctx, col in ((c, rgb), (k, (metal, smooth, 0))): ctx.set_source_rgb(*col); ctx.rectangle(x - 4 + inset, y - 4 + inset, w + 8 - 2 * inset, h + 8 - 2 * inset); ctx.fill()
        return x, y, w, h
    def text(t, x, y, size, rgb, bold=False, align=0.0, smooth=None):
        for ctx, col in ((c, rgb), (k, (0, smooth, 0) if smooth is not None else None)):
            if col is None: continue
            ctx.select_font_face(FONT + (" Black" if bold else ""), 0, 0); ctx.set_font_size(size); e = ctx.text_extents(t); ctx.set_source_rgb(*col); ctx.move_to(x - e[4] * align, y); ctx.show_text(t)
    c.set_source_rgb(.03, .03, .034); c.paint(); k.set_source_rgb(0, .42, 0); k.paint()
    names = [("МОСТ", "КМ-07", "2791"), ("ТАКТ", "ГТ1801", "4 МГЦ"), ("ПИТ", "ШИМ-5", "К142"), ("ПАМЯТЬ", "РУ-512", "61А4"), ("КЛЮЧ", "ИРФ-9", "80А"), ("ШИНА", "АП-245", "07 26"), ("ДАТЧИК", "НМ-3", "1126"), ("ЯДРО", "ВМ-88", "1126")]
    for i, n in enumerate(names):
        x, y, w, h = box(f"chip{i}", (.036, .037, .041), 0, .38); ink = (.42, .42, .42)
        for j, t in enumerate(n): text(t, x + 128, y + 96 + j * 48, 44 if j == 0 else 34, ink, j == 0, .5, .3)
        for ctx, col in ((c, (.02, .02, .022)), (k, (0, .75, 0))): ctx.set_source_rgb(*col); ctx.new_path(); ctx.arc(x + 34, y + 34, 12, 0, 7); ctx.fill()
    box("black", (.03, .03, .034), 0, .4); box("steel", (.6, .6, .62), 1, .6); box("beige", (.72, .66, .55), 0, .35)
    for i in range(2):
        x, y, w, h = box(f"can{i}", (.72, .73, .75), 1, .62); cx, cy = x + 128, y + 128
        c.save(); c.new_path(); c.rectangle(x, y, 256, 256); c.clip(); c.set_source_rgb(*((.05, .05, .06) if i == 0 else (.09, .1, .22))); c.new_path(); c.arc(cx, cy, 118, 2.2, 4.1); c.close_path(); c.fill(); c.restore()
        text(["100", "470"][i], cx + 26, cy - 14, 44, (.08, .08, .1), True, .5); text(["16В", "25В"][i], cx + 26, cy + 34, 36, (.08, .08, .1), False, .5)
        for ctx, col in ((c, (.3, .3, .32)), (k, (1, .3, 0))):
            ctx.set_source_rgb(*col); ctx.set_line_width(5)
            for a in (0, math.pi / 2): ctx.move_to(cx - 95 * math.cos(a + .6), cy - 95 * math.sin(a + .6)); ctx.line_to(cx + 95 * math.cos(a + .6), cy + 95 * math.sin(a + .6)); ctx.stroke()
    x, y, w, h = box("coil", (.085, .085, .09), .2, .35); text("2R2", x + 128, y + 150, 80, (.6, .6, .6), True, .5)
    x, y, w, h = box("patch", (.72, .66, .55), 0, .35)
    for ctx, col in ((c, (.8, .79, .76)), (k, (1, .66, 0))):
        ctx.set_source_rgb(*col); ctx.move_to(x + 60, y + 36); ctx.line_to(x + 220, y + 36); ctx.line_to(x + 220, y + 196); ctx.line_to(x + 196, y + 220); ctx.line_to(x + 36, y + 220); ctx.line_to(x + 36, y + 60); ctx.close_path(); ctx.fill()
    for ctx, col in ((c, (.6, .56, .5)), (k, (1, .4, 0))): ctx.set_source_rgb(*col); ctx.new_path(); ctx.arc(x + 128, y + 158, 11, 0, 7); ctx.fill()
    x, y, w, h = box("hub", (.05, .05, .055), 0, .5); c.set_source_rgb(.62, .12, .1); c.new_path(); c.arc(x + 128, y + 128, 110, 0, 7); c.fill(); c.set_source_rgb(.85, .84, .8); c.new_path(); c.arc(x + 128, y + 128, 92, 0, 7); c.fill(); text("12В", x + 128, y + 122, 52, (.1, .1, .1), True, .5); text("0,3А", x + 128, y + 168, 40, (.1, .1, .1), False, .5)
    for name, col, sm in (("lid", (.66, .67, .69), .62), ("lidold", (.33, .33, .34), .38), ("lidburnt", (.2, .15, .12), .22)):
        x, y, w, h = box(name, col, 1 if name != "lidburnt" else .4, sm); e = tuple(v * .5 for v in col)
        text("ЯЧЕЙКА ПАМЯТИ", x + 256, y + 452, 44, e, True, .5, sm * .6); text("СЕРИЯ 0042", x + 256, y + 490, 28, e, False, .5, sm * .6)
    x, y, w, h = box("coin", (.74, .74, .75), 1, .7); cx, cy = x + 256, y + 256
    for r, v in ((250, .5), (236, .78)):
        c.set_source_rgb(v, v, v + .01); c.new_path(); c.arc(cx, cy, r, 0, 7); c.fill()
    text("+", cx, cy - 90, 150, (.4, .4, .41), True, .5, .45); text("КР2477", cx, cy + 20, 66, (.4, .4, .41), True, .5, .45); text("ЛИТИЙ  3В", cx, cy + 82, 46, (.4, .4, .41), False, .5, .45); text("НЕ ЗАРЯЖАТЬ", cx, cy + 134, 34, (.4, .4, .41), False, .5, .45)
    for n, t, sub in (("drum", "БАРАБАН", "МОД 01"), ("mechanic", "МЕХАНИК", "ПРГ 01"), ("mapper", "КАРТОГРАФ", "ПРГ 02"), ("chance", "ВТОРОЙ ШАНС", "МОД 02")):
        x, y, w, h = box("st_" + n, (.8, .79, .74), 0, .3); c.set_source_rgb(.07, .07, .08); c.rectangle(x, y, 26, h); c.fill()
        size = 150 if n != "mapper" else 128; text(t, x + 52, y + 100 + size * .36, size, (.06, .06, .07), True)
        c.select_font_face(FONT + " Black", 0, 0); c.set_font_size(size); at = x + 52 + c.text_extents(t)[4] + 34
        if x + w - at > 120:
            text(sub, at, y + 178, 34, (.1, .1, .1)); b = at
            while b < x + w - 24: q = rng.choice([4, 4, 7, 11]); c.rectangle(b, y + 24, q, 110); c.fill(); b += q + rng.choice([4, 6, 9])
    x, y, w, h = box("st_partner", (.8, .79, .74), 0, .3); c.set_source_rgb(.07, .07, .08); c.rectangle(x, y, 26, h); c.fill(); text("НАПАРНИК", x + 52, y + 96 + 54, 150, (.06, .06, .07), True)
    c.select_font_face(FONT + " Black", 0, 0); c.set_font_size(150); at = x + 52 + c.text_extents("НАПАРНИК")[4] + 40; text("МОД 06", at, y + 172, 34, (.1, .1, .1)); b = at
    while b < x + w - 24: q = rng.choice([4, 4, 7, 11]); c.rectangle(b, y + 24, q, 104); c.fill(); b += q + rng.choice([4, 6, 9])
    for n, t in (("swap", "ПЕРЕБРОС"), ("rush", "ФОРСАЖ"), ("cure", "АПТЕЧКА")):
        x, y, w, h = box("st_" + n, (.8, .79, .74), 0, .3); c.set_source_rgb(.07, .07, .08); c.rectangle(x, y, 13, h); c.fill(); text(t, x + 26, y + 50 + 25, 70, (.06, .06, .07), True)
    x, y, w, h = box("dial", (.07, .1, .2), 0, .45); cx, cy = x + 128, y + 128  # поворотный переключатель: цифры по кругу и стрелка
    for i in range(10): a = 2 * math.pi * i / 10 - math.pi / 2; text(str(i), cx + 100 * math.cos(a), cy + 100 * math.sin(a) + 11, 32, (.85, .85, .82), True, .5)
    for ctx, col in ((c, (.86, .85, .8)), (k, (0, .5, 0))): ctx.set_source_rgb(*col); ctx.new_path(); ctx.arc(cx, cy, 70, 0, 7); ctx.fill()
    c.set_source_rgb(.08, .08, .09); c.rectangle(cx - 60, cy - 10, 120, 20); c.fill(); c.move_to(cx + 66, cy); c.line_to(cx + 30, cy - 30); c.line_to(cx + 30, cy + 30); c.close_path(); c.fill()
    x, y, w, h = box("dip", (.55, .045, .04), 0, .5); text("ВКЛ", x + 14, y + 40, 32, (.9, .88, .84), True)
    for i in range(6): text(str(i + 1), x + 50 + i * 76, y + 188, 34, (.9, .88, .84), True, .5)
    x, y, w, h = box("lens", (.03, .03, .035), 0, .55); cx, cy = x + 128, y + 128; c.set_line_width(3)
    c.save(); c.translate(cx, cy)
    for i, ch in enumerate("ОБЪЕКТИВ  Ф2.8  24ММ  СЕРИЯ 0042  "): c.save(); c.rotate(i * 2 * math.pi / 34); text(ch, 0, -100, 24, (.75, .75, .72), False, .5); c.restore()
    c.restore()
    x, y, w, h = box("warn", (.82, .6, .08), 0, .35); c.set_source_rgb(.05, .05, .05)
    text("ВЫСОКОЕ", x + 256, y + 110, 84, (.05, .05, .05), True, .5); text("НАПРЯЖЕНИЕ", x + 256, y + 184, 58, (.05, .05, .05), True, .5)
    x, y, w, h = box("st_psu", (.75, .74, .7), 0, .3); text("БЛОК ПИТАНИЯ", x + 24, y + 70, 50, (.06, .06, .07), True)
    for i, t in enumerate(["ВХОД  380В 50ГЦ", "ВЫХОД  +12В 60А", "СЕРИЯ 0042  1126", "КЛАСС ЗАЩИТЫ 1"]): text(t, x + 24, y + 134 + i * 50, 38, (.1, .1, .1))
    get = lambda q: np.frombuffer(bytes(q.get_data()), np.uint8).reshape(N, q.get_stride() // 4, 4)[:, :N, :3].astype(np.float32) / 255
    s.flush(); m.flush(); rgb, mk = get(s), get(m); g = np.random.default_rng(3); fine, big = noise(N, N, 8, g, 3), noise(N, N, 180, g, 5)
    dirt = np.clip((big - .5) * 2.4, 0, 1)[..., None]; rgb = rgb * (.88 + .24 * fine[..., None]) * (1 - .25 * dirt)
    scr = cv2.GaussianBlur(g.random((N, N)).astype(np.float32), (0, 0), .6)
    ox, oy, ow, oh = [int(v * N) for v in CELL["lidburnt"]]; soot = np.clip((noise(oh, ow, 120, g, 5) - .34) * 3.2, 0, 1)[..., None]; rgb[oy:oy + oh, ox:ox + ow] *= 1 - .9 * soot; mk[oy:oy + oh, ox:ox + ow, 1:2] *= 1 - .7 * soot
    ox, oy, ow, oh = [int(v * N) for v in CELL["lidold"]]; dust = np.clip((noise(oh, ow, 90, g, 5) - .4) * 2.2, 0, 1)[..., None]; rgb[oy:oy + oh, ox:ox + ow] = rgb[oy:oy + oh, ox:ox + ow] * (1 - .5 * dust) + .5 * dust * np.array((.16, .18, .2)); mk[oy:oy + oh, ox:ox + ow] *= 1 - .6 * dust
    smooth = np.clip(mk[..., 1] * (.86 + .28 * fine) - .12 * dirt[..., 0], .04, .9)
    cv2.imwrite(f"{folder}/Parts_Base.png", (np.clip(rgb, 0, 1) * 255).astype(np.uint8))
    out = np.dstack([mk[..., 2], np.ones((N, N)), np.zeros((N, N)), smooth]); cv2.imwrite(f"{folder}/Parts_Mask.png", (out * 255).astype(np.uint8)[..., [2, 1, 0, 3]])
    # потёртость для голых материалов, стыкуется сама с собой
    T = 1024; g = np.random.default_rng(9)
    def loop(cell, o): q = noise(T * 2, T * 2, cell, g, o); r = np.linspace(0, 1, T)[None]; q = q[:T, :T] * r + q[:T, T:] * (1 - r); return q
    a = np.fft.ifft2(np.fft.fft2(g.standard_normal((T, T))) * (1 / (1 + (np.hypot(np.fft.fftfreq(T)[:, None], np.fft.fftfreq(T)[None]) * 60) ** 1.6))).real; a = (a - a.mean()) / a.std()
    b = np.fft.ifft2(np.fft.fft2(g.standard_normal((T, T))) * np.exp(-(np.fft.fftfreq(T)[None] * 3) ** 2 * 60 - (np.fft.fftfreq(T)[:, None] * 260) ** 2)).real; b = (b - b.mean()) / b.std()
    wear = np.clip(.62 + .1 * a + .05 * b, 0, 1).astype(np.float32); col = np.clip(.88 + .05 * a, .5, 1)
    cv2.imwrite(f"{folder}/Wear_Mask.png", (np.dstack([np.ones((T, T)), np.ones((T, T)), np.zeros((T, T)), wear]) * 255).astype(np.uint8)[..., [2, 1, 0, 3]])
    cv2.imwrite(f"{folder}/Wear_Base.png", (np.dstack([col] * 3) * 255).astype(np.uint8))
    # пол корпуса: крашеный металл с шестигранной перфорацией
    S = 1024; yy, xx = np.mgrid[0:S, 0:S].astype(np.float32); cw = S / 8; ch = S / 8 * 1; best = np.full((S, S), 1e9, np.float32)
    for j in range(-1, 10):
        for i in range(-1, 10):
            cx, cy = (i + .5 * (j % 2)) * cw, j * ch; dx, dy = np.abs(xx - cx), np.abs(yy - cy); best = np.minimum(best, np.maximum(dx, dx * .5 + dy * .866))
    hole = np.clip((cw * .36 - best) / 3 + .5, 0, 1); rim = np.exp(-((best - cw * .4) / 5) ** 2)
    w2 = cv2.resize(wear, (S, S)); paint = np.array((.075, .08, .09)); r3 = paint[None, None] * (1 - hole[..., None]) + .004 * hole[..., None]; r3 = r3 + (rim * np.clip((w2 - .62) * 7, 0, 1) * .35)[..., None]
    cv2.imwrite(f"{folder}/Floor_Base.png", (np.clip(r3 ** (1 / 1.6), 0, 1) * 255).astype(np.uint8)[..., ::-1])
    cv2.imwrite(f"{folder}/Floor_Mask.png", (np.dstack([.75 * (1 - hole), 1 - .95 * hole, hole * 0, np.clip(w2 * .8, 0, 1) * (1 - hole)]) * 255).astype(np.uint8)[..., [2, 1, 0, 3]])
    hh = cv2.GaussianBlur((-hole * 6 + rim * .8).astype(np.float32), (0, 0), 1.6); gx, gy = cv2.Sobel(hh, cv2.CV_32F, 1, 0) * .5, cv2.Sobel(hh, cv2.CV_32F, 0, 1) * .5; n = np.dstack([-gx, gy, np.ones_like(gx)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
    cv2.imwrite(f"{folder}/Floor_Normal.png", ((n * .5 + .5) * 255).astype(np.uint8)[..., ::-1])
if __name__ == "__main__": main("out")
