# ADR-0022: Anexos como Mosaico de Casillas Vanilla con Borde Visible

* **Estado:** Aceptado (sustituye los puntos 2 y 3 de [ADR-0009](0009-annex-vanilla-composition.md) para los anexos; el resto de ADR-0009 sigue vigente)
* **Fecha:** 2026-12-23
* **Ámbito:** `Pelican4Ever.Core/World/{AnnexMosaic.cs,AnnexMosaics.txt,AnnexValidationLogic.cs}`, `Pelican4Ever/Framework/AnnexMapComposer.cs`, `Pelican4Ever/Modules/AnnexReviewModule.cs`, `tools/{TileAdvisor,MapRenderer}`

## Contexto

La revisión visual de los 24 anexos (Issue #39) encontró tres problemas de raíz en el generador de ADR-0009, que recortaba un rectángulo 40×32 y le injertaba bordes con unas 2900 líneas de reglas por tipo:

1. **Muros invisibles.** El perímetro se cerraba con `Back.Passable = "F"`. En los 24 mapas había 1356 casillas donde el jugador chocaba con algo que no se veía. Ninguna granja vanilla lo hace: cierra con acantilados, setos, vallas o agua y pone el decorado detrás.
2. **Patrones rotos.** 1868 parejas de casillas vecinas no aparecen en ningún mapa exterior del juego.
3. **Copas y objetos partidos.** Al sustituir tiles capa a capa, troncos, vallas y copas perdían su continuación.

## Decisión

1. **Cada casilla del anexo copia la pila completa de capas de una casilla vanilla** (`Back`…`AlwaysFront3` y `Paths`). Una copa nunca se separa de su tronco ni cambia de capa.
2. **El plano es un dato, no código.** `AnnexMosaics.txt` dice, para cada variante, de qué mapa y desplazamiento sale cada casilla, más los remates a mano. Lo escribe `tools/TileAdvisor`; no se edita directamente. `AnnexMapComposer` solo lo monta.
3. **Las costuras las decide el corpus vanilla.** `TileAdvisor` aprende qué tiles se tocan en 21 mapas exteriores del juego, coloca las piezas de la receta y busca por cortes mínimos la unión con menos vecindades inéditas. Lo que quede se remata en `recipes.py`.
4. **Prohibido el muro invisible.** Toda casilla que corta el paso junto a suelo alcanzable tiene un tile en `Buildings` o es agua. `AnnexValidationLogic` lo comprueba (`INVISIBLE_WALL`), igual que las dos casillas de la entrada (`OPENING_WIDTH`), dentro del juego (`AnnexReviewModule`) y al exportar (`exporttmx` falla). `Back.Passable = "F"` solo se añade en agua sin puente y en claros inalcanzables detrás del decorado.
5. **Lo que no cambia:** tamaño 40×32, entradas, llegadas y tocones renovables de `AnnexTemplateCatalog`. El área de mineral de `Mining` es `(5, 5, 21, 6)`: la fila `y=4` la ocupa el pie del acantilado norte.

## Consecuencias

* **Menos suelo útil.** El decorado del borde ocupa sitio de verdad. Las casillas alcanzables pasan de 16207 a 14382 en el conjunto; las que más pierden son Rancho, Playa y Salvaje (tabla en [`anexos-ventanas-recorte.md`](../anexos-ventanas-recorte.md)).
* **Migración.** `AnnexAssignment.CurrentMapVersion` sube a `5`: los anexos ya comprados migran una vez y lo que quede fuera del suelo va al cofre de resguardo (ADR-0009 §5).
* **Compatibilidad.** Host y cliente generan el mapa por separado, así que ambos necesitan la misma versión. La próxima release debe subir `MinCompatibleClientVersion` ([ADR-0012](0012-client-version-compatibility-and-branching.md)).
* **Dependencia de los mapas vanilla.** Un mod que redibuje `Maps/Farm*`, `Maps/Woods`, `Maps/Forest` o `Maps/BusStop` altera los anexos. Recolorear las hojas no afecta.
