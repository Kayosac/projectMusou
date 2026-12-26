"""Рисует плату: разводка, маска, площадки, шелкография. Единицы — метры сцены базы, начало в середине платы, y вглубь.
Итог: <имя>_Base.png, _Mask.png (металл, затенение, 0, гладкость), _Normal.png и список деталей для parts.py."""
import math, random, subprocess, json
import numpy as np, cv2, cairocffi as cairo

PX = 480          # точек на метр сцены
GRID = 0.025      # шаг разводки
FONT = "Chiron Sung HK"

def noise(h, w, cell, rng, octaves=4):
    out = np.zeros((h, w), np.float32); amp = 1.0; total = 0
    for _ in range(octaves):
        c = max(int(cell), 2)
        small = rng.random((h // c + 3, w // c + 3)).astype(np.float32)
        big = cv2.resize(small, ((w // c + 3) * c, (h // c + 3) * c), interpolation=cv2.INTER_CUBIC)[:h, :w]
        out += big * amp; total += amp; amp *= 0.5; cell /= 2
    return out / total

class Board:
    def __init__(self, name, w, h, outline, holes=(), slots=(), mask=(18, 74, 44), seed=1, silk=(226, 226, 214)):
        self.name, self.w, self.h, self.outline, self.holes, self.slots = name, w, h, outline, list(holes), list(slots)
        self.W, self.H = int(math.ceil(w * PX / 4) * 4), int(math.ceil(h * PX / 4) * 4)
        self.rng = random.Random(seed); self.np = np.random.default_rng(seed)
        self.maskc, self.silkc = mask, silk
        self.pads, self.silk, self.parts, self.traces, self.vias, self.nets = [], [], [], [], [], []
        self.block, self.flat = [], []        # где дорожкам нельзя; где не лить полигон
        self.net = 0; self.count = {}; self.burns = []
        self.ends = {}

    # ───── описание ─────
    def label(self, letter):
        self.count[letter] = self.count.get(letter, 0) + 1
        return letter + str(self.count[letter])

    def pad(self, x, y, w, h, gold=False, net=None, round_=False):
        if net is None: self.net += 1; net = self.net
        self.pads.append((x, y, w, h, gold, net, round_)); return net

    def text(self, s, x, y, size, bold=False, align=0.5, turn=0):
        self.silk.append(("text", s, x, y, size, bold, align, turn))

    def frame(self, x, y, w, h, notch=True):
        self.silk.append(("rect", x, y, w, h, notch))

    def add(self, kind, x, y, turn=0, **k):
        self.parts.append(dict(kind=kind, x=x, y=y, turn=turn, **k))

    def small(self, x, y, turn=0, kind=None, size=1.0):
        """Мелочь на две площадки: конденсатор, резистор."""
        kind = kind or self.rng.choice(["cap", "cap", "res"])
        L, W = 0.085 * size, 0.045 * size
        dx, dy = (L * 0.5, 0) if turn % 180 == 0 else (0, L * 0.5)
        pw, ph = (0.038 * size, W * 1.15) if turn % 180 == 0 else (W * 1.15, 0.038 * size)
        nets = [self.pad(x - dx, y - dy, pw, ph), self.pad(x + dx, y + dy, pw, ph)]
        self.add(kind, x, y, turn, L=L, W=W)
        if self.rng.random() < 0.45:
            self.text(self.label("C" if kind == "cap" else "R"), x + (0 if turn % 180 == 0 else W + 0.03), y + (W + 0.012 if turn % 180 == 0 else 0), 0.045)
        return nets

    def bank(self, x, y, n, step=0.075, along="x", turn=90, kind=None):
        out = []
        for i in range(n):
            o = (i - (n - 1) / 2) * step
            out += self.small(x + (o if along == "x" else 0), y + (0 if along == "x" else o), turn, kind)
        return out

    def qfp(self, x, y, size, legs, text=0, h=0.055, ring=True):
        nets = []; step = size * 0.86 / (legs - 1)
        for side in range(4):
            for i in range(legs):
                o = (i - (legs - 1) / 2) * step; r = size / 2 + 0.05
                px, py = [(o, -r), (r, o), (o, r), (-r, o)][side]
                pw, ph = (step * 0.55, 0.085) if side % 2 == 0 else (0.085, step * 0.55)
                nets.append((self.pad(x + px, y + py, pw, ph), x + px, y + py))
        self.block.append((x, y, size * 0.96, size * 0.96))
        self.frame(x, y, size + 0.24, size + 0.24); self.text(self.label("U"), x - size / 2 - 0.02, y + size / 2 + 0.135, 0.06, align=0)
        self.add("qfp", x, y, 0, size=size, legs=legs, step=step, h=h, text=text)
        if ring:
            for k in range(4):
                a = [(0, -1), (1, 0), (0, 1), (-1, 0)][k]
        return nets

    def bga(self, x, y, w, h, text=0, z=0.06, balls=None):
        nets = []; step = 0.06
        for s in (-1, 1):
            for i in range(int(w / step) - 1):
                px = x - w / 2 + step * (i + 1); nets.append((self.pad(px, y + s * (h / 2 + 0.02), 0.028, 0.028, True, round_=True), px, y + s * (h / 2 + 0.02)))
            for i in range(int(h / step) - 1):
                py = y - h / 2 + step * (i + 1); nets.append((self.pad(x + s * (w / 2 + 0.02), py, 0.028, 0.028, True, round_=True), x + s * (w / 2 + 0.02), py))
        self.block.append((x, y, w * 0.98, h * 0.98))
        self.frame(x, y, w + 0.12, h + 0.12); self.text(self.label("U"), x - w / 2, y + h / 2 + 0.08, 0.06, align=0)
        self.add("bga", x, y, 0, w=w, d=h, h=z, text=text)
        return nets

    def soic(self, x, y, w, h, legs, text=0, turn=0):
        nets = []; step = w * 0.84 / (legs - 1)
        for s in (-1, 1):
            for i in range(legs):
                o = (i - (legs - 1) / 2) * step; r = h / 2 + 0.035
                px, py, pw, ph = (o, s * r, step * 0.55, 0.075) if turn == 0 else (s * r, o, 0.075, step * 0.55)
                nets.append((self.pad(x + px, y + py, pw, ph), x + px, y + py))
        self.block.append((x, y, w, h * 0.9) if turn == 0 else (x, y, h * 0.9, w))
        self.text(self.label("U"), x + (0 if turn == 0 else h / 2 + 0.12), y + (h / 2 + 0.11 if turn == 0 else 0), 0.055)
        self.add("soic", x, y, turn, w=w, d=h, legs=legs, step=step, h=0.05, text=text)
        return nets

    def can(self, x, y, r, h, text=0):
        """Электролит, стоит."""
        n = [self.pad(x - r * 0.45, y, r * 0.4, r * 0.32), self.pad(x + r * 0.45, y, r * 0.4, r * 0.32)]
        self.block.append((x, y, r * 1.2, r * 1.2))
        self.silk.append(("ring", x, y, r + 0.02)); self.add("can", x, y, self.rng.choice([0, 90, 180, 270]), r=r, h=h, text=text)
        return n

    def coil(self, x, y, s):
        n = [self.pad(x - s * 0.42, y, s * 0.2, s * 0.8), self.pad(x + s * 0.42, y, s * 0.2, s * 0.8)]
        self.block.append((x, y, s, s)); self.frame(x, y, s + 0.06, s + 0.06, False); self.add("coil", x, y, 0, s=s); return n

    def header(self, x, y, nx, ny, step=0.09, shroud=True, turn=0):
        out = []
        if turn: nx, ny = ny, nx
        for i in range(nx):
            for j in range(ny):
                px, py = x + (i - (nx - 1) / 2) * step, y + (j - (ny - 1) / 2) * step
                out.append((self.pad(px, py, 0.052, 0.052, True, round_=i + j > 0), px, py))
        self.frame(x, y, nx * step + 0.09, ny * step + 0.09, True)
        self.text(self.label("J"), x - nx * step / 2 - 0.02, y + ny * step / 2 + 0.09, 0.065, align=0)
        self.add("header", x, y, 0, nx=nx, ny=ny, step=step, shroud=shroud); return out

    def socket(self, name, x, y, w, h):
        """Гнездо под модуль: поле золотых контактов и посадочное место рамки."""
        self.flat.append((x, y, w + 0.3, h + 0.3)); self.block.append((x, y, w + 0.12, h + 0.12))
        step = 0.052
        for i in range(int((w - 0.12) / step)):
            for j in range(int((h - 0.12) / step)):
                px = x - (int((w - 0.12) / step) - 1) * step / 2 + i * step; py = y - (int((h - 0.12) / step) - 1) * step / 2 + j * step
                if abs(px - x) < w * 0.2 and abs(py - y) < h * 0.2: continue
                self.pads.append((px, py, 0.034, 0.034, True, -2, True))
        out = []; step = 0.06
        for s in (-1, 1):
            for i in range(int(w / step)):
                px = x - w / 2 + step * (i + 0.5); out.append((self.pad(px, y + s * (h / 2 + 0.21), 0.026, 0.07, True), px, y + s * (h / 2 + 0.21)))
            for i in range(int(h / step)):
                py = y - h / 2 + step * (i + 0.5); out.append((self.pad(x + s * (w / 2 + 0.21), py, 0.07, 0.026, True), x + s * (w / 2 + 0.21), py))
        self.ends[name] = out
        return out

    # ───── разводка ─────
    def connect(self, a, b): self.nets.append((a, b))

    def web(self, groups, share=0.8, far=9.0):
        """Соединяет ножки разных деталей: ближние с ближними, пучками."""
        ends = [(g, p) for g, group in enumerate(groups) for p in group]
        self.rng.shuffle(ends); used = set(getattr(self, 'busy', set()))
        for g, p in ends:
            if p[0] in used or self.rng.random() > share: continue
            best, score = None, far
            for k, q in ends:
                if k == g or q[0] in used: continue
                d = math.hypot(p[1] - q[1], p[2] - q[2]) * (0.75 + 0.5 * self.rng.random())
                if d < score: best, score = q, d
            if best: used |= {p[0], best[0]}; self.nets.append((p, best))

    def bus(self, a, b, axis, skip=None):
        """Шина: ножки двух деталей по порядку, без перехлёстов. axis 0 — ряды идут по x, 1 — по y."""
        a, b = sorted(a, key=lambda p: p[1 + axis]), sorted(b, key=lambda p: p[1 + axis]); n = min(len(a), len(b))
        pick = lambda l: [l[int((i + 0.5) * len(l) / n)] for i in range(n)]
        for p, q in zip(pick(a), pick(b)):
            if skip and skip[0] < p[1 + axis] < skip[1]: continue
            self.nets.append((p, q)); self.busy = getattr(self, "busy", set()) | {p[0], q[0]}

    def side(self, name, way):
        x = [p[1] for p in self.ends[name]]; y = [p[2] for p in self.ends[name]]
        return [p for p in self.ends[name] if {"l": p[1] == min(x), "r": p[1] == max(x), "b": p[2] == min(y), "t": p[2] == max(y)}[way]]

    def cell(self, x, y): return int(round((x + self.w / 2) / GRID)), int(round((y + self.h / 2) / GRID))

    def route(self):
        gw, gh = int(self.w / GRID) + 2, int(self.h / GRID) + 2
        poly = np.array([[self.cell(*p) for p in self.outline]], np.int32)
        inside = np.zeros((gh, gw), np.uint8); cv2.fillPoly(inside, poly, 1); inside = cv2.erode(inside, np.ones((5, 5)))
        g = np.where(inside > 0, 0, -1).astype(np.int32)
        def rect(x, y, w, h, v, grow=0):
            x0, y0 = self.cell(x - w / 2 - grow, y - h / 2 - grow); x1, y1 = self.cell(x + w / 2 + grow, y + h / 2 + grow)
            g[max(y0, 0):y1 + 1, max(x0, 0):x1 + 1] = v
        for x, y, r in self.holes: rect(x, y, r * 2, r * 2, -1, 0.09)
        for x, y, w, h in self.slots: rect(x, y, w, h, -1, 0.07)
        for b in self.block: rect(*b, -1)
        for x, y, w, h, gold, net, _ in self.pads: rect(x, y, w, h, net if net > 0 else -1)
        where = {}
        for x, y, w, h, gold, net, _ in self.pads: where[net] = self.cell(x, y)
        order = sorted(self.nets, key=lambda n: math.hypot(n[0][1] - n[1][1], n[0][2] - n[1][2]))
        text = [f"{gw} {gh} {len(order)}", " ".join(map(str, g.ravel()))]
        # обе площадки цепи получают один номер
        flat = g.ravel().copy(); 
        remap = {}
        for a, b in order: remap[b[0]] = a[0]
        m = np.arange(flat.max() + 1)
        for k, v in remap.items(): m[k] = v
        flat = np.where(flat > 0, m[np.clip(flat, 0, None)], flat); text[1] = " ".join(map(str, flat))
        for a, b in order:
            x0, y0 = where[a[0]]; x1, y1 = where[b[0]]
            text.append(f"{x0} {y0} {x1} {y1} {a[0]} 260000")
        got = subprocess.run(["./route"], input="\n".join(text), capture_output=True, text=True).stdout.strip().split("\n")
        ok = 0
        for (a, b), line in zip(order, got):
            v = list(map(int, line.split()))
            if v[0] == 0:
                for p in (a, b): self.stub(p, flat.reshape(gh, gw))
                continue
            ok += 1
            pts = [(v[1 + 2 * i] * GRID - self.w / 2, v[2 + 2 * i] * GRID - self.h / 2) for i in range(v[0])]
            for x, y in pts:
                cx, cy = self.cell(x, y); flat.reshape(gh, gw)[cy, cx] = a[0]
            slim = [pts[0]]
            for i in range(1, len(pts) - 1):
                d0 = (round(pts[i][0] - pts[i - 1][0], 4), round(pts[i][1] - pts[i - 1][1], 4)); d1 = (round(pts[i + 1][0] - pts[i][0], 4), round(pts[i + 1][1] - pts[i][1], 4))
                if d0 != d1: slim.append(pts[i])
            slim.append(pts[-1]); self.traces.append((slim, 0.0125))
        used = {p[0] for n in self.nets for p in n}
        grid = flat.reshape(gh, gw)
        for x, y, w, h, gold, net, _ in self.pads:
            if net > 0 and net not in used and self.rng.random() < 0.6: self.stub((net, x, y), grid)
        # сшивка полигона переходными
        for _ in range(int(self.w * self.h * 26)):
            x, y = self.rng.uniform(-self.w / 2, self.w / 2), self.rng.uniform(-self.h / 2, self.h / 2); cx, cy = self.cell(x, y)
            if 1 < cx < gw - 2 and 1 < cy < gh - 2 and (grid[cy - 1:cy + 2, cx - 1:cx + 2] == 0).all(): self.vias.append((x, y)); grid[cy, cx] = -1
        print(self.name, "сетей", len(order), "развёл", ok, "переходных", len(self.vias), "деталей", len(self.parts))

    def stub(self, p, grid):
        """Короткий хвост до переходного: дальше дорожка ушла на внутренний слой."""
        cx, cy = self.cell(p[1], p[2]); ways = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1)]; self.rng.shuffle(ways)
        for n in (self.rng.randint(3, 6), 3, 2):
            for dx, dy in ways:
                free = True
                for k in range(1, n + 1):
                    x, y = cx + dx * k, cy + dy * k
                    if not (0 < y < grid.shape[0] - 1 and 0 < x < grid.shape[1] - 1) or (grid[y, x] not in (0, p[0])): free = False; break
                if not free or grid[cy + dy * n, cx + dx * n] != 0: continue
                for k in range(1, n + 1): grid[cy + dy * k, cx + dx * k] = p[0]
                end = ((cx + dx * n) * GRID - self.w / 2, (cy + dy * n) * GRID - self.h / 2)
                self.traces.append(([(p[1], p[2]), end], 0.0125)); self.vias.append(end); return

    # ───── рисунок ─────
    def sheet(self, draw):
        s = cairo.ImageSurface(cairo.FORMAT_A8, self.W, self.H); c = cairo.Context(s)
        c.translate(self.W / 2, self.H / 2); c.scale(PX, -PX); draw(c); s.flush()
        a = np.frombuffer(bytes(s.get_data()), np.uint8).reshape(self.H, s.get_stride())[:, :self.W]
        return a.astype(np.float32) / 255

    def paint(self, folder, age=0.25):
        W, H = self.W, self.H
        def shape(c):
            c.move_to(*self.outline[0]); [c.line_to(*p) for p in self.outline[1:]]; c.close_path()
        def lines(c, grow=0):
            c.set_line_cap(cairo.LINE_CAP_ROUND); c.set_line_join(cairo.LINE_JOIN_ROUND)
            for pts, w in self.traces:
                c.set_line_width(w + grow); c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.stroke()
        def pads(c, grow=0, gold=None):
            for x, y, w, h, au, net, rnd in self.pads:
                if gold is not None and au != gold: continue
                if rnd: c.arc(x, y, max(w, h) / 2 + grow, 0, 7); c.fill()
                else: c.rectangle(x - w / 2 - grow, y - h / 2 - grow, w + 2 * grow, h + 2 * grow); c.fill()
        def vias(c, r):
            for x, y in self.vias: c.arc(x, y, r, 0, 7); c.fill()
        def rings(c):
            for x, y, r in self.holes: c.arc(x, y, r + 0.05, 0, 7); c.fill()
        def pour(c):
            c.set_line_width(0.1); shape(c); c.fill_preserve(); c.set_operator(cairo.OPERATOR_CLEAR); c.stroke()
            for x, y, w, h in self.flat: c.rectangle(x - w / 2, y - h / 2, w, h); c.fill()
            for x, y, w, h in self.slots: c.rectangle(x - w / 2 - .05, y - h / 2 - .05, w + .1, h + .1); c.fill()
            lines(c, 0.03); pads(c, 0.022); vias(c, 0.012) ; c.set_operator(cairo.OPERATOR_OVER)
        def silk(c):
            c.set_line_width(0.011)
            for s in self.silk:
                if s[0] == "rect":
                    _, x, y, w, h, notch = s; c.new_path(); c.rectangle(x - w / 2, y - h / 2, w, h); c.stroke()
                    if notch: c.new_path(); c.arc(x - w / 2 - 0.035, y + h / 2 - 0.03, 0.016, 0, 7); c.fill()
                elif s[0] == "ring":
                    _, x, y, r = s; c.new_path(); c.arc(x, y, r, 0, 7); c.stroke(); c.new_path(); c.arc(x, y, r, 0.6, 2.5); c.close_path(); c.fill()
                elif s[0] == "box": _, x, y, w, h = s; c.rectangle(x - w / 2, y - h / 2, w, h); c.fill()
                elif s[0] == "line": _, pts, w = s; c.set_line_width(w); c.move_to(*pts[0]); [c.line_to(*p) for p in pts[1:]]; c.stroke(); c.set_line_width(0.011)
                elif s[0] == "text":
                    _, t, x, y, size, bold, align, turn = s
                    c.save(); c.select_font_face(FONT + (" Black" if bold else ""), 0, 0); c.set_font_matrix(cairo.Matrix(size, 0, 0, -size)); e = c.text_extents(t)
                    c.translate(x, y); c.rotate(math.radians(turn)); c.move_to(-e[4] * align - 0, -size * 0.35); c.show_text(t); c.restore(); c.new_path()
        P, T = self.sheet(pour), self.sheet(lines)
        gold, tin = self.sheet(lambda c: (pads(c, 0, True), rings(c))), self.sheet(lambda c: pads(c, 0, False))
        V, Vh = self.sheet(lambda c: vias(c, 0.0135)), self.sheet(lambda c: vias(c, 0.006))
        clear = self.sheet(lambda c: pads(c, 0.008))
        bare = np.clip(gold + tin, 0, 1); S = self.sheet(silk) * (1 - np.clip(clear, 0, 1))
        big, fine = noise(H, W, 260, self.np, 5), noise(H, W, 6, self.np, 2)
        weave = 0.5 + 0.25 * np.sin(np.arange(W) * 0.9)[None, :] + 0.25 * np.sin(np.arange(H) * 0.9)[:, None]
        base = np.array(self.maskc, np.float32)
        gap, plane, line = base * 0.62, base * 1.0 + 2, base * 1.32 + 6
        rgb = gap[None, None] * (0.9 + 0.2 * weave[..., None].astype(np.float32))
        rgb = rgb * (1 - P[..., None]) + plane * P[..., None]
        rgb = rgb * (1 - T[..., None]) + line * T[..., None]
        rgb = rgb * (1 - 0.6 * V[..., None]) + line * 1.1 * 0.6 * V[..., None]; rgb *= 1 - 0.75 * Vh[..., None]
        s = S * (0.86 + 0.14 * fine); rgb = rgb * (1 - s[..., None]) + np.array(self.silkc, np.float32) * s[..., None]
        rgb = rgb * (1 - gold[..., None]) + np.array((236, 190, 92), np.float32) * gold[..., None]
        rgb = rgb * (1 - tin[..., None]) + np.array((205, 206, 208), np.float32) * tin[..., None]
        metal = bare.copy(); smooth = 0.74 - 0.1 * (1 - P) - 0.34 * S + 0.04 * T
        smooth = smooth * (1 - bare) + (0.62 + 0.18 * fine) * bare
        # тень под деталями
        foot = np.zeros((H, W), np.float32)
        for x, y, w, h in self.block:
            a, b = int((x - w / 2 + self.w / 2) * PX), int((self.h / 2 - y - h / 2) * PX); foot[max(b, 0):int(b + h * PX), max(a, 0):int(a + w * PX)] = 1
        ao = 1 - 0.55 * cv2.GaussianBlur(foot, (0, 0), 14)
        # пыль и возраст
        dust = np.clip((big - 0.5 + age * 0.55) * 2.2, 0, 1) * (0.55 + 0.45 * fine) * age * 1.6
        dust = np.clip(dust + age * 0.5 * cv2.GaussianBlur(foot, (0, 0), 22), 0, 0.75)
        rgb = rgb * (1 - dust[..., None] * 0.55) + np.array((74, 70, 62), np.float32) * dust[..., None] * 0.55
        smooth *= 1 - 0.55 * dust; metal *= 1 - 0.5 * dust
        height = 0.9 * P + 1.35 * T + 1.1 * bare + 0.35 * S + 0.9 * V - 1.6 * Vh + 0.1 * weave + 0.12 * fine
        for x, y, r, power in self.burns:
            yy, xx = np.mgrid[0:H, 0:W]; d = np.hypot((xx - W / 2) / PX - x, (H / 2 - yy) / PX - y) / r + (big - 0.5) * 1.1 + (fine - .5) * 0.25
            k = np.clip(1.25 - d, 0, 1) * power; rim = np.clip(1 - np.abs(d - 1.0) * 3, 0, 1) * power
            rgb = rgb * (1 - 0.95 * k[..., None]) + np.array((9, 8, 7)) * 0.95 * k[..., None]
            rgb = rgb * (1 - 0.5 * rim[..., None]) + np.array((66, 44, 22)) * 0.5 * rim[..., None]
            smooth = smooth * (1 - 0.8 * k) + 0.12 * 0.8 * k; metal *= 1 - 0.9 * k; height += k * (fine * 3 + noise(H, W, 24, self.np, 3) * 3)
        height = cv2.GaussianBlur(height.astype(np.float32), (0, 0), 0.8)
        gx, gy = cv2.Sobel(height, cv2.CV_32F, 1, 0, ksize=3) * 0.16, cv2.Sobel(height, cv2.CV_32F, 0, 1, ksize=3) * 0.16
        n = np.dstack([-gx, gy, np.ones_like(gx)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
        out = f"{folder}/{self.name}"
        cv2.imwrite(out + "_Base.png", np.clip(rgb, 0, 255).astype(np.uint8)[..., ::-1])
        m = np.dstack([metal, ao, np.zeros_like(ao), np.clip(smooth, 0.05, 0.92)]); cv2.imwrite(out + "_Mask.png", (np.clip(m, 0, 1) * 255).astype(np.uint8)[..., [2, 1, 0, 3]])
        cv2.imwrite(out + "_Normal.png", ((n * 0.5 + 0.5) * 255).astype(np.uint8)[..., ::-1])
