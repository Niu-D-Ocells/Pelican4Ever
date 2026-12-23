"""Uso: python3 tools/TileAdvisor --vanilla <dir> (compose <Tipo|all> --out <dir> | bake <dir> --out <AnnexMosaics.txt> | audit <mapa.json> | suggest <mapa.json> <capa> <x> <y>)"""
import argparse
import json
import sys
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from itertools import groupby
from multiprocessing import get_context
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))

from advisor import Advisor                                   # noqa: E402
from composer import INF, Composer, build, heal, seal_water                           # noqa: E402
from mapkit import GameMap, render, set_sheet_dirs, walk_overlay  # noqa: E402
from recipes import PROPS, RECIPES, SOURCES, recipe                  # noqa: E402

SIDES = ("North", "East", "South")


_ADV = {}


def _advisor(vanilla):
    if vanilla not in _ADV:
        set_sheet_dirs(vanilla)
        _ADV[vanilla] = Advisor(vanilla)
    return _ADV[vanilla]


def _one(job):
    vanilla, kind, side, out = job
    adv = _advisor(vanilla)
    r = recipe(kind, side)
    c = Composer(adv, r)
    c.solve()
    c.repair(SOURCES[kind])
    e = c.energy() % INF                                     # los núcleos pisados suman INF a propósito
    m = build(c, f"{kind}_{side}")
    healed = heal(adv, m, {(i % r.w, i // r.w) for i in c.lock.nonzero()[0].tolist()} | {k[1:] for k in r.tiles})
    for (l, x, y), t in healed.items():
        m.layers[l][y][x] = (*t, {})
    seal_water(m)
    start = r.opening[0]
    issues = adv.audit(m, start)
    out = Path(out)
    render(m, scale=2, grid=5).convert("RGB").save(out / f"{m.name}.png")
    render(m, scale=2, grid=5, mark=walk_overlay(m, start)).convert("RGB").save(out / f"{m.name}_walk.png")
    (out / f"{m.name}.issues.txt").write_text("\n".join(map(str, issues)))
    (out / f"{m.name}.plan.json").write_text(json.dumps({
        "src": [c.offs[k] for k in c.lab.tolist()], "tiles": [[*k, *(t or ())] for k, t in {**r.tiles, **healed}.items()], "props": PROPS.get(kind, {})}))
    reach = m.reachable(start)
    leak = [p for p in reach if (p[0] in (0, m.w - 1) or p[1] in (0, m.h - 1)) and p not in r.opening]
    return f"{m.name:18s} energía {e:9.1f}  curadas {len(healed):3d}  alcanzable {len(reach):4d}  fugas {leak[:6]}  {dict(Counter(i[0] for i in issues))}"


def bake(plans, out):
    """Pasa los planos al formato que lee `AnnexMosaic` (Pelican4Ever.Core/World/AnnexMosaics.txt)."""
    lines = ["@ # Generado por tools/TileAdvisor (bake). No editar a mano: ver docs/anexos-ventanas-recorte.md"]
    for kind in RECIPES:
        for side in SIDES:
            d = json.loads((Path(plans) / f"{kind}_{side}.plan.json").read_text())
            src = [tuple(s) for s in d["src"]]
            order = {s: i for i, s in enumerate(dict.fromkeys(src))}
            lines += [f"@ {kind}_{side}", *(f"s {m} {x} {y}" for m, x, y in order)]
            for y in range(32):
                runs = [(order[k], len(list(g))) for k, g in groupby(src[y * 40:y * 40 + 40])]
                lines.append("r " + " ".join(f"{k}*{n}" for k, n in runs))
            lines += ["t " + " ".join(map(str, t)) for t in sorted(d["tiles"], key=lambda t: (t[0], t[2], t[1]))]
            lines += [f"p {k} {v}" for k, v in d["props"].items()]
    Path(out).write_text("\n".join(lines) + "\n", encoding="utf-8")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--vanilla", required=True)
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("compose")
    c.add_argument("kind")
    c.add_argument("--side", choices=SIDES)
    c.add_argument("--out", required=True)
    b = sub.add_parser("bake")
    b.add_argument("plans"), b.add_argument("--out", required=True)
    a = sub.add_parser("audit")
    a.add_argument("map")
    s = sub.add_parser("suggest")
    s.add_argument("map"), s.add_argument("layer"), s.add_argument("x", type=int), s.add_argument("y", type=int)
    args = ap.parse_args()
    if args.cmd == "bake":
        return bake(args.plans, args.out)
    if args.cmd == "compose":
        Path(args.out).mkdir(parents=True, exist_ok=True)
        kinds = list(RECIPES) if args.kind == "all" else args.kind.split(",")
        jobs = [(args.vanilla, k, sd, args.out) for k in kinds for sd in SIDES if args.side in (None, sd)]
        adv = _advisor(args.vanilla)                        # los procesos hijos heredan lo aprendido
        for name in {n for k in kinds for n in SOURCES[k]}:
            adv.look(name)
        with ProcessPoolExecutor(max_workers=8, mp_context=get_context("fork")) as ex:
            for line in ex.map(_one, jobs):
                print(line, flush=True)
        return
    set_sheet_dirs(args.vanilla)
    adv, m = Advisor(args.vanilla), GameMap.load(args.map)
    if args.cmd == "audit":
        for i in adv.audit(m):
            print(*i)
    else:
        for t, v, k, score in adv.suggest(m, args.layer, args.x, args.y):
            print(f"{'vacío' if t is None else ':'.join(map(str, t)):40s} respaldan {v}/{k} vecinos  puntuación {score}")


if __name__ == "__main__":
    main()
