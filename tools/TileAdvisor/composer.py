"""Compone un mapa como mosaico de trozos vanilla, eligiendo por dónde pasa cada costura.

Cada pieza ancla un rectángulo de un mapa vanilla en el destino. Fuera de los núcleos, cada casilla se asigna a una de
las piezas por cortes mínimos (alpha-expansion): la costura va por donde los dos lados encajan según `Advisor.seam_cost`.
La casilla copia SIEMPRE la pila completa de capas de su origen, así que un tronco nunca pierde su copa ni cambia de capa.
"""
from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import breadth_first_order, maximum_flow

from advisor import DIRS, OPP, Advisor
from mapkit import DRAW_ORDER, GameMap

INF = 10 ** 6
# Elementos únicos de cada granja (altar, cueva, patio, estatua...): nunca se copian salvo que un núcleo los pida.
FORBIDDEN = {
    "Farm": [(6, 4, 5, 6), (33, 4, 4, 5), (47, 4, 3, 5), (68, 6, 6, 4)],
    "Farm_Fishing": [(5, 2, 7, 8), (29, 0, 9, 9), (46, 4, 5, 5), (67, 6, 8, 5), (67, 48, 5, 8)],
    "Farm_Foraging": [(3, 3, 14, 9), (29, 3, 8, 7), (47, 4, 4, 5), (50, 4, 28, 6)],
    "Farm_Mining": [(6, 4, 5, 7), (33, 4, 4, 5), (47, 4, 3, 5), (67, 7, 7, 4)],
    "Farm_Combat": [(6, 4, 5, 6), (33, 4, 4, 5), (47, 4, 3, 5), (68, 6, 6, 4)],
    "Farm_FourCorners": [(6, 4, 5, 6), (28, 34, 5, 5), (47, 36, 3, 5), (68, 6, 6, 4)],
    "Farm_Ranching": [(12, 7, 5, 5), (68, 3, 8, 7), (87, 5, 6, 5), (85, 51, 6, 6)],
    "Farm_Island": [(7, 4, 5, 6), (31, 14, 6, 5), (62, 15, 18, 5), (75, 2, 12, 5), (81, 26, 3, 5), (76, 18, 6, 7), (64, 75, 8, 6), (84, 80, 9, 8)],
}
SCALE = 16


@dataclass
class Piece:
    map: str
    src: tuple          # (x, y) de origen de la esquina del núcleo
    dst: tuple          # (x, y) de destino de la esquina del núcleo
    size: tuple         # (ancho, alto) del núcleo: casillas fijas
    grow: int = 99      # hasta cuántas casillas puede extenderse fuera del núcleo
    pull: float = 0.03  # coste por casilla de distancia al núcleo
    lock: bool = False  # el núcleo es intocable para la reparación (la boca, la cantera, una escalera...)


@dataclass
class Recipe:
    pieces: list
    opening: tuple                                   # casillas de borde abiertas
    keep_clear: tuple = ()                           # casillas que deben ser transitables
    tiles: dict = field(default_factory=dict)        # remates: (capa, x, y) -> (hoja, índice) | None
    avoid: tuple = ()                                # (mapa, x, y, ancho, alto) que esta receta no quiere ver
    w: int = 40
    h: int = 32


BORDER = 5000
CORE_REPAIR = 4.0          # lo que paga un parche por pisar una casilla de un núcleo


class Composer:
    def __init__(self, adv: Advisor, r: Recipe):
        self.adv, self.r = adv, r
        self.W, self.H, self.N = r.w, r.h, r.w * r.h
        self.unary, self.ids, self.dry, self.offs = [], [], [], []
        self.core = np.zeros(self.N, bool)
        self.lock = np.zeros(self.N, bool)
        self._sid, self._stacks, self._seam = {}, [], {}
        for p in r.pieces:
            self._add(p)
        owner = np.full(self.N, -1)
        for k, p in enumerate(r.pieces):              # gana la última pieza si dos núcleos se pisan
            for y in range(max(0, p.dst[1]), min(self.H, p.dst[1] + p.size[1])):
                for x in range(max(0, p.dst[0]), min(self.W, p.dst[0] + p.size[0])):
                    owner[y * self.W + x] = k
        self.core = owner >= 0
        self.lock = np.array([k >= 0 and r.pieces[k].lock for k in owner])
        for k in range(len(r.pieces)):
            self.unary[k][self.core & (owner != k)] = INF
        self.lab = np.argmin(np.array(self.unary), 0)

    def _intern(self, st):
        key = tuple(sorted(st.items()))
        if key not in self._sid:
            self._sid[key] = len(self._stacks)
            self._stacks.append(st)
        return self._sid[key]

    def _add(self, p: Piece, window=None):
        """Añade una pieza como etiqueta. `window` (conjunto de casillas) limita los parches de reparación."""
        m, W, H = self.adv.maps[p.map], self.W, self.H
        un, ids, dry = np.full(self.N, float(INF)), np.full(self.N, -1), np.zeros(self.N, int)
        ox, oy = p.src[0] - p.dst[0], p.src[1] - p.dst[1]
        banned = [*FORBIDDEN.get(p.map, ()), *(a[1:] for a in self.r.avoid if a[0] == p.map)]
        for y in range(H):
            for x in range(W):
                i, sx, sy = y * W + x, x + ox, y + oy
                dist = max(p.dst[0] - x, x - (p.dst[0] + p.size[0] - 1), 0) + max(p.dst[1] - y, y - (p.dst[1] + p.size[1] - 1), 0)
                if not (0 <= sx < m.w and 0 <= sy < m.h) or dist > p.grow or m.at("Back", sx, sy) is None:
                    continue
                if window is not None and (x, y) not in window:
                    continue
                un[i] = p.pull * dist
                ids[i] = self._intern(self.adv.stack(m, sx, sy))
                if m.blocker(sx, sy) is None:
                    bridge = m.at("Buildings", sx, sy) is not None
                    dry[i] = 2 if "Water" in m.tprops(m.at("Back", sx, sy)) and not bridge else 1
                if any(fx <= sx < fx + fw and fy <= sy < fy + fh for fx, fy, fw, fh in banned):
                    un[i] += 3000
                if self._cropped(m, sx, sy, x, y):
                    un[i] += 3000
                closed = m.closed(sx, sy)
                if (x, y) in self.r.opening or (x, y) in self.r.keep_clear:
                    un[i] += BORDER if closed else 0
                elif (x in (0, W - 1) or y in (0, H - 1)) and not closed:
                    un[i] += BORDER                   # el borde se cierra con decorado, nunca con un muro invisible
                if window is not None and self.core[i]:
                    un[i] += INF if self.lock[i] else CORE_REPAIR
        self.unary.append(un), self.ids.append(ids), self.dry.append(dry), self.offs.append((p.map, ox, oy))

    def _cropped(self, m, sx, sy, x, y):
        """Un árbol cortado por el borde de su mapa vanilla solo vale en ese mismo borde del anexo."""
        if not any(l.startswith(("Front", "AlwaysFront")) for l in self.adv.stack(m, sx, sy)):
            return False
        return any(s < 3 and t > s for s, t in ((sx, x), (sy, y), (m.w - 1 - sx, self.W - 1 - x), (m.h - 1 - sy, self.H - 1 - y)))

    def cost(self, i, j, d, a, b):
        if a == b or self.offs[a] == self.offs[b]:
            return 0.0
        sa, sb = self.ids[a][i], self.ids[b][j]
        if sa < 0 or sb < 0:
            return 500.0
        if self.ids[b][i] == sa or self.ids[a][j] == sb:      # ya eran vecinas en uno de los dos orígenes
            return 0.05
        key = (sa, sb, d)
        if key not in self._seam:
            self._seam[key] = self.adv.seam_cost(self._stacks[sa], self._stacks[sb], d)
        return self._seam[key] + (400 if self.dry[a][i] + self.dry[b][j] == 3 else 0)     # orilla sin borde

    def pairs(self, cells=None):
        W, H = self.W, self.H
        for i in range(self.N) if cells is None else cells:
            x, y = i % W, i // W
            if x + 1 < W:
                yield i, i + 1, "E"
            if y + 1 < H:
                yield i, i + W, "S"

    def energy(self):
        L = self.lab
        return sum(self.unary[L[i]][i] for i in range(self.N)) + sum(self.cost(i, j, d, L[i], L[j]) for i, j, d in self.pairs())

    def expand(self, alpha):
        """Movimiento de expansión: cada casilla decide si pasa a `alpha`. Devuelve cuánto baja la energía."""
        W, N, L, un = self.W, self.N, self.lab, self.unary[alpha]
        nodes = [i for i in range(N) if un[i] < INF and L[i] != alpha]
        if not nodes:
            return 0.0
        idx = {i: n for n, i in enumerate(nodes)}
        n = len(nodes)
        lin = np.array([un[i] - min(self.unary[L[i]][i], INF) for i in nodes])
        touched = {j for i in nodes for j in (i, i - 1 if i % W else i, i - W) if j >= 0}
        rows, cols, vals, edges = [], [], [], []
        for i, j, d in self.pairs(sorted(touched)):
            pi, pj = idx.get(i), idx.get(j)
            if pi is None and pj is None:
                continue
            a, b = L[i], L[j]
            A = self.cost(i, j, d, a, b)
            if pi is not None and pj is not None:
                B, C = self.cost(i, j, d, a, alpha), self.cost(i, j, d, alpha, b)
                edges.append((i, j, d, A))
                A = min(A, B + C)
                lin[pi] += C - A
                lin[pj] -= C
                if B + C - A > 0:
                    rows.append(pi), cols.append(pj), vals.append(B + C - A)
            elif pi is not None:
                edges.append((i, j, d, A))
                lin[pi] += self.cost(i, j, d, alpha, b) - A
            else:
                edges.append((i, j, d, A))
                lin[pj] += self.cost(i, j, d, a, alpha) - A
        s, t = n, n + 1
        pos, neg = np.nonzero(lin > 0)[0], np.nonzero(lin < 0)[0]
        if not len(neg):
            return 0.0
        rows += [s] * len(pos) + list(neg)
        cols += list(pos) + [t] * len(neg)
        vals += list(lin[pos]) + list(-lin[neg])
        v = np.maximum(1, np.minimum(np.round(np.array(vals) * SCALE), 2 ** 28)).astype(np.int32)
        g = coo_matrix((v, (rows, cols)), shape=(n + 2, n + 2)).tocsr()
        resid = g - maximum_flow(g, s, t).flow
        resid.data = np.maximum(resid.data, 0)
        resid.eliminate_zeros()
        keep = np.zeros(n + 2, bool)
        keep[breadth_first_order(resid, s, return_predecessors=False)] = True
        flip = [i for k, i in enumerate(nodes) if not keep[k]]
        if not flip:
            return 0.0
        old = {i: L[i] for i in flip}
        before = sum(self.unary[L[i]][i] for i in flip) + sum(e[3] for e in edges)
        L[flip] = alpha
        after = sum(un[i] for i in flip) + sum(self.cost(i, j, d, L[i], L[j]) for i, j, d, _ in edges)
        if after >= before - 1e-6:
            for i, o in old.items():
                L[i] = o
            return 0.0
        return before - after

    def solve(self, labels=None, sweeps=5):
        for _ in range(sweeps):
            if sum(self.expand(a) for a in (labels if labels is not None else range(len(self.unary)))) < 1e-6:
                break

    # ---------- reparación: buscar en vanilla el trozo que mejor encaja en cada costura mala ----------

    def bad_cells(self, limit=25):
        bad = {}
        L = self.lab
        for i, j, d in self.pairs():
            c = self.cost(i, j, d, L[i], L[j])
            if c >= limit:
                bad[i] = bad.get(i, 0) + c
                bad[j] = bad.get(j, 0) + c
        for i in range(self.N):
            if self.unary[L[i]][i] >= 1000:
                bad[i] = bad.get(i, 0) + self.unary[L[i]][i]
        return bad

    def look(self):
        """Descriptor visual (4x4 RGB) + clase de paso de cada casilla actual."""
        L, W = self.lab, self.W
        out = np.zeros((self.H, W, 49))
        for i in range(self.N):
            m, ox, oy = self.offs[L[i]]
            out[i // W, i % W] = self.adv.look(m)[i // W + oy, i % W + ox]
        return out

    def repair(self, sources, rounds=3, per_spot=5, radii=(1, 2, 4), log=None):
        for r in range(rounds):
            bad = self.bad_cells()
            if not bad:
                break
            cur, new, done = self.look(), [], set()
            for i in sorted(bad, key=bad.get, reverse=True):
                if i in done:
                    continue
                x, y = i % self.W, i // self.W
                done |= {j for j in bad if abs(j % self.W - x) + abs(j // self.W - y) <= 2}
                for rad in radii:
                    for m, ox, oy in self._search(cur, x, y, rad, sources, per_spot):
                        window = {(x + a, y + b) for a in range(-rad - 2, rad + 3) for b in range(-rad - 2, rad + 3)}
                        k = len(self.unary)
                        self._add(Piece(m, (x + ox, y + oy), (x, y), (1, 1), pull=0.02), window)
                        new.append(k)
            self.solve(new, 3)
            self._prune(len(self.r.pieces))
            self.solve(sweeps=2)
            if log:
                log(f"  reparación {r + 1}: {len(bad)} casillas malas -> {len(self.bad_cells())}")

    def _prune(self, keep):
        used = [k for k in range(len(self.unary)) if k < keep or (self.lab == k).any()]
        remap = {k: n for n, k in enumerate(used)}
        for name in ("unary", "ids", "dry", "offs"):
            setattr(self, name, [getattr(self, name)[k] for k in used])
        self.lab = np.array([remap[k] for k in self.lab])

    def _search(self, cur, x, y, rad, sources, top):
        """Desplazamientos vanilla cuyo anillo alrededor de (x, y) más se parece al actual."""
        ring = [(a, b) for a in range(-rad - 2, rad + 3) for b in range(-rad - 2, rad + 3)
                if max(abs(a), abs(b)) > rad and 0 <= x + a < self.W and 0 <= y + b < self.H]
        found = []
        for name in sources:
            look = self.adv.look(name)
            h, w = look.shape[:2]
            pad = rad + 2
            big = np.full((h + 2 * pad, w + 2 * pad, 49), 400.0)
            big[pad:-pad, pad:-pad] = look
            score = np.zeros((h, w))
            for a, b in ring:
                diff = np.abs(big[pad + b:pad + b + h, pad + a:pad + a + w] - cur[y + b, x + a])
                score += np.minimum(diff.mean(-1), 60)
            for f in np.argsort(score, axis=None)[:top]:
                sy, sx = divmod(int(f), w)
                found.append((score[sy, sx], (name, sx - x, sy - y)))
        found.sort(key=lambda t: t[0])
        return [o for _, o in found[:top]]


def build(comp: Composer, name) -> GameMap:
    adv, r = comp.adv, comp.r
    sheets = {}
    out = GameMap(name, r.w, r.h, sheets)
    for y in range(r.h):
        for x in range(r.w):
            src, ox, oy = comp.offs[comp.lab[y * r.w + x]]
            m = adv.maps[src]
            for l in m.layers:
                c = m.layers[l][y + oy][x + ox]
                if c is None:
                    continue
                out.layers.setdefault(l, [[None] * r.w for _ in range(r.h)])[y][x] = c
                sheets.setdefault(c[0], m.sheets[c[0]])
    for (l, x, y), t in r.tiles.items():
        out.layers.setdefault(l, [[None] * r.w for _ in range(r.h)])[y][x] = None if t is None else (t[0], t[1], {})
        if t is not None and t[0] not in sheets:
            sheets[t[0]] = next(m.sheets[t[0]] for m in adv.maps.values() if t[0] in m.sheets)
    out.layers = {l: out.layers[l] for l in [*DRAW_ORDER, "Paths"] if l in out.layers}
    seal_water(out)
    return out


def seal_water(m: GameMap):
    """El agua nunca se pisa. Vanilla lo declara solo en parte de sus tiles de agua; aquí se completa, sin tocar los puentes."""
    for y in range(m.h):
        for x in range(m.w):
            if m.closed(x, y) and m.blocker(x, y) is None:
                c = m.layers["Back"][y][x]
                m.layers["Back"][y][x] = (c[0], c[1], {**c[2], "Passable": "F"})


def heal(adv: Advisor, m: GameMap, keep=(), rounds=60, seed=7):
    """Reelige el suelo alrededor de cada vecindad que vanilla nunca usa. Solo entran tiles que el propio corpus respalda.

    Recocido simulado sobre la zona afectada: penaliza vecindades inéditas, y prefiere no cambiar y no alejarse del color
    original (la tierra sigue siendo tierra). Nunca cambia si una casilla es transitable o agua.
    `keep` son casillas intocables. Devuelve {(capa, x, y): (hoja, índice)}.
    """
    rng = np.random.default_rng(seed)
    grid = m.layers["Back"]
    st = [[adv.stack(m, x, y) for x in range(m.w)] for y in range(m.h)]

    def table(x, y, d):
        dx, dy = DIRS[d]
        return adv.ground(st[y][x], st[y + dy][x + dx]) if 0 <= x + dx < m.w and 0 <= y + dy < m.h else None

    tables = {(x, y, d): table(x, y, d) for y in range(m.h) for x in range(m.w) for d in DIRS}
    bad = set()
    for y in range(m.h):
        for x in range(m.w):
            for d in "ES":
                l, (dx, dy) = tables[x, y, d], DIRS[d]
                if l and _pair(adv, l, _t(grid[y][x]), _t(grid[y + dy][x + dx]), d) >= 30:
                    bad |= {(x, y), (x + dx, y + dy)}
    zone = {(x + i, y + j) for x, y in bad for i in (-1, 0, 1) for j in (-1, 0, 1)}
    zone = sorted((x, y) for x, y in zone if 0 <= x < m.w and 0 <= y < m.h and (x, y) not in keep
                  and grid[y][x] is not None and not adv.covered(st[y][x]))
    if not zone:
        return {}
    orig = {c: _t(grid[c[1]][c[0]]) for c in zone}
    cur = dict(orig)

    def at(x, y):
        return cur.get((x, y)) or _t(grid[y][x])

    def local(x, y, t):
        e = 0.0 if t == orig[x, y] else 1.5 + _tint(t, orig[x, y]) / 12
        for d, (dx, dy) in DIRS.items():
            l = tables[x, y, d]
            if l:
                n = at(x + dx, y + dy)
                e += _pair(adv, l, t, n, d) if d in "ES" else _pair(adv, l, n, t, OPP[d])
        return e

    def total():
        return sum(local(x, y, cur[x, y]) for x, y in zone)

    best, best_e = dict(cur), total()
    for r in range(rounds):
        temp = 12.0 * (1 - r / rounds) ** 2 + 0.05
        for i in rng.permutation(len(zone)):
            x, y = zone[i]
            cands = {orig[x, y], cur[x, y]}
            for d, (dx, dy) in DIRS.items():
                if tables[x, y, d]:
                    c = adv.pairs[OPP[d]].get((tables[x, y, d], at(x + dx, y + dy)))
                    cands |= {t for t, _ in c.most_common(24) if t is not None} if c else set()
            k = _props_kind(m, orig[x, y])
            cands = sorted(t for t in cands if t == orig[x, y] or (t[0] in m.sheets and _props_kind(m, t) == k))
            e = np.array([local(x, y, t) for t in cands])
            w = np.exp(-(e - e.min()) / temp)
            cur[x, y] = cands[rng.choice(len(cands), p=w / w.sum())]
        e = total()
        if e < best_e - 1e-9:
            best, best_e = dict(cur), e
    return {("Back", *c): t for c, t in best.items() if t != orig[c]}


def _t(c):
    return None if c is None else (c[0], c[1])


def _pair(adv, layer, a, b, d):
    if a == b and a is not None and adv.pairs[d][(layer, a)][a] == 0:
        return 6.0
    if a is None or b is None:
        return 0.0
    n = adv.pairs[d][(layer, a)][b]
    if n == 0:
        return 40.0
    # Dos suelos muy comunes que apenas se tocan (arena seca y mojada, sin su transición) son un descuido de vanilla, no un patrón.
    return 30.0 if a[0] == b[0] and n < 0.03 * min(adv.count[("Back", a)], adv.count[("Back", b)]) and _tint(a, b) > 12 else 2.0 / n


def _props_kind(m, t):
    p = m.sheets[t[0]]["props"].get(t[1], {})
    return "Passable" in p, "Water" in p


_TINT = {}


def _tint(a, b):
    from mapkit import sheet_image
    for t in (a, b):
        if t not in _TINT:
            im = sheet_image(t[0])
            c = im.width // 16
            x, y = t[1] % c * 16, t[1] // c * 16
            _TINT[t] = np.asarray(im.crop((x, y, x + 16, y + 16)).convert("RGB").resize((2, 2)), float)
    return float(np.abs(_TINT[a] - _TINT[b]).mean())
