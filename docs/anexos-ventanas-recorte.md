# Planos 40×32 y Entradas de los 24 Anexos

> Cada anexo es un mosaico de casillas vanilla con su pila de capas completa ([ADR-0022](adr/0022-annex-vanilla-mosaics.md)). Las reglas de entrada, colisión y migración siguen en [ADR-0009](adr/0009-annex-vanilla-composition.md). Los planos están en [`AnnexMosaics.txt`](../Pelican4Ever.Core/World/AnnexMosaics.txt); los mapas ya montados se abren en Tiled desde [`maps/tmx`](mapas-tmx-paralelos.md).

## Tabla de los 8 Tipos y sus 3 Entradas

La entrada `North` está en el borde sur del anexo ($y=31$), la `East` en el borde oeste ($x=0$) y la `South` en el borde norte ($y=0$). Siempre mide dos casillas.

| Tipo de anexo | Mapa principal | Entrada `North` | Entrada `East` | Entrada `South` | Alcanzables N · E · S | Composición |
| --- | --- | --- | --- | --- | --- | --- |
| **Huerto Estándar (`Standard`)** | `Maps/Farm` | $x = 25..26$ | $y = 18..19$ | $x = 22..23$ | 668 · 646 · 654 | Acantilado y arboleda al norte, talud al oeste, valla con cerezos al este, seto al sur. Estanque interior. |
| **Remanso Fluvial (`Fishing`)** | `Maps/Farm_Fishing` | $x = 25..26$ | $y = 8..9$ | $x = 4..5$ | 660 · 639 · 629 | Isla grande, que ocupa casi todo el recorte, e islote unidos por un puente. El río cierra los cuatro lados. |
| **Franja Forestal (`Foraging`)** | `Maps/Farm_Foraging` | $x = 26..27$ | $y = 14..15$ | $x = 26..27$ | 668 · 657 · 612 | Claro rodeado de bosque denso. Cuatro tocones de madera noble renovables. |
| **Cantera de Minerales (`Mining`)** | `Maps/Farm_Mining` | $x = 24..25$ | $y = 19..20$ | $x = 15..16$ | 616 · 625 · 620 | Acantilado continuo al norte con la arboleda asomando encima. Meseta con la cantera y su escalera; huerto y estanque abajo. |
| **Coto Salvaje (`Combat`)** | `Maps/Farm_Combat` | $x = 16..17$ | $y = 14..15$ | $x = 16..17$ | 583 · 592 · 474 | Acantilado al norte y bosque de pinos al este. Lago en Sur; estanque en Norte y Este. |
| **Cuadrante Mixto (`FourCorners`)** | `Maps/Farm_FourCorners` | $x = 13..14$ | $y = 5..6$ | $x = 13..14$ | 569 · 674 · 636 | Escalera entre cerezos, bancal al este, estanque al oeste y cantera al sureste. |
| **Pasto de Pradera Azul (`Ranching`)** | `Maps/Farm_Ranching` | $x = 23..24$ | $y = 20..21$ | $x = 23..24$ | 487 · 432 · 414 | Cascada y río al noroeste, pradera vallada. |
| **Costa Tropical (`Beach`)** | `Maps/Farm_Island` | $x = 11..12$ | $y = 20..21$ | $x = 11..12$ | 697 · 678 · 452 | Isla de arena. En Sur se baja a la playa por una escalera desde el bosque. |

Las alcanzables se cuentan sobre el mapa base, sin maleza ni objetos.

## Reglas de Dibujo

1. **El borde se ve.** El paso lo corta un acantilado, un seto, una valla, un árbol o agua, y el decorado sigue por detrás hasta el límite del mapa.
2. **La casilla se copia entera.** `Back`, `Buildings`, `Front`, `AlwaysFront` y `Paths` vienen juntas del mismo sitio, así que las copas quedan en `AlwaysFront`/`Front` y los troncos en `Buildings`, como en vanilla.
3. **Las uniones salen del juego.** Dos tiles solo se tocan si ya lo hacen en algún mapa exterior vanilla. Las excepciones se revisan a ojo.
4. **Un tile transparente también es un muro invisible.** `Buildings` 16 corta el paso sin dibujar nada: solo vale con una copa, un arbusto o flores encima. La auditoría lo avisa como `muro`; `INVISIBLE_WALL` no puede verlo porque no mira los gráficos.
5. **La entrada queda libre.** La boca y su corredor no admiten edificios ni brotes.

## Antes y Después

Medido con `TileAdvisor` sobre los mapas exportados por el generador anterior y por el actual, sumando las tres variantes de cada tipo.

| Tipo | Casillas de muro invisible | Vecindades que vanilla no usa | Casillas alcanzables |
| --- | --- | --- | --- |
| `Standard` | 122 → 0 | 117 → 20 | 1995 → 1968 |
| `Fishing` | 12 → 0 | 6 → 4 | 1419 → 1928 |
| `Foraging` | 187 → 0 | 209 → 11 | 1833 → 1937 |
| `Mining` | 326 → 0 | 195 → 21 | 1893 → 1861 |
| `Combat` | 258 → 0 | 390 → 30 | 2602 → 1649 |
| `FourCorners` | 9 → 0 | 301 → 92 | 1653 → 1879 |
| `Ranching` | 209 → 0 | 305 → 79 | 2205 → 1333 |
| `Beach` | 233 → 0 | 345 → 20 | 2607 → 1827 |
| **Total** | **1356 → 0** | **1868 → 277** | **16207 → 14382** |

La primera columna no cuenta los tiles transparentes de `Buildings` (regla 4). Con ese criterio tampoco queda ninguna, ni casillas de `Buildings` con un tile de suelo que parece pisable: las que había se han abierto o las tapa un arbusto.

Las vecindades que quedan son sobre todo suelo mate bajo decorado, arbustos añadidos a mano para cerrar huecos o combinaciones correctas que ningún mapa del juego llega a usar. `Ranching`, `Beach` y `Combat` pierden más suelo porque antes el jugador podía andar hasta el mismo límite del mapa.

## Cómo Cambiar un Anexo

Todo se ejecuta desde la raíz del repositorio. Hacen falta Python 3 con `numpy`, `scipy` y `Pillow`, y el juego instalado. `<tmp>` es una carpeta fuera del repositorio: contiene gráficos del juego.

```bash
# 1. Volcar los mapas vanilla de los que aprende el recomendador (una vez)
dotnet run --project tools/MapRenderer -c Release -- exportvanilla --out <tmp>/vanilla
# 2. Componer un tipo, o "all": deja PNG, plano, zonas alcanzables y avisos
python3 tools/TileAdvisor --vanilla <tmp>/vanilla compose Standard --out <tmp>/planos
# 3. Preguntar qué tile encaja en una casilla
python3 tools/TileAdvisor --vanilla <tmp>/vanilla suggest <mapa.json> Back 12 8
# 4. Pasar los 24 planos al mod y volver a exportar los TMX
python3 tools/TileAdvisor --vanilla <tmp>/vanilla bake <tmp>/planos --out Pelican4Ever.Core/World/AnnexMosaics.txt
dotnet run --project tools/MapRenderer -c Release -- exporttmx --out maps/tmx
```

- **Mover o añadir un elemento:** edita las piezas del tipo en [`recipes.py`](../tools/TileAdvisor/recipes.py). `lock=True` impide que la reparación automática lo toque.
- **Rematar una casilla:** añádela a `TILES` en el mismo fichero.
- **Mirar siempre el PNG a tamaño real.** Los avisos `partido` y `vecindad` señalan dónde mirar, no deciden: un tronco sin copa puede pasar y una orilla correcta puede avisar.
- Tras `bake` hacen falta los 24 planos en la carpeta. Si cambia el dibujo de un anexo ya publicado, sube `AnnexAssignment.CurrentMapVersion` para que migre.
