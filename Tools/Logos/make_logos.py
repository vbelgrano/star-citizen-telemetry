"""Genera los logos de SC Telemetry en PNG sin dependencias (SDF + antialias). Diseño en espacio 1024x1024."""
import math, os, struct, sys, zlib

BG = (8, 12, 18); PANEL = (16, 23, 32); PANEL2 = (22, 31, 43); LINE = (38, 52, 68)
TEXT = (214, 226, 238); MUTED = (120, 140, 160); ACCENT = (64, 196, 255)
OK = (72, 210, 140); WARN = (255, 184, 64); CRIT = (255, 82, 82); OFF = (46, 60, 76)


class Canvas:
    def __init__(self, n, transparent):
        self.n = n
        self.k = n / 1024.0
        self.px = [[0.0, 0.0, 0.0, 0.0 if transparent else 1.0] for _ in range(n * n)]
        if not transparent:
            for p in self.px: p[0], p[1], p[2] = BG

    def shape(self, sdf, color, bbox, alpha=1.0):
        """sdf(x, y) en unidades de diseño (1024). color: tupla o función (x, y) -> tupla."""
        k = self.k
        x0, y0, x1, y1 = bbox
        ix0, iy0 = max(0, int(x0 * k) - 2), max(0, int(y0 * k) - 2)
        ix1, iy1 = min(self.n, int(x1 * k) + 3), min(self.n, int(y1 * k) + 3)
        inv = 1.0 / k
        for iy in range(iy0, iy1):
            y = (iy + 0.5) * inv
            row = iy * self.n
            for ix in range(ix0, ix1):
                x = (ix + 0.5) * inv
                d = sdf(x, y) * k
                if d >= 0.5: continue
                a = (1.0 if d <= -0.5 else 0.5 - d) * alpha
                c = color(x, y) if callable(color) else color
                p = self.px[row + ix]
                pa = p[3]
                oa = a + pa * (1 - a)
                if oa <= 0: continue
                for i in range(3):
                    p[i] = (c[i] * a + p[i] * pa * (1 - a)) / oa
                p[3] = oa

    def save(self, path):
        raw = bytearray()
        for y in range(self.n):
            raw.append(0)
            for x in range(self.n):
                p = self.px[y * self.n + x]
                raw += bytes((int(min(255, max(0, p[0]))), int(min(255, max(0, p[1]))), int(min(255, max(0, p[2]))), int(min(255, max(0, p[3] * 255)))))
        def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
        png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", self.n, self.n, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
        open(path, "wb").write(png)


# ── Primitivas SDF ──
def rbox(cx, cy, hw, hh, r):
    def f(x, y):
        qx, qy = abs(x - cx) - hw + r, abs(y - cy) - hh + r
        return math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - r
    return f, (cx - hw, cy - hh, cx + hw, cy + hh)

def circle(cx, cy, r):
    return (lambda x, y: math.hypot(x - cx, y - cy) - r), (cx - r, cy - r, cx + r, cy + r)

def ring(cx, cy, r, w):
    return (lambda x, y: abs(math.hypot(x - cx, y - cy) - r) - w), (cx - r - w, cy - r - w, cx + r + w, cy + r + w)

def arc(cx, cy, r, w, a0, a1):
    """Arco con extremos redondeados; ángulos en grados de pantalla (0 = derecha, 90 = abajo), a0 < a1."""
    e0 = (cx + r * math.cos(math.radians(a0)), cy + r * math.sin(math.radians(a0)))
    e1 = (cx + r * math.cos(math.radians(a1)), cy + r * math.sin(math.radians(a1)))
    def f(x, y):
        a = math.degrees(math.atan2(y - cy, x - cx)) % 360
        while a < a0: a += 360
        if a <= a1: return abs(math.hypot(x - cx, y - cy) - r) - w
        return min(math.hypot(x - e0[0], y - e0[1]), math.hypot(x - e1[0], y - e1[1])) - w
    return f, (cx - r - w, cy - r - w, cx + r + w, cy + r + w)

def seg(x1, y1, x2, y2, w):
    def f(x, y):
        dx, dy = x2 - x1, y2 - y1
        t = max(0, min(1, ((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy)))
        return math.hypot(x - x1 - t * dx, y - y1 - t * dy) - w
    return f, (min(x1, x2) - w, min(y1, y2) - w, max(x1, x2) + w, max(y1, y2) + w)

def poly(pts):
    n = len(pts)
    def f(x, y):
        d = (x - pts[0][0]) ** 2 + (y - pts[0][1]) ** 2
        s = 1
        j = n - 1
        for i in range(n):
            ex, ey = pts[j][0] - pts[i][0], pts[j][1] - pts[i][1]
            wx, wy = x - pts[i][0], y - pts[i][1]
            t = max(0, min(1, (wx * ex + wy * ey) / (ex * ex + ey * ey)))
            bx, by = wx - ex * t, wy - ey * t
            d = min(d, bx * bx + by * by)
            c1, c2, c3 = y >= pts[i][1], y < pts[j][1], ex * wy > ey * wx
            if (c1 and c2 and c3) or (not c1 and not c2 and not c3): s = -s
            j = i
        return s * math.sqrt(d)
    xs, ys = [p[0] for p in pts], [p[1] for p in pts]
    return f, (min(xs), min(ys), max(xs), max(ys))

def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


# ── Fondo común: tarjeta oscura con borde ──
def background(cv):
    f, bb = rbox(512, 512, 512, 512, 210)
    cv.shape(f, lambda x, y: mix(PANEL2, BG, y / 1024), bb)
    f, bb = rbox(512, 512, 488, 488, 190)
    cv.shape(lambda x, y: abs(f(x, y)) - 5, LINE, (0, 0, 1024, 1024))


# ── Logo A: retícula HUD con rumbo ──
def logo_a(cv, s=1.0, c=512):
    S = lambda v: v * s
    f, bb = ring(c, c, S(330), S(16)); cv.shape(f, ACCENT, bb)
    for i in range(36):
        ang = math.radians(i * 10 - 90)
        major = i % 9 == 0
        if i == 0: continue
        r0, r1 = S(282 if major else 296), S(310)
        w = S(9 if major else 5)
        f, bb = seg(c + r0 * math.cos(ang), c + r0 * math.sin(ang), c + r1 * math.cos(ang), c + r1 * math.sin(ang), w)
        cv.shape(f, ACCENT if major else MUTED, bb, 1.0 if major else 0.8)
    # marcador de rumbo (ámbar) arriba
    f, bb = poly([(c, c - S(300)), (c - S(42), c - S(372)), (c + S(42), c - S(372))]); cv.shape(f, WARN, bb)
    # nave (chevron)
    pts = [(c, c - S(190)), (c + S(150), c + S(150)), (c, c + S(72)), (c - S(150), c + S(150))]
    f, bb = poly(pts)
    cv.shape(f, lambda x, y: mix(TEXT, ACCENT, (y - (c - S(190))) / S(340)), bb)

# ── Logo B: indicador (gauge) ──
def logo_b(cv, s=1.0, c=512):
    S = lambda v: v * s
    cy = c + S(30)
    f, bb = arc(c, cy, S(320), S(30), 135, 405); cv.shape(f, OFF, bb)
    def grad(x, y):
        a = math.degrees(math.atan2(y - cy, x - c)) % 360
        if a < 135: a += 360
        t = (a - 135) / 200
        return mix(OK, ACCENT, t * 1.6) if t < 0.6 else mix(ACCENT, WARN, (t - 0.6) / 0.4)
    f, bb = arc(c, cy, S(320), S(30), 135, 335); cv.shape(f, grad, bb)
    for i in range(10):
        a = math.radians(135 + i * 30)
        f, bb = seg(c + S(240) * math.cos(a), cy + S(240) * math.sin(a), c + S(262) * math.cos(a), cy + S(262) * math.sin(a), S(7))
        cv.shape(f, MUTED, bb)
    a = math.radians(305)
    f, bb = seg(c, cy, c + S(250) * math.cos(a), cy + S(250) * math.sin(a), S(16)); cv.shape(f, TEXT, bb)
    f, bb = circle(c, cy, S(52)); cv.shape(f, ACCENT, bb)
    f, bb = circle(c, cy, S(22)); cv.shape(f, BG, bb)
    # tres barras de telemetría
    for i, (h, col) in enumerate([(70, OK), (110, ACCENT), (50, WARN)]):
        x = c - S(80) + i * S(80)
        f, bb = rbox(x, cy + S(250) - S(h) / 2, S(22), S(h) / 2, S(10)); cv.shape(f, col, bb)

# ── Logo C: gráfica de telemetría sobre horizonte ──
def logo_c(cv, s=1.0, c=512):
    S = lambda v: v * s
    X = lambda v: c + S(v - 512)
    for gx in (312, 512, 712):
        f, bb = seg(X(gx), X(250), X(gx), X(770), S(3)); cv.shape(f, LINE, bb)
    for gy in (350, 510, 670):
        f, bb = seg(X(220), X(gy), X(804), X(gy), S(3)); cv.shape(f, LINE, bb)
    f, bb = seg(X(220), X(770), X(804), X(770), S(8)); cv.shape(f, MUTED, bb)
    pts = [(220, 640), (330, 600), (410, 680), (520, 470), (610, 540), (720, 330)]
    for (x1, y1), (x2, y2) in zip(pts, pts[1:]):
        f, bb = seg(X(x1), X(y1), X(x2), X(y2), S(20)); cv.shape(f, lambda x, y: mix(ACCENT, OK, (x - X(220)) / S(500)), bb)
    f, bb = ring(X(720), X(330), S(56), S(9)); cv.shape(f, WARN, bb, 0.7)
    f, bb = circle(X(720), X(330), S(32)); cv.shape(f, WARN, bb)
    f, bb = arc(c, c, S(380), S(12), 200, 340); cv.shape(f, ACCENT, bb, 0.55)


LOGOS = {"a": logo_a, "b": logo_b, "c": logo_c}

def render(name, out_dir, size):
    draw = LOGOS[name]
    cv = Canvas(size, True); background(cv); draw(cv); cv.save(os.path.join(out_dir, f"logo_{name}.png"))
    # Android adaptativo: capa delantera transparente dentro de la zona segura (66 %) y capa de fondo
    fg = Canvas(size, True); draw(fg, 0.62); fg.save(os.path.join(out_dir, f"logo_{name}_fg.png"))

if __name__ == "__main__":
    out, size = sys.argv[1], int(sys.argv[2])
    os.makedirs(out, exist_ok=True)
    for n in sys.argv[3:]:
        render(n, out, size)
        print("ok", n, flush=True)
    # Capa de fondo del icono adaptativo de Android: a sangre (Android aplica su propia máscara)
    bg = Canvas(size, False)
    f, bb = rbox(512, 512, 512, 512, 0)
    bg.shape(f, lambda x, y: mix(PANEL2, BG, y / 1024), bb)
    bg.save(os.path.join(out, "logo_bg.png"))
