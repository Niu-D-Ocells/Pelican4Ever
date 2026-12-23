"""Recetas de los 24 anexos: qué trozo vanilla ancla cada esquina, cada borde y cada elemento interior."""
from composer import Piece as P, Recipe

ENTRY = {
    ("Standard", "North"): (25, 30), ("Standard", "East"): (1, 18), ("Standard", "South"): (22, 1),
    ("Fishing", "North"): (25, 30), ("Fishing", "East"): (1, 8), ("Fishing", "South"): (4, 1),
    ("Foraging", "North"): (26, 30), ("Foraging", "East"): (1, 14), ("Foraging", "South"): (26, 1),
    ("Mining", "North"): (24, 30), ("Mining", "East"): (1, 19), ("Mining", "South"): (15, 1),
    ("Combat", "North"): (16, 30), ("Combat", "East"): (1, 14), ("Combat", "South"): (16, 1),
    ("FourCorners", "North"): (13, 30), ("FourCorners", "East"): (1, 5), ("FourCorners", "South"): (13, 1),
    ("Ranching", "North"): (23, 30), ("Ranching", "East"): (1, 20), ("Ranching", "South"): (23, 1),
    ("Beach", "North"): (11, 30), ("Beach", "East"): (1, 20), ("Beach", "South"): (11, 1),
}


def opening(kind, side):
    x, y = ENTRY[kind, side]
    return {"North": ((x, 31), (x + 1, 31)), "South": ((x, 0), (x + 1, 0)), "East": ((0, y), (0, y + 1))}[side]


def clearance(kind, side):
    """Las 2 casillas de ancho del paso, tres hacia dentro."""
    x, y = ENTRY[kind, side]
    return {"North": tuple((x + i, y - j) for i in (0, 1) for j in range(3)),
            "South": tuple((x + i, y + j) for i in (0, 1) for j in range(3)),
            "East": tuple((x + j, y + i) for i in (0, 1) for j in range(3))}[side]


def west_gap(y, m="Farm"):
    """Paso por el oeste entre dos resaltes del acantilado izquierdo de la granja (x=4..6 de la meseta, filas 22..34)."""
    return [P(m, (4, 26), (0, y - 9), (3, 10), grow=6, lock=True), P(m, (4, 22), (0, y + 1), (3, 8), grow=4, lock=True)]


def corner_se(m="Farm"):
    """Esquina sureste de la granja: ribazo, árboles y el remanso cerrado tras el acantilado."""
    return P(m, (73, 57), (33, 24), (7, 8))


def soil(dst, src=(12, 38), m="Farm"):
    """Tierra abierta de relleno: un ancla mínima que puede crecer por todo el interior."""
    return P(m, src, dst, (1, 1), pull=0.01)


def standard(side):
    ps = [
        soil((8, 14)), soil((30, 20), (50, 30)),
        P("Farm_Combat", (0, 26), (0, 0), (3, 8), lock=True) if side == "East" else P("Farm", (0, 0), (0, 0), (3, 13)),
        P("Farm", (14, 0), (9, 0), (8, 7)),
        P("Farm_Mining", (77, 0), (37, 0), (3, 10)),
        P("Farm", (77, 36), (37, 14), (3, 7)),
        P("Farm", (70, 28), (25, 16), (6, 6), grow=1),
    ]
    if side == "North":
        ps += [P("Farm", (37, 61), (22, 28), (8, 4)), corner_se()]
    else:
        ps += [P("Farm", (73, 57), (33, 24), (7, 8)), P("Farm", (16, 61), (14, 28), (8, 4))]
    if side == "South":
        ps.append(P("Farm", (38, 0), (20, 0), (6, 8), grow=10))
    if side == "East":
        ps += [P("Farm", (13, 4), (26, 4), (6, 4), lock=True), P("Farm_Mining", (37, 4), (32, 4), (2, 3), lock=True),
               P("Farm_Mining", (74, 4), (34, 4), (3, 3), lock=True), P("Farm_Mining", (75, 7), (35, 7), (2, 1), lock=True)]      # el acantilado llega entero a la valla
        ps += west_gap(18) + [P("Farm", (0, 59), (0, 26), (12, 6))]
    else:
        ps.append(P("Farm", (0, 58), (0, 25), (4, 7)))
    return ps


def fishing(side):
    F = "Farm_Fishing"
    ps = [
        P(F, (26, 43), (4, 18), (30, 9)),                  # isla grande: la mitad sur, en su sitio del recorte
        P(F, (32, 35), (13, 2), (12, 6)),                  # y su orilla norte, subida ocho filas para ganar tierra al río
        P(F, (48, 35), (26, 2), (10, 6)),
        P(F, (19, 11), (12, 7), (3, 3)),                   # orilla oeste sobre el canal que la separa del islote
        P(F, (55, 42), (33, 9), (4, 6)),                   # orilla este, de una pieza
        P(F, (55, 43), (33, 18), (4, 8)),
        soil((24, 11), (45, 42), F),
        P(F, (24, 37), (2, 12), (5, 5)),                   # puente entre islas, en su sitio del recorte
        P(F, (25, 29), (3, 4), (5, 8)),                    # isla noroeste
        P(F, (25, 1), (14, 0), (4, 2), pull=0.01),         # agua abierta para cada borde
        P(F, (74, 38), (37, 6), (3, 20), pull=0.01),
        P(F, (36, 57), (6, 30), (2, 2), pull=0.01),
        P(F, (71, 60), (33, 29), (7, 3), pull=0.01),
        P(F, (0, 26), (0, 16), (2, 8), pull=0.01),
        P(F, (70, 30), (24, 0), (6, 2), pull=0.01),
    ]
    if side == "North":
        ps.append(P(F, (45, 50), (23, 28), (6, 4), grow=4, lock=True))                 # puente al sur
    if side == "South":
        ps.append(P(F, (39, 0), (3, 0), (4, 6), grow=2, lock=True))                    # el puente norte de la granja
    if side != "South":
        ps.append(P(F, (17, 24), (0, 0), (2, 2), pull=0.01))
    if side != "East":                                     # el islote conserva su orilla oeste
        ps += [P(F, (16, 30), (0, 5), (3, 4)) if side == "North" else P(F, (16, 32), (0, 8), (3, 2)), P(F, (16, 35), (0, 10), (3, 3))]
    if side == "East":
        ps += [P(F, (8, 44), (0, 7), (4, 4), grow=5)]
    return ps


def foraging(side):
    F = "Farm_Foraging"
    ps = [
        soil((26, 14), (28, 20), F),
        P(F, (3, 18), (3, 6), (13, 6)),                    # claro del noroeste
        P(F, (4, 30), (4, 16), (10, 9)),
        P(F, (0, 42), (0, 28), (6, 4)),
        P(F, (0, 14), (0, 0), (8, 3)),
        P(F, (76, 40), (36, 12), (4, 8)),
        P(F, (77, 0), (37, 0), (3, 3)),
        P(F, (76, 60), (36, 28), (4, 4)),
    ]
    if side == "North":
        ps.append(P(F, (38, 59), (24, 26), (6, 6)))
    else:
        ps.append(P(F, (30, 59), (20, 26), (6, 6)))
    if side == "South":
        ps += [P(F, (38, 0), (24, 0), (8, 9), grow=8, lock=True), P(F, (30, 3), (22, 3), (2, 5), grow=1, lock=True),
               P(F, (46, 0), (32, 0), (2, 9), grow=3), P(F, (0, 0), (35, 0), (5, 7), grow=6)]
    else:
        ps += [P(F, (22, 0), (20, 0), (8, 6)), P(F, (23, 0), (29, 0), (6, 8))]
    if side == "East":
        ps += [P(F, (8, 21), (0, 11), (4, 3), grow=5), P(F, (6, 36), (0, 15), (4, 4), grow=5)]
    return ps


def mining(side):
    F = "Farm_Mining"
    ps = [
        P(F, (3, 38), (3, 5), (26, 12)),                   # cantera con su talud y escalera
        P(F, (4, 53), (4, 20), (8, 7), grow=3),
        soil((30, 20), (30, 52), F),
        P(F, (77, 0), (37, 0), (3, 8)),
        P(F, (77, 30), (37, 12), (3, 8)),
        P("Farm", (14, 3), (8, 0), (6, 5)),                # acantilado del norte, con la hierba de la meseta asomando encima
        P("Farm", (0, 3), (0, 0), (3, 10)),
    ]
    if side == "North":
        ps += [P(F, (37, 61), (21, 28), (7, 4)), corner_se()]
    else:
        ps += [P(F, (17, 61), (17, 28), (8, 4)), corner_se()]
    if side == "South":
        ps.append(P("Farm", (38, 3), (13, 0), (6, 5), grow=8))
    if side == "East":
        ps += west_gap(19) + [P("Farm", (4, 24), (0, 8), (3, 2), lock=True), P("Farm", (0, 59), (0, 26), (12, 6))]      # la copa del cerezo, entera
    else:
        ps.append(P(F, (0, 58), (0, 25), (4, 7)))
    return ps


def combat(side):
    F = "Farm_Combat"
    ps = [
        soil((14, 14), (36, 20), F), soil((24, 20), (55, 48), F),
        P(F, (76, 26), (36, 12), (4, 6)),
        P(F, (72, 44), (32, 20), (8, 12)),
        P(F, (49, 0), (31, 0), (9, 10)),                   # el acantilado muere entre la valla y los árboles
        P(F, (22, 0), (22, 0), (8, 6)),
    ]
    if side == "East":
        ps += [P(F, (0, 0), (0, 0), (5, 6)), P("Farm", (4, 30), (0, 9), (3, 6), lock=True, grow=6),
               P("Farm", (4, 22), (0, 15), (3, 8), lock=True, grow=4)]
    else:
        ps += [P(F, (0, 0), (0, 0), (3, 9))]
    if side == "South":
        ps += [P(F, (0, 34), (0, 8), (4, 9), lock=True), P(F, (0, 43), (0, 17), (5, 8)), P(F, (18, 47), (8, 19), (11, 13)), P(F, (31, 59), (20, 27), (9, 5), lock=True), P(F, (38, 0), (14, 0), (6, 8), grow=10)]
    else:
        ps.append(P("Farm", (70, 28), (19, 16), (6, 6), grow=1, lock=True))      # estanque; el Sur ya tiene el lago
        ps += [P("Farm", (0, 58), (0, 25), (4, 7)), P("Farm", (37, 61), (13, 28), (8, 4)) if side == "North" else P("Farm", (16, 61), (14, 28), (8, 4))]
    return ps


def fourcorners(side):
    F = "Farm_FourCorners"
    ps = [
        P(F, (32, 43), (12, 18), (4, 9)), P(F, (36, 43), (16, 18), (12, 9), lock=True), P(F, (36, 52), (16, 27), (10, 3)),     # escalera entre cerezos
        P(F, (46, 30), (26, 7), (10, 12)),                 # bancal este
        P(F, (50, 65), (29, 20), (4, 12), lock=True),      # cantera de tierra oscura y el ribazo que la cierra
        P(F, (58, 65), (33, 20), (5, 12), lock=True),
        P("Farm", (70, 28), (5, 18), (6, 6), grow=1, lock=True),   # estanque de la granja base: el de este mapa va pegado a una loma
        P(F, (77, 8), (37, 0), (3, 7)),
        P(F, (77, 50), (37, 17), (3, 6)),
        soil((8, 14), (12, 20), F),
    ]
    if side == "East":
        ps += [P(F, (14, 3), (0, 0), (8, 6)), P("Farm", (4, 22), (0, 6), (3, 8), grow=4), P("Farm", (0, 58), (0, 25), (12, 7))]
    else:
        ps += [P(F, (0, 0), (0, 0), (3, 13)), P("Farm", (0, 58), (0, 25), (4, 7))]
    if side == "North":
        ps += [P(F, (14, 0), (9, 0), (8, 7)), P("Farm", (37, 61), (10, 28), (5, 4), lock=True)]
    if side == "South":
        ps.append(P("Farm", (38, 0), (11, 0), (6, 8), grow=10))
    return ps


def ranching(side):
    F = "Farm_Ranching"
    ps = [
        P(F, (50, 14), (12, 12), (14, 8)),                 # tierra bajo la cascada
        P(F, (38, 2), (0, 2), (10, 16)),                   # cascada y el río que se va por el oeste
        P(F, (92, 24), (32, 10), (8, 10)),
        P(F, (92, 66), (32, 23), (8, 9)),
        P(F, (14, 66), (4, 23), (8, 9)),
    ]
    ps.append(P(F, (48, 64), (19, 21), (10, 11)) if side == "North" else P(F, (30, 66), (17, 23), (10, 9)))
    if side != "East":
        ps.append(P(F, (10, 20), (0, 17), (7, 3), grow=1, lock=True))      # orilla sur del río
    if side == "South":
        ps += [P(F, (61, 0), (21, 0), (8, 12), lock=True), P(F, (50, 0), (12, 0), (7, 9)), P(F, (77, 0), (32, 0), (8, 8))]
    else:
        ps += [P(F, (50, 0), (12, 0), (8, 9)), P(F, (77, 0), (27, 0), (9, 8))]
    if side == "East":
        ps += [P("BusStop", (28, 18), (0, 16), (5, 5), grow=5), P("BusStop", (28, 25), (0, 21), (5, 7), grow=5)]
    else:
        ps.append(P(F, (6, 63), (0, 20), (5, 12), grow=3))
    return ps


def beach(side):
    F = "Farm_Island"
    ps = [
        soil((20, 18), (40, 30), F),
        P(F, (91, 32), (35, 11), (5, 8)),
        P(F, (62, 80), (20, 26), (10, 6)),
        P(F, (92, 86), (37, 28), (3, 4)),
        P(F, (56, 2), (18, 0), (14, 10)) if side != "South" else P(F, (30, 2), (1, 2), (8, 10)),
    ]
    if side == "North":
        ps += [P(F, (12, 36), (0, 12), (5, 6)), P(F, (79, 85), (8, 26), (8, 6), lock=True)]
    if side == "South":
        ps += [P(F, (37, 0), (8, 0), (8, 17), lock=True), *(P(F, (36, 11), (x, 11), (3, 6), lock=True) for x in (0, 3)), P(F, (35, 11), (6, 11), (2, 4)), P(F, (64, 80), (7, 21), (4, 4), grow=12), P(F, (5, 9), (1, 17), (4, 5), grow=5)]
    if side == "East":
        ps += [P(F, (12, 36), (0, 12), (3, 4), grow=2), P(F, (64, 80), (0, 21), (4, 4), grow=8)]
    return ps


RECIPES = {"Standard": standard, "Fishing": fishing, "Foraging": foraging, "Mining": mining,
           "Combat": combat, "FourCorners": fourcorners, "Ranching": ranching, "Beach": beach}
OUT = "spring_outdoorsTileSheet"
OUT2 = "spring_outdoorsTileSheet2"
ISLAND = "spring_island_tilesheet_1"
# Propiedades de mapa con coordenadas propias del plano: el rumor de la cascada del rancho.
PROPS = {"Ranching": {"BrookSounds": "9 11 4"}}


def _put(layer, tile, *cells):
    """Remate: el mismo tile de exteriores (o vacío) en varias casillas."""
    return {(layer, x, y): None if tile is None else (OUT, tile) for x, y in cells}


def _bush(x, y, top="Buildings"):
    """Arbusto entero de 2x2 con la esquina en (x, y): un cierre que se ve. Con `top="Front"` se pasa por detrás."""
    return {**_put(top, 88, (x, y)), **_put(top, 89, (x + 1, y)), **_put("Buildings", 113, (x, y + 1)), **_put("Buildings", 114, (x + 1, y + 1))}


# Lindero de tierra y césped junto al seto del sureste (Rancho este y sur).
_HEDGE = {**_put("Back", 178, (27, 20)), **_put("Back", 251, (28, 20), (29, 20), (30, 20)),
          **_put("Back", 228, (27, 21), (27, 22), (27, 23), (27, 24)), **_put("Back", 175, (28, 24)), **_put("Buildings", None, (27, 22), (28, 23)),
          # El seto sigue hasta la valla: el césped de al lado cortaba el paso sin que se viera.
          **_bush(30, 21)}
# Donde la arboleda del sur toca el césped de la escalera, la sombra se aclara en dos pasos y un arbusto cierra el paso (Cuadrante este y sur).
_SHADE = {**_put("Back", 327, (16, 29)), **_put("Front", None, (15, 29)),
          **{(l, x, y): (OUT, t) for l in ("Back", "Buildings") for x, t in ((15, 356), (16, 352)) for y in (30, 31)}, **_bush(15, 29)}
# Copa entera del cerezo del suroeste (Estándar y Cantera este).
_CANOPY = {("AlwaysFront", x, 25): (OUT, 18 + x) for x in range(4)}
# Tronco sin copa junto a la valla del este (Estándar este y sur).
_STUMP = {**_put("Front", None, (38, 22)), **_put("Buildings", 16, (38, 23))}
# La valla del oeste llega hasta el agua y cierra la ribera (Rancho norte y sur).
_BANK = {**_put("Buildings", 361, (0, 19)), **_put("Buildings", 386, (0, 20))}
# Los árboles sueltos tras la valla de la cantera pierden el tronco que se quedaba sin copa.
_ORPHANS = {**_put("Front", None, (38, 11), (39, 10)), **_put("Buildings", 16, (38, 12), (39, 11))}
# Bajo la copa del suroeste vanilla esconde un atajo; aquí no lleva a ninguna parte y se cierra.
_BLIND = _put("Buildings", 946, *((7, y) for y in range(25, 31)))
# Lo mismo tras los troncos del noreste: el hueco entre ellos se cierra una casilla más atrás.
_BEHIND = _put("Buildings", 946, (32, 2), *((x, 3) for x in range(30, 34)))
# El canto suelto de un acantilado que no sigue por ningún lado.
_LEDGE = {**_put("Buildings", 16, (34, 0), (34, 1)), **_put("Back", 380, (34, 0)), **_put("Back", 405, (34, 1))}
TILES = {
    # heal() repite la misma mata de hierba a lo largo de la orilla noreste: se dejan sueltas, no en fila.
    ("Fishing", None): _put("Back", 587, (30, 3), (33, 5), (34, 7), (36, 9)),
    ("Fishing", "East"): {**_put("Back", 1246, (6, 26)), ("Back", 7, 26): (OUT2, 834)},      # el ribazo no repite escalón
    # La repisa sobre el talud del este se puede pisar: nada visible la cerraba.
    ("Mining", None): {**_ORPHANS, **_put("Buildings", None, (33, 4), *((x, 5) for x in range(31, 38))), **_put("Back", 351, (39, 10), (39, 11)),
                       # y el césped junto a la escalera baja hasta la tierra sin cortes.
                       **_put("Back", 658, (19, 11)), **_put("Back", 175, (19, 12)), **_put("Back", 704, (20, 12)), **_put("Back", 683, (21, 12))},
    ("Ranching", "East"): {**_HEDGE, **_put("Buildings", None, (13, 10), (26, 6), (34, 5)), **_put("Back", 1246, (2, 18)),
                           **_put("Back", 175, (17, 10), (18, 10), (19, 10)), **_put("Back", 201, (17, 11), (18, 11), (19, 11)), **_put("Back", 202, (20, 11)), **_put("Back", 251, (31, 20), (33, 19)), **_put("Back", 178, (32, 19)),
                           **_put("Back", 253, (32, 20)), **_put("Back", 175, (32, 21))},
    ("Ranching", "South"): {**_HEDGE, **_BANK, **_bush(29, 5), **_put("Buildings", None, (13, 10), (31, 7)), **_put("Back", 1246, (9, 14)),
                            **_put("Back", 175, (30, 8), (29, 10), (30, 10), (29, 11), (30, 11), (29, 12), (30, 12)),
                            **_put("Back", 225, *((31, y) for y in range(8, 13))), **_put("Back", 202, (31, 13)), **_put("Back", 253, (31, 20)), **_put("Back", 228, (31, 19))},
    # El ribazo pequeño termina detrás del arbusto, no cortado a media roca, y dos arbustos siguen el cierre hasta los pinos.
    ("Ranching", "North"): {**_BANK, **_put("Back", 175, (34, 7), (35, 7)), **_bush(35, 6), **_bush(37, 6), **_put("Front", None, (38, 7), (34, 9), (35, 8)),
                            **_put("Buildings", None, (13, 10), (31, 8), (34, 7), (34, 8), (35, 8), (34, 9), (38, 8), (37, 11)),
                            # Junto a la entrada, dos arbustos en lugar de un tronco sin copa; otro asoma tras el cerezo.
                            **_put("Front", None, (27, 29), (28, 29), (27, 30), (28, 30)),
                            **_bush(26, 29), **_bush(28, 29), **_bush(34, 14)},
    ("Combat", "East"): {**_put("Buildings", 394, (2, 22)), **_put("Front", 394, (2, 22)),
                         **_put("Buildings", 419, (2, 23)), **_put("Front", 419, (2, 23))},
    # Franja de arena mojada entre la orilla y la arena seca; la transición la elige heal().
    ("Beach", "South"): {("Back", x, 21 if x < 18 else 22): (ISLAND, 39) for x in range(8, 20)},
    # La esquina pierde el árbol que chocaría con el cerezo, y el cerezo recupera la copa entera.
    ("Standard", "South"): _STUMP,
    # Bajo el cerezo del este va su propio tronco, no el de otro árbol.
    ("Standard", "North"): {**_LEDGE, **_put("Front", None, (37, 20), (38, 20), (39, 20), (37, 21), (38, 21)), **_put("AlwaysFront", 143, (39, 20)), **_put("Front", 168, (39, 21))},
    ("Standard", "East"): {**_LEDGE, **_CANOPY, **_STUMP, **_put("Front", None, *((x, y) for x in (0, 1) for y in range(2, 8))),
                           **{("AlwaysFront", x, y): (OUT, t + x) for y, t in ((6, 19), (7, 44)) for x in range(3)}},
    # El sendero que sube a la cantera junto al talud nace del césped, no de un corte recto.
    ("Mining", "East"): {**_CANOPY, ("Back", 3, 16): (OUT2, 768), **_put("Back", 562, (3, 17)), **_put("Back", 376, (3, 10)), **_put("Back", 175, (3, 11)), **_put("Back", 201, (3, 12)),
                         **_put("Front", None, (0, 7), (1, 7))},
    # La boca sur de la cantera pisa la misma tierra oscura que la cantera, no la clara de la granja.
    ("Mining", "South"): {**{("Back", x, y): (OUT, 556) for x in range(14, 18) for y in range(5)},
                          **_put("Back", 350, (39, 22)), **_put("Back", 326, (39, 23))},
    # El acantilado del norte acaba en su canto redondeado antes de la valla.
    ("Combat", None): {("Buildings", 33, 4 + i): (OUT, t) for i, t in enumerate((469, 494, 519, 544))}
                        | _put("Back", 351, (33, 2), (33, 3), (33, 4)) | _put("Back", 175, (34, 5)) | _put("Buildings", 16, (33, 2), (33, 3), (37, 13))
                        # Arbusto entero junto al talud del este: antes quedaba medio y un hueco que no se podía pisar.
                        | _bush(35, 12, "Front"),
    # El bancal este muere contra la meseta, sin escalón hueco,
    # y el bosque del sureste se asoma al ribazo con su orla de hojas, no cortado a escuadra.
    ("FourCorners", None): {**{k: v for x, y, leaf in ((27, 27, 1044), (28, 27, 1069), (26, 28, 1044), (27, 28, 1069), (26, 29, 1069), (27, 29, 1070),
                                                       (26, 30, 1070), (26, 31, 1070), (26, 27, 1018))
                               for k, v in ((("AlwaysFront", x, y), leaf and (OUT, leaf)), (("Buildings", x, y), (OUT, 16)), (("Back", x, y), (OUT, 587)))},
                            **{("Back", 28, y): (OUT, 587) for y in range(20, 25)},
                            # El escalón junto a la cantera lo tapa un arbusto; el árbol sin base que había encima se quita.
                            **_put("Front", None, *((x, y) for x in (38, 39) for y in (18, 19))), **_put("AlwaysFront", None, (37, 18), (37, 19), (37, 20)),
                            **{(l, 37 + i, y): (OUT, t + i) for l, y, t in (("Front", 20, 13), ("Front", 21, 38), ("Buildings", 22, 63)) for i in range(3)},
                            **_put("Front", None, (38, 22)),
                            **_put("Back", 251, (34, 9), (35, 9), (36, 9)), **_put("Back", 175, (35, 10), (36, 10)),
                            **_put("Buildings", 16, (35, 10), (36, 10)), **_put("Front", None, (35, 10), (36, 10)),
                            **{("Back", x, y): (OUT, 351) for x, y in ((35, 11), (36, 11), (36, 12), (36, 13), (36, 14))},
                            **{("Buildings", x, y): (OUT, 16) for x, y in ((35, 11), (36, 11), (36, 12), (36, 13), (36, 14))},
                            **_bush(35, 10),
                            **{("Buildings", 36, 17 + i): (OUT, t) for i, t in enumerate((493, 518, 543))},
                            **{("Back", 36, 17 + i): (OUT, t) for i, t in enumerate((587, 587, 537))}},
    ("FourCorners", "East"): _SHADE,
    ("FourCorners", "South"): _SHADE,
    ("FourCorners", "North"): {(l, 14, y): None for l in ("Front", "AlwaysFront") for y in range(27, 32)},
    ("Foraging", None): _BLIND,
    ("Foraging", "North"): {**_BEHIND, ("Buildings", 30, 5): None, ("Back", 30, 5): (OUT, 405)},
    # La hoja que cuelga sobre el acantilado acaba en flecos, la sombra acaba al pie de la roca y el lindero hace una sola muesca.
    ("Foraging", "South"): {**_put("AlwaysFront", 968, (23, 4)), **_put("Back", 376, (22, 7), (23, 7)), **_put("Back", 377, (24, 7)), **_put("Back", 175, (23, 8), (24, 8)),
                            **_put("Back", 587, (33, 23), (33, 24), (33, 25), (32, 24)), **_put("Back", 228, (34, 23), (34, 24)), ("Back", 34, 25): (OUT2, 740)},
    ("Foraging", "East"): {**_BEHIND, **_put("Back", 350, (31, 7)), ("Buildings", 30, 5): None, ("Back", 30, 5): (OUT, 403),
                           ("AlwaysFront", 0, 13): (OUT, 966), ("Back", 0, 13): (OUT, 1120)},
}
# Lo que un tipo no quiere heredar aunque encaje.
CHERRIES = (("Farm_Fishing", 13, 0, 8, 16), ("Farm_Fishing", 0, 14, 8, 9), ("Farm_Fishing", 7, 20, 9, 11))
MEADOW = (("Farm_Island", 14, 60, 46, 40), ("Farm_Island", 19, 42, 41, 18))
PLATEAU = (("Farm_Island", 25, 0, 27, 18),)
AVOID = {("Fishing", None): CHERRIES + (("Farm_Fishing", 0, 30, 8, 20),), ("Beach", None): MEADOW, ("Beach", "North"): PLATEAU, ("Beach", "East"): PLATEAU}
# Mapas donde buscar parches para las costuras malas de cada tipo.
SOURCES = {
    "Standard": ["Farm", "Farm_Mining", "Farm_Combat", "Farm_FourCorners"],
    "Fishing": ["Farm_Fishing"],
    "Foraging": ["Farm_Foraging", "Farm_Combat", "Woods"],
    "Mining": ["Farm_Mining", "Farm", "Farm_FourCorners", "Farm_Combat"],
    "Combat": ["Farm_Combat", "Farm", "Farm_FourCorners"],
    "FourCorners": ["Farm_FourCorners", "Farm", "Farm_Mining"],
    "Ranching": ["Farm_Ranching", "Farm", "Forest", "BusStop"],
    "Beach": ["Farm_Island"],
}


def recipe(kind, side):
    return Recipe(RECIPES[kind](side), opening(kind, side), clearance(kind, side), {**TILES.get((kind, None), {}), **TILES.get((kind, side), {})}, AVOID.get((kind, None), ()) + AVOID.get((kind, side), ()))
