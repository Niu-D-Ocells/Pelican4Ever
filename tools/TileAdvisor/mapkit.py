"""Lectura, transitabilidad y render de los mapas volcados por MapRenderer (`exportvanilla` / `exporttmx --json`)."""
from __future__ import annotations

import json
from collections import deque
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

DRAW_ORDER = ["Back", "Back2", "Back3", "Buildings", "Buildings2", "Buildings3",
              "Front", "Front2", "AlwaysFront", "AlwaysFront2", "AlwaysFront3"]


class GameMap:
    """Capas como dict[nombre] -> matriz [y][x] de None | (hoja, índice, props)."""

    def __init__(self, name, width, height, sheets, props=None):
        self.name, self.w, self.h = name, width, height
        self.sheets = sheets          # imagen -> {id, cols, rows, props{int: {}}}
        self.props = props or {}
        self.layers: dict[str, list[list]] = {}

    @staticmethod
    def load(path) -> "GameMap":
        d = json.loads(Path(path).read_text())
        images = [s["image"] for s in d["sheets"]]
        sheets = {s["image"]: {**s, "props": {int(k): v for k, v in s["props"].items()}} for s in d["sheets"]}
        m = GameMap(Path(path).stem, d["width"], d["height"], sheets, d["props"])
        for name, cells in d["layers"].items():
            m.layers[name] = [[None if (c := cells[y * m.w + x]) is None else
                               (images[c[0]], c[1], c[2] if len(c) > 2 else {}) for x in range(m.w)] for y in range(m.h)]
        return m

    def at(self, layer, x, y):
        l = self.layers.get(layer)
        return l[y][x] if l and 0 <= x < self.w and 0 <= y < self.h else None

    def tprops(self, cell):
        if cell is None:
            return {}
        return {**self.sheets.get(cell[0], {}).get("props", {}).get(cell[1], {}), **cell[2]}

    # --- Regla de colisión del motor (GameLocation.isTilePassable / isCollidingPosition) ---
    def blocker(self, x, y):
        """None si es transitable; 'edge'|'back'|'water'|'buildings' según qué lo impide."""
        if not (0 <= x < self.w and 0 <= y < self.h):
            return "edge"
        back = self.at("Back", x, y)
        bld = self.at("Buildings", x, y)
        if bld is not None:
            p = self.tprops(bld)
            if "Passable" not in p and "Shadow" not in p:
                return "buildings"
        if back is None:
            return "back"
        p = self.tprops(back)
        if "Passable" in p:
            return "water" if "Water" in p else "back"
        return None

    def closed(self, x, y):
        """Cerrada para el jugador: bloqueada, o agua abierta (el motor no la marca, pero nunca se llega a ella). Un puente no."""
        return self.blocker(x, y) is not None or (
            "Water" in self.tprops(self.at("Back", x, y)) and self.at("Buildings", x, y) is None)

    def reachable(self, start):
        seen, q = {start}, deque([start])
        while q:
            x, y = q.popleft()
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if (nx, ny) not in seen and self.blocker(nx, ny) is None:
                    seen.add((nx, ny))
                    q.append((nx, ny))
        return seen


_SHEET_DIR: list[Path] = []


def set_sheet_dirs(*dirs):
    _SHEET_DIR[:] = [Path(d) for d in dirs]
    sheet_image.cache_clear()


@lru_cache(None)
def sheet_image(name, season="spring"):
    if name.startswith("spring_") and season != "spring":
        name = season + name[6:]
    for d in _SHEET_DIR:
        if (d / f"{name}.png").exists():
            return Image.open(d / f"{name}.png").convert("RGBA")
    return None


def render(m: GameMap, box=None, scale=2, layers=None, grid=0, mark=None, season="spring"):
    x0, y0, x1, y1 = box or (0, 0, m.w, m.h)
    img = Image.new("RGBA", ((x1 - x0) * 16, (y1 - y0) * 16), (0, 0, 0, 255))
    for name in DRAW_ORDER:
        if name not in m.layers or (layers and name not in layers):
            continue
        for y in range(y0, y1):
            for x in range(x0, x1):
                c = m.at(name, x, y)
                sheet = c and sheet_image(c[0], season)
                if not sheet:
                    continue
                cols = sheet.width // 16
                sx, sy = c[1] % cols * 16, c[1] // cols * 16
                img.alpha_composite(sheet.crop((sx, sy, sx + 16, sy + 16)), ((x - x0) * 16, (y - y0) * 16))
    img = img.resize((img.width * scale, img.height * scale), Image.NEAREST)
    d = ImageDraw.Draw(img, "RGBA")
    s = 16 * scale
    if mark:
        for (x, y), color in mark.items():
            if x0 <= x < x1 and y0 <= y < y1:
                d.rectangle(((x - x0) * s, (y - y0) * s, (x - x0 + 1) * s - 1, (y - y0 + 1) * s - 1), fill=color)
    if grid:
        for x in range(x0, x1):
            if x % grid == 0:
                d.line(((x - x0) * s, 0, (x - x0) * s, img.height), fill=(255, 255, 255, 90))
                d.text(((x - x0) * s + 2, 1), str(x), fill="yellow")
        for y in range(y0, y1):
            if y % grid == 0:
                d.line((0, (y - y0) * s, img.width, (y - y0) * s), fill=(255, 255, 255, 90))
                d.text((1, (y - y0) * s + 1), str(y), fill="yellow")
    return img


def walk_overlay(m: GameMap, start):
    """Verde: alcanzable. Rojo: frontera con muro invisible (el jugador choca con algo que no se ve)."""
    reach = m.reachable(start)
    mark = {p: (0, 255, 0, 60) for p in reach}
    for p in invisible_walls(m, reach):
        mark[p] = (255, 0, 0, 150)
    return mark


def invisible_walls(m: GameMap, reach):
    """Casillas que cortan el paso sin objeto en Buildings ni agua: el «muro invisible» que hay que evitar."""
    bad = set()
    for x, y in reach:
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if (nx, ny) in reach or not (0 <= nx < m.w and 0 <= ny < m.h):
                continue
            if m.blocker(nx, ny) == "back":
                bad.add((nx, ny))
    return bad
