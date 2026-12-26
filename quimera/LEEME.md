# Quimera en Pelican 4Ever

* **Estado:** losetas propias y un mapa nuevo listos para revisar (apartado 3); skins, aparcadas (apartado 4). No cambia nada del mod.
* **Fecha:** 2026-12-25, medido sobre `main` (`7040923`)

Quimera es la herramienta que genera, edita y comprueba assets. Esta carpeta guarda cómo se adapta a este mod: encargos, guiones, maestros y decisiones. El mod no la carga.

## 1. La idea

Tres papeles, sin mezclarlos:

| Quién | Qué hace |
|---|---|
| **Quimera** | Recibe el encargo, genera o edita, guarda cada versión y no deja pasar lo que incumple las reglas |
| **`tools/TileAdvisor`** | Sabe qué losetas se tocan en el juego. Compone y audita los mapas. Se queda donde está: Quimera le pregunta, no lo copia |
| **Una persona** | Mira a tamaño real, elige y aprueba |

Todo asset recorre el mismo camino: **encargo → propuesta → comprobación automática → revisión a ojo → prueba en el juego → PR**.

## 2. Qué hay y cómo se hace cada cosa

| Familia | Medidas | Cómo se haría | Qué falta |
|---|---|---|---|
| **Objetos y edificios:** puesto del mercado, quiosco Joja, altar Junimo | 48×64 y 16×32, con brillo nocturno aparte; el puesto, además, con cuatro estaciones y mercancía | El modelo local propone la pieza base con las del mod como referencia. Estaciones, brillo y mercancía salen de esa base, no se generan sueltos | **Conjuntos** |
| **Losetas propias:** piedra y madera | 16×16, en hoja de 256×192 por estación | Hechas: apartado 3 | Verlas en el juego |
| **Personajes:** Dr4co y Putre | 126 cuadros de 24×32, en dos hojas de 144×672 | Pocas poses maestras y una plantilla que las reparte. Generar 126 cuadros sueltos daría 126 personajes parecidos | **Plantilla de hoja** |
| **Retratos** | 64×64 y 256×256 | Generar grande, reducir y retocar | Nada nuevo |
| **Menús** | Usan los gráficos del juego | Dejarlos así, salvo iconos propios de 16×16 | Nada nuevo |
| **Mapas** | 29 dibujos: 24 anexos de 40×32, 3 puentes, granja y pueblo | Componer con TileAdvisor, trazar caminos propios encima y auditar | **Auditor de la casa** |
| **Capturas y GIF** | 1200×583 a 1200×720 | Vestir capturas reales, también por idiomas | Nada nuevo |

El mod no tiene sonidos propios, así que quedan fuera.

## 3. Losetas y mapas

### Lo que hay hecho

**Losetas:** `losetas/` guarda piedra y madera en las cuatro estaciones, con 188 losetas por hoja. El borde es transparente y van en `Back2` y `Back3`, encima del suelo del juego: sirven sobre hierba, tierra o nieve y no llevan ningún gráfico suyo. Todas las parejas que pueden tocarse casan.

**Mapa:** `mapas/P4E_Claro.tmx`, un claro de bosque de 40×32 con estanque, plaza, tarima y salidas al sur y al este. El terreno son casillas de las granjas del juego, sobre todo `Farm_Foraging`, que elige TileAdvisor; los caminos son nuestros.

| Comprobado | Resultado |
|---|---|
| Avisos del auditor | 18; el mapa original del juego, con la misma medida, da 61 |
| Camino pisable | 164 de 164 casillas, contando solo el terreno |
| Salidas | Se llega a las dos |

**Para cambiarlo:** en Tiled se pinta en bruto con cualquier loseta de la hoja, y la herramienta `camino` de Quimera pone el borde que toca. El plano de los caminos está en `mapas/escribir.py`, y el terreno, en `mapas/componer.py`.

**Para rehacerlo:** cada guion lleva su orden en la cabecera. Hacen falta los mapas del juego que saca `exportvanilla`, que no se suben.

**Falta decidir:** el código del mod renunció a las baldosas (`GetPathTileInfo` y su prueba), así que ponerlas en la plaza o los puentes es cambiar esa decisión. El claro tampoco tiene sitio en el mod: ni nombre, ni avisos de paso (`Warp`).

### El recorrido

1. **Encargo:** «cierra el hueco del seto en `Standard_East`».
2. **Propuesta:** Quimera señala la zona y pide opciones a TileAdvisor, `suggest` para una casilla o `compose` para el mapa entero.
3. **Comprobación:** TileAdvisor audita el antes y el después. Solo cuentan los avisos nuevos.
4. **Revisión:** lámina con el antes, el después y los avisos marcados.
5. **Salida al código:** `recipes.py` para los anexos; `HostFarmRetouches`, `BridgeRetouches` y `TownRetouches` para el resto. **Nunca el TMX,** que es un espejo y el mod no lo lee.
6. **Cierre:** `bake`, `exporttmx` con 0 fallos, `dotnet test` y una vuelta por el mapa en el juego.

### Lo que se ha medido

Un adaptador de prueba pasa los TMX del repositorio a TileAdvisor. Los 29 se auditan en 8 segundos, y los 24 anexos suman 277 vecindades inéditas: la misma cifra que da `docs/anexos-ventanas-recorte.md`.

**Hay que restar el original.** El mapa del pueblo sin tocar ya da 146 avisos. Estas son las casillas con avisos que añade el mod:

| Mapa | Vecindades inéditas | Objetos partidos |
|---|---|---|
| Pueblo | 144 | 60 |
| Puente abierto | 75 | 52 |
| Granja principal | 61 | 12 |

Un aviso dice dónde mirar; no siempre es un fallo.

**El recomendador propone, no decide.** Acierto al adivinar una casilla de un mapa que no ha visto (400 por capa):

| Mapa | Suelo: primera / entre cinco | `Buildings` | `Front` |
|---|---|---|---|
| Cantera | 65 % / 87 % | 80 % / 96 % | 76 % / 96 % |
| Bosque | 70 % / 89 % | 58 % / 80 % | 35 % / 46 % |
| Pueblo | 72 % / 87 % | 50 % / 66 % | 40 % / 49 % |
| Playa | 0 % | 0 % | 0 % |

La playa da cero porque ningún otro mapa usa su hoja. **Con una loseta nueva pasa lo mismo: el recomendador no la conoce.**

### Losetas nuevas

Cada loseta propia declara a cuál del juego se parece: «me comporto como la 587 de `spring_outdoorsTileSheet`». TileAdvisor le aplica las vecindades de esa, y Quimera comprueba aparte que los bordes casan en píxeles. Así una hoja nueva se puede componer desde el primer día. Está sin probar.

## 4. Skins: la prueba con Dr4co y Putre

**Todavía no hay un modelo que sirva.** La plantilla sí funciona.

`skins/plantilla.py` desmonta una hoja en sus poses, la vuelve a montar y avisa de trozos sueltos. Las cuatro hojas actuales se desmontan y se montan con los píxeles idénticos.

El modelo es FLUX.2 klein 4B con un ajuste propio, entrenado en local solo con cuadros de Dr4co y Putre. Se apartaron 14 poses, 7 de cada uno, para compararlas con las del mod:

| Método | Píxeles iguales | Silueta |
|---|---|---|
| Dejar al personaje quieto | 30 % | 70 % |
| Primer ajuste: imitar la pose del otro (500 pasos) | 21 % | 69 % |
| Títere, sin modelo | **40 %** | 75 % |
| Segundo ajuste: terminar el títere (750 pasos) | 33 % | **78 %** |
| Títere donde es de fiar y segundo ajuste en lo demás | 40 % | 77 % |

- **Primer ajuste:** aprendió a copiar la figura quieta.
- **Títere:** mueve los trozos del personaje como se mueven los del otro. Acierta con la cabeza y el cuerpo, y rompe brazos y piernas.
- **Segundo ajuste:** empieza a levantar los brazos, pero ensucia los colores. Tampoco domina las poses que vio (30 % de píxeles, frente al 47 % del títere), así que le falta entrenamiento.

Para darlo por bueno tiene que superar con claridad al títere y verse bien en movimiento.

**Lo que la prueba no dice:** con dos personajes, cada uno guía al otro. No se sabe si valdría para una skin nueva.

Los guiones de entrenamiento y los pesos están en el taller local, fuera de git, hasta que haya una receta que funcione.

## 5. Qué se construye y dónde

**En Quimera,** porque vale para cualquier proyecto:

1. **Auditor de la casa:** usar la herramienta de un cliente como comprobación, restando los avisos que ya estaban.
2. **Conjuntos:** una pieza con sus derivadas alineadas. Si cambia la base, avisa de cuáles quedan viejas.
3. **Losetas:** hecho, con `quimera losetas` y `camino`.
4. **Plantilla de hoja:** de poses maestras a hoja completa, con los pies en su sitio.

**Aquí, en `quimera/`:** las reglas de cada familia, los encargos y los maestros.

**En el código del mod:** solo lo aprobado, en ramas y PR normales, con sus normas.

## 6. Derechos

Este repositorio es **público**, y eso limita más que la técnica:

| Material | ¿Puede entrar? |
|---|---|
| Lo que genera el modelo local (FLUX.2 klein 4B, Apache 2.0) con piezas propias de referencia | Sí |
| Lo que salga de `gpt-image` | No: está marcado de uso personal |
| Lo que salga de minimodelos entrenados con gráficos de Stardew | No: son personales |
| Gráficos del juego | No se añaden. Los mapas los nombran, no los llevan |
| Usar gráficos del juego como referencia para generar | No, salvo que lo decida una persona |

## 7. Orden

| Fase | Qué | Terminada cuando |
|---|---|---|
| 1 | **Losetas y mapa nuevo:** probarlos en el juego | Se ven y se pisan bien en las cuatro estaciones |
| 2 | **Un objeto completo,** con estaciones y brillo | Se ve bien en el juego de día y de noche |
| 3 | **Skins,** cuando se retomen | Superan al títere y se ven bien en movimiento |

## 8. Visto de paso

- **Camino de piedras:** los mapas exportados cargan su hoja, pero ninguna casilla la usa. Solo tiene una versión, sin estaciones.
- **Puesto del mercado:** no sale en el TMX del pueblo, así que repasando solo ese fichero no se ve cómo encaja.
- **Dr4co llevando algo:** cabeza deformada y una raya suelta en el sexto cuadro. En ese cuadro, Putre tiene los pies separados del cuerpo. Falta verlo en movimiento.
- **Poses de verdad:** cada hoja normal tiene 57 cuadros distintos de 126; las de llevar, 41 (Dr4co) y 38 (Putre). El trabajo real es la mitad de lo que parece.
- **`audit/render`:** contiene mapas dibujados con gráficos del juego. Conviene que una persona decida si deben seguir en un repositorio público.

## 9. Sin comprobar

- No se ha abierto el juego ni compilado el mod.
- Las losetas y el claro no se han abierto en Tiled ni en el juego. Falta ver allí `Back2` y `Back3`, el cambio de estación y el sonido al pisar.
- Las poses de skins son pruebas y no sirven para el mod.
- El acierto del recomendador se midió en cuatro mapas.
