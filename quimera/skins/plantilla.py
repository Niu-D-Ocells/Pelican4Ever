"""De poses sueltas a las dos hojas de una skin (126 cuadros de 24x32), y al revés.

    python3 quimera/skins/plantilla.py desmontar dr4co CARPETA      una imagen por pose distinta
    python3 quimera/skins/plantilla.py montar CARPETA SALIDA        SALIDA_sheet.png y SALIDA_carry_sheet.png
    python3 quimera/skins/plantilla.py revisar SALIDA               lo que no debería pasar
    python3 quimera/skins/plantilla.py mover SALIDA fichero.gif     las animaciones principales, a 4x

Qué cuadro usa cada pose está en plantilla.json. Sale de las skins que ya existen: Dr4co y Putre reparten los cuadros igual.
"""
import json
import sys
from collections import Counter
from pathlib import Path

from PIL import Image

W, H, COLS, CUADROS = 24, 32, 6, 126
VACIOS = {47, 118, 119}                 # el mod no los dibuja (AgentCosmeticsModule)
AQUI = Path(__file__).resolve().parent
SKINS = AQUI.parents[1] / "Pelican4Ever/assets/skins"
HOJAS = {"normal": "_sheet.png", "llevar": "_carry_sheet.png"}
# las secuencias que da el juego al andar; las de herramientas dependen de cada una y se miran cuadro a cuadro
MUEVE = {"anda abajo": [0, 1, 0, 2], "anda lado": [6, 7, 6, 8], "anda arriba": [12, 13, 12, 14]}


def caja(k):
    return (k % COLS * W, k // COLS * H, k % COLS * W + W, k // COLS * H + H)


def cuadros(ruta):
    with Image.open(ruta) as i:
        i = i.convert("RGBA")
    if i.size != (COLS * W, CUADROS // COLS * H):
        raise SystemExit(f"{ruta} mide {i.size} y tiene que medir {(COLS * W, CUADROS // COLS * H)}")
    return [i.crop(caja(k)) for k in range(CUADROS)]


def aprender():
    """Dos cuadros son la misma pose si lo son en todas las skins; la pose lleva el número del primero que la usa."""
    res = {}
    for hoja, cola in HOJAS.items():
        skins, visto = [cuadros(SKINS / f"{n}{cola}") for n in ("dr4co", "putre")], {}
        res[hoja] = [None if k in VACIOS else visto.setdefault(tuple(s[k].tobytes() for s in skins), k) for k in range(CUADROS)]
    return res


def reparto():
    return json.loads((AQUI / "plantilla.json").read_text(encoding="utf-8"))


def desmontar(nombre, carpeta):
    carpeta = Path(carpeta)
    carpeta.mkdir(parents=True, exist_ok=True)
    for hoja, quien in reparto().items():
        cs = cuadros(SKINS / f"{nombre}{HOJAS[hoja]}")
        for k in {q for q in quien if q is not None}:
            cs[k].save(carpeta / f"{hoja}-{k:03d}.png")


def montar(carpeta, salida):
    faltan = []
    for hoja, quien in reparto().items():
        i = Image.new("RGBA", (COLS * W, CUADROS // COLS * H))
        for k, q in enumerate(quien):
            if q is None:
                continue
            r = Path(carpeta) / f"{hoja}-{q:03d}.png"
            if not r.exists():
                faltan.append(r.name)
                continue
            with Image.open(r) as c:
                if c.size != (W, H):
                    raise SystemExit(f"{r.name} mide {c.size} y tiene que medir {(W, H)}")
                i.paste(c.convert("RGBA"), caja(k)[:2])
        i.save(f"{salida}{HOJAS[hoja]}")
    if faltan:
        raise SystemExit(f"faltan {len(set(faltan))} poses: {', '.join(sorted(set(faltan))[:12])}")


def trozos(c):
    """Cuántos trozos sueltos tiene el dibujo y cuánto mide cada uno."""
    a = c.getchannel("A").load()
    quedan, res = {(x, y) for x in range(W) for y in range(H) if a[x, y]}, []
    while quedan:
        pila, n = [quedan.pop()], 0
        while pila:
            x, y = pila.pop()
            n += 1
            for p in [(x + i, y + j) for i in (-1, 0, 1) for j in (-1, 0, 1)]:
                if p in quedan:
                    quedan.remove(p)
                    pila.append(p)
        res.append(n)
    return sorted(res, reverse=True)


def revisar(salida):
    avisos = []
    for hoja, quien in reparto().items():
        cs = cuadros(f"{salida}{HOJAS[hoja]}")
        colores = Counter()
        for k in sorted({q for q in quien if q is not None}):
            c, veces = cs[k], quien.count(k)
            donde = f"{hoja} {k} (sale en {veces})"
            if not c.getchannel("A").getbbox():
                avisos.append(f"{donde}: vacío")
                continue
            if set(c.getchannel("A").get_flattened_data()) - {0, 255}:
                avisos.append(f"{donde}: tiene transparencias a medias")
            t = trozos(c)
            if len(t) > 1:
                avisos.append(f"{donde}: {len(t) - 1} trozo(s) suelto(s), de {', '.join(map(str, t[1:]))} píxeles")
            colores.update(p[:3] for p in c.get_flattened_data() if p[3])
        raros = [c for c, n in colores.items() if n < 5]
        if raros:
            avisos.append(f"{hoja}: {len(raros)} color(es) usados en menos de 5 píxeles")
        print(f"{hoja}: {len(set(quien) - {None})} poses, {len(colores)} colores")
    return avisos


def mover(salida, gif):
    cs = {h: cuadros(f"{salida}{c}") for h, c in HOJAS.items()}
    fotos = []
    for t in range(4):
        f = Image.new("RGBA", (len(MUEVE) * W, len(cs) * H), "#87b874")
        for y, h in enumerate(cs):
            for x, s in enumerate(MUEVE.values()):
                f.alpha_composite(cs[h][s[t]], (x * W, y * H))
        fotos.append(f.convert("RGB").resize((f.width * 4, f.height * 4), 0))
    fotos[0].save(gif, save_all=True, append_images=fotos[1:], duration=180, loop=0)


if __name__ == "__main__":
    orden, *resto = sys.argv[1:] or ["ayuda"]
    if orden == "aprender":
        (AQUI / "plantilla.json").write_text(json.dumps(aprender()) + "\n", encoding="utf-8")
    elif orden == "revisar" and len(resto) == 1:
        fallos = revisar(*resto)
        print("\n".join(fallos) or "sin avisos")
    elif orden in ("desmontar", "montar", "mover") and len(resto) == 2:
        globals()[orden](*resto)
    else:
        raise SystemExit(__doc__)
