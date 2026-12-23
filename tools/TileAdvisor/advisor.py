"""Recomendador de tiles que aprende de los mapas vanilla.

Aprende, para cada tile y dirección, qué vecinos tiene en los mapas exteriores del juego, en su capa y entre capas
(tronco en Buildings -> copa en AlwaysFront). Con eso:
  * mide una costura (`seam_cost`), que es lo que minimiza `composer.py`;
  * audita un mapa entero (`audit`): objetos partidos, vecindades que vanilla nunca usa, capas equivocadas, muros invisibles;
  * recomienda qué tile poner en una casilla (`suggest`).
"""
from __future__ import annotations

from collections import Counter, defaultdict
from functools import lru_cache
from pathlib import Path

import numpy as np

from mapkit import DRAW_ORDER, GameMap, invisible_walls, render, sheet_image

DIRS = {"E": (1, 0), "W": (-1, 0), "S": (0, 1), "N": (0, -1)}
OPP = {"E": "W", "W": "E", "S": "N", "N": "S"}
OBJECT_LAYERS = [l for l in DRAW_ORDER if not l.startswith("Back")]
MIN_SUPPORT = 3        # veces que hay que ver un tile para fiarse de su vecino habitual
SEE_THROUGH = 0.12     # por debajo de esta fracción de casilla dibujada, lo que corta el paso no se ve
MANDATORY = 0.9        # proporción a partir de la cual el vecino se considera parte del mismo objeto


def fam(layer):
    """AlwaysFront, AlwaysFront2 y AlwaysFront3 son la misma altura de dibujo: un objeto puede repartirse entre ellas."""
    return layer.rstrip("23")


def tok(cell):
    return None if cell is None else (cell[0], cell[1])


@lru_cache(None)
def tile_alpha(t):
    sheet = sheet_image(t[0])
    if not sheet:
        return np.zeros((16, 16), bool)
    cols = sheet.width // 16
    x, y = t[1] % cols * 16, t[1] // cols * 16
    return np.asarray(sheet.crop((x, y, x + 16, y + 16)))[..., 3] > 128


class Advisor:
    def __init__(self, vanilla_dir):
        self.maps = {p.stem: GameMap.load(p) for p in sorted(Path(vanilla_dir).glob("*.json"))}
        # pares[dir][(capa, tile)] -> Counter(vecino en la misma capa); None también cuenta: es «aquí no hay nada».
        self.pairs = {d: defaultdict(Counter) for d in DIRS}
        self.cross = {d: defaultdict(Counter) for d in DIRS}     # (capa, tile) -> Counter((capa2, tile2))
        self.around = {d: Counter() for d in DIRS}
        self.count = Counter()
        self.layer_use = defaultdict(Counter)                     # tile -> Counter(capa)
        self._cover = {}
        for m in self.maps.values():
            self._learn(m)
        self.back_total = Counter()
        for (l, t), n in self.count.items():
            if l == "Back":
                self.back_total[t] = n
        self.links = {d: self._links(d) for d in DIRS}
        self._edge = {}
        self._seam = {}
        self._look = {}

    def overlay(self, stack):
        """Fracción del suelo tapada por las capas de objetos."""
        key = tuple(sorted((l, t) for l, t in stack.items() if not l.startswith("Back")))
        if key not in self._cover:
            a = np.zeros((16, 16), bool)
            for _, t in key:
                a |= tile_alpha(t)
            self._cover[key] = a.mean()
        return self._cover[key]

    def covered(self, stack):
        """El suelo no se ve porque algo opaco lo tapa: su vecindad ni enseña ni importa."""
        return self.overlay(stack) > 0.8

    def ground(self, a, b):
        """Tabla de vecindades que toca: suelo desnudo, suelo con algo encima (la orilla la pone Buildings) o nada."""
        oa, ob = self.overlay(a), self.overlay(b)
        return None if max(oa, ob) > 0.8 else "Back" if max(oa, ob) < 0.05 else "Back*"

    def see_through(self, m, reach):
        """Casillas junto a suelo alcanzable que cierra un tile de Buildings transparente (el 16) sin nada visible encima."""
        near = {(x + dx, y + dy) for x, y in reach for dx, dy in DIRS.values()} - set(reach)
        return {(x, y) for x, y in near if m.blocker(x, y) == "buildings" and self.overlay(self.stack(m, x, y)) < SEE_THROUGH
                and "Water" not in m.tprops(m.at("Back", x, y))}

    def _learn(self, m):
        layers = [l for l in DRAW_ORDER if l in m.layers]
        stacks = [[self.stack(m, x, y) for x in range(m.w)] for y in range(m.h)]
        for y in range(m.h):
            for x in range(m.w):
                for l in layers:
                    t = tok(m.layers[l][y][x])
                    if t is None:
                        continue
                    self.count[(l, t)] += 1
                    self.layer_use[t][l] += 1
                    for d, (dx, dy) in DIRS.items():
                        nx, ny = x + dx, y + dy
                        if not (0 <= nx < m.w and 0 <= ny < m.h):
                            continue
                        key = self.ground(stacks[y][x], stacks[ny][nx]) if l == "Back" else l
                        if key:
                            self.pairs[d][(key, t)][tok(m.layers[l][ny][nx])] += 1
                        if l in OBJECT_LAYERS:
                            near = {(fam(l2), t2) for l2, t2 in stacks[ny][nx].items() if l2 in OBJECT_LAYERS}
                            self.around[d][(fam(l), t)] += 1
                            for k in near:
                                self.cross[d][(fam(l), t)][k] += 1

    def _links(self, d):
        """Vecino obligado: casi siempre que aparece este tile, al lado hay uno de un grupo pequeño de tiles.

        Se agrupa por familia de capa: el tronco (Buildings) obliga a su copa (AlwaysFront*), esté en la que esté.
        """
        out = {}
        for key, c in self.cross[d].items():
            total = self.around[d][key]
            if total < MIN_SUPPORT:
                continue
            need = []
            for f in {k[0] for k in c}:
                group = {k: n for k, n in c.items() if k[0] == f}
                if min(sum(group.values()), total) / total >= MANDATORY and len(group) <= 12:
                    need.append(frozenset(group))
            if need:
                out[key] = need
        return out

    def look(self, name):
        """Descriptor por casilla de un mapa vanilla: 4x4 RGB compuesto + clase de paso (0 libre, 200 bloqueada, 100 agua)."""
        if name not in self._look:
            m = self.maps[name]
            img = np.asarray(render(m, scale=1).convert("RGB"), float).reshape(m.h, 16, m.w, 16, 3)
            img = img.reshape(m.h, 4, 4, m.w, 4, 4, 3).mean((2, 5)).transpose(0, 2, 1, 3, 4).reshape(m.h, m.w, 48)
            cls = np.array([[200.0 if m.blocker(x, y) else 100.0 if m.closed(x, y) else 0.0 for x in range(m.w)] for y in range(m.h)])
            self._look[name] = np.concatenate([img, cls[..., None] * 4], -1)
        return self._look[name]

    # ---------- vecindad ----------

    def broken(self, a, b, d):
        """Objetos de la casilla `a` cuyo trozo contiguo en la dirección `d` falta en `b` (pilas {capa: tile})."""
        near = {(fam(l), t) for l, t in b.items() if l in OBJECT_LAYERS}
        return [(l, t) for l, t in a.items() if l in OBJECT_LAYERS
                for need in self.links[d].get((fam(l), t), ()) if not near & need]

    def unseen(self, a, b, d):
        """Capas cuyo par de vecinos no aparece nunca en vanilla."""
        out = []
        for l in set(a) | set(b):
            ta, tb = a.get(l), b.get(l)
            if ta == tb:
                continue
            if l == "Back":
                l = self.ground(a, b)
                if l is None:
                    continue
            seen = self.pairs[d][(l, ta)][tb] if ta is not None else self.pairs[OPP[d]][(l, tb)][ta]
            if not seen and not (fam(l) == "AlwaysFront" and self._canopy_ok(ta, tb, d)):
                out.append((l, ta, tb))
        return out

    def _canopy_ok(self, ta, tb, d):
        if ta is None or tb is None:                          # la copa puede seguir en la otra AlwaysFront
            t, dd = (ta, d) if ta is not None else (tb, OPP[d])
            return any(self.pairs[dd][(l, t)][None] for l in ("AlwaysFront", "AlwaysFront2", "AlwaysFront3") if (l, t) in self.pairs[dd])
        return ("AlwaysFront", tb) in self.cross[d][("AlwaysFront", ta)]

    def edge_pixels(self, stack, side):
        key = (tuple(sorted(stack.items())), side)
        if key not in self._edge:
            px = np.zeros((16, 16, 3), float)
            for l in DRAW_ORDER:
                t = stack.get(l)
                sheet = t and sheet_image(t[0])
                if not sheet:
                    continue
                cols = sheet.width // 16
                x, y = t[1] % cols * 16, t[1] // cols * 16
                a = np.asarray(sheet.crop((x, y, x + 16, y + 16)), float)
                al = a[..., 3:] / 255
                px = px * (1 - al) + a[..., :3] * al
            self._edge[key] = {"E": px[:, -1], "W": px[:, 0], "S": px[-1], "N": px[0]}[side]
        return self._edge[key]

    def seam_cost(self, a, b, d):
        """Coste de poner la pila `b` en la dirección `d` de `a` cuando no eran vecinas en origen."""
        key = (tuple(sorted(a.items())), tuple(sorted(b.items())), d)
        if key not in self._seam:
            cost = 150 * (len(self.broken(a, b, d)) + len(self.broken(b, a, OPP[d])))
            for l, ta, tb in self.unseen(a, b, d):
                cost += 70 if l in OBJECT_LAYERS else 45
            diff = np.abs(self.edge_pixels(a, d) - self.edge_pixels(b, OPP[d])).mean()
            self._seam[key] = cost + diff / 6 + 0.5
        return self._seam[key]

    # ---------- auditoría ----------

    @staticmethod
    def stack(m, x, y):
        return {l: tok(c) for l in DRAW_ORDER if (c := m.at(l, x, y)) is not None}

    def audit(self, m, start=None):
        """Lista de (tipo, x, y, detalle)."""
        out = []
        for y in range(m.h):
            for x in range(m.w):
                a = self.stack(m, x, y)
                for l, t in a.items():
                    use = self.layer_use.get(t)
                    if use and l not in use and l.rstrip("23") not in {u.rstrip("23") for u in use}:
                        out.append(("capa", x, y, f"{l}:{t[0]}:{t[1]} vanilla usa {dict(use)}"))
                for d, (dx, dy) in DIRS.items():
                    if not (0 <= x + dx < m.w and 0 <= y + dy < m.h):
                        continue
                    b = self.stack(m, x + dx, y + dy)
                    for l, t in self.broken(a, b, d):
                        out.append(("partido", x, y, f"{l}:{t[0]}:{t[1]} sin continuación al {d}"))
                    if d in "ES":
                        for l, ta, tb in self.unseen(a, b, d):
                            out.append(("vecindad", x, y, f"{l} {ta} -{d}-> {tb}"))
        if start:
            reach = m.reachable(start)
            for x, y in sorted(invisible_walls(m, reach) | self.see_through(m, reach)):
                out.append(("muro", x, y, "corta el paso sin nada visible"))
        return out

    # ---------- recomendación ----------

    def suggest(self, m, layer, x, y, top=8):
        """Tiles para (x, y) ordenados por cuántos de sus 4 vecinos actuales los respaldan en vanilla."""
        score, votes = Counter(), Counter()
        known = 0
        for d, (dx, dy) in DIRS.items():
            if not (0 <= x + dx < m.w and 0 <= y + dy < m.h):
                continue
            n = tok(m.at(layer, x + dx, y + dy))
            if n is None:
                continue
            known += 1
            c = self.pairs[OPP[d]][(layer, n)]
            total = sum(c.values())
            for t, k in c.items():
                votes[t] += 1
                score[t] += np.log1p(k) / np.log1p(total)
        return [(t, votes[t], known, round(float(score[t]), 2)) for t in sorted(score, key=lambda t: (-votes[t], -score[t]))[:top]]
