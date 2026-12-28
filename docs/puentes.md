# Fichas de los Mapas Puente

* **Estado:** Vigente (especificación viva)
* **Fuente de verdad:** [`HostPlazaLayout`](../Pelican4Ever.Core/World/HostPlazaLayout.cs) (geometría y cadenas), [`doors.json`](../Pelican4Ever/assets/doors.json) (portales), [`MinecartPlazaLogic`](../Pelican4Ever.Core/World/MinecartPlazaLogic.cs) (vagoneta) y el snapshot `pelican-bridge-topology-v1` de [`BridgeMapTopologyBuilder`](../Pelican4Ever.Core/Admin/BridgeMapTopologyContract.cs)
* **Relación:** [ADR-0005](adr/0005-host-plaza-and-bridge-maps.md) (puentes), [ADR-0010](adr/0010-scalable-residences-admission-queue.md) (32 y 64 residencias), [ADR-0011](adr/0011-extended-concurrency-interest-management.md) (aforo), [ADR-0015](adr/0015-voyager-bridge-topology-and-player-state-file.md) (contrato con Voyager)

Hay hasta 15 puentes (`Pelican4Ever_Bridge_1..15`). Todos salen del mismo recorte de `Maps/BusStop`: solo cambian sus vecinos, sus residencias y el destino de su vagoneta. Por eso esta página da primero lo que vale para todos y después lo propio de cada uno.

Las dos tablas de fichas las comprueba `BridgeSheetsDocTests`: si el código cambia, el test falla y muestra la tabla correcta.

## Cadenas

```text
Granja Host ── 1 ── 2 ── 3                      (oeste)
Town, gate de la Herrería (y 66..67) ── 4 ── 6 ── 8 ── 10 ── 12 ── 14
Town, gate del Museo      (y 92..93) ── 5 ── 7 ── 9 ── 11 ── 13 ── 15
```

El número de puentes activos sale de `FarmSlotCount`: `⌈(FarmSlotCount − 4) / 4⌉`, es decir, 3 con `16`, 7 con `32` y 15 con `64`. Con menos de 16 residencias la cadena oeste también se acorta (`12` → 2 puentes, `4` → ninguno).

## Común a los 15 puentes

| Dato | Valor |
| --- | --- |
| Tamaño | 35×30 casillas (`Maps/BusStop` desde `x = 10`) |
| Paso oeste | `x = 0`, `y = 22..25` (4 casillas de warp) |
| Paso este | `x = 34`, `y = 22..25` (4 casillas de warp) |
| Llegada desde el este del puente anterior | `(1, 24)`, mirando al este; desde `Town`, `(1, 23)` o `(1, 24)` según la fila del gate |
| Llegada desde el oeste | `(33, 24)`, mirando al oeste |
| Portales norte | Casillas `(8..9, 1)` y `(25..26, 1)`, más el borde `y = 0`. Se vuelve de la residencia a `(8, 3)` o `(25, 3)`, mirando al sur |
| Portales sur | Casillas `(8..9, 28)` y `(25..26, 28)`, más el borde `y = 29`. Se vuelve a `(8, 26)` o `(25, 26)`, mirando al norte |
| Buzones | `(7, 2)`, `(24, 2)`, `(7, 27)` y `(24, 27)` |
| Vagoneta | En `(4, 3)`; se llega a `(4, 4)`, mirando al sur. Red `Default`, con la condición de desbloqueo vanilla salvo `BypassMinecartUnlockRequirement` |
| Salidas vanilla | Ninguna. El generador retira `Warp`, `NPCWarp` y `Doors` de `BusStop` y las acciones de tile (autobús, máquina de billetes, cartel). `BlockedVanillaExits` del snapshot no lista puentes: solo residencias sin anexo |
| Aforo | Sin tope propio. Con `ExtendedConcurrency`, `DefaultLocationCapacity` (`16`), o `LocationCapacityOverrides["Pelican4Ever_Bridge_N"]` si se define. Sin `ExtendedConcurrency` no hay aforo por mapa |
| Puente lleno de camino a casa | Quien vuelve a su residencia por su misma cadena no se queda fuera: el aforo lo lleva directamente a ella (`TransitBridgeToOwnResidence`) |

### Peculiaridades

* **Extremo de cadena.** El último puente activo se cierra con una valla en el lado sin vecino. Qué puente es depende de `FarmSlotCount`: con `32`, los puentes 6 y 7 cierran al este; con `64`, lo hacen 14 y 15.
* **Tres dibujos.** `Abierto` tiene los dos pasos; `OesteSellado` y `EsteSellado`, uno. Sus TMX están en [`maps/tmx/`](mapas-tmx-paralelos.md). Casillas transitables conectadas (medido el 2026-12-23): 689, 685 y 685.
* **Destinos de vagoneta.** Todos los puentes activos (`1..N`) son destinos: el puente 1 usa `Pelican4Ever_Plaza` y los puentes 2..15 usan su propio identificador. La vagoneta omite el puente actual. Stardew muestra cinco destinos por página y añade navegación «siguiente/anterior» cuando hace falta.
* **Puente 1.** Su destino se llama `Pelican4Ever_Plaza`, no `Pelican4Ever_Bridge_1`, y su paso este da a la Granja Host en `(2, 26)`.
* **Fuera de la cadena activa.** Volver a un puente que ya no existe lleva a la Granja Host `(64, 16)` desde los puentes 1 a 3, y al gate correspondiente de `Town` desde los demás: `(128, 66)` los pares y `(128, 92)` los impares.
* **No es permanente en el cliente.** `AlwaysActive = false`: el cliente registra los puentes activos al conocer la configuración del host (ADR-0005, `TASK-3014`).

## Fichas: vecinos y pasos

Perfil `FarmSlotCount = 64`. «Desde» es el valor mínimo que activa el puente. Cada paso indica el mapa y la casilla de llegada.

<!-- fichas-pasos -->
| Puente | Nombre en el juego | Cadena | Desde | Paso oeste | Paso este |
| --- | --- | --- | --- | --- | --- |
| 1 | Puente Oeste | Oeste | 5 | Puente 2 (33, 24) | Granja Host (2, 26) |
| 2 | Puente Oeste Lejano | Oeste | 9 | Puente 3 (33, 24) | Puente 1 (1, 24) |
| 3 | Puente Oeste Exterior | Oeste | 13 | Cerrado | Puente 2 (1, 24) |
| 4 | Puente Este (Herrería) | Este, Herrería | 32 | `Town` (128, 66) | Puente 6 (1, 24) |
| 5 | Puente Este (Museo) | Este, Museo | 32 | `Town` (128, 92) | Puente 7 (1, 24) |
| 6 | Puente Este Lejano (Herrería) | Este, Herrería | 32 | Puente 4 (33, 24) | Puente 8 (1, 24) |
| 7 | Puente Este Lejano (Museo) | Este, Museo | 32 | Puente 5 (33, 24) | Puente 9 (1, 24) |
| 8 | Puente Este Exterior (Herrería) | Este, Herrería | 64 | Puente 6 (33, 24) | Puente 10 (1, 24) |
| 9 | Puente Este Exterior (Museo) | Este, Museo | 64 | Puente 7 (33, 24) | Puente 11 (1, 24) |
| 10 | Puente Este Distante (Herrería) | Este, Herrería | 64 | Puente 8 (33, 24) | Puente 12 (1, 24) |
| 11 | Puente Este Distante (Museo) | Este, Museo | 64 | Puente 9 (33, 24) | Puente 13 (1, 24) |
| 12 | Puente Este Remoto (Herrería) | Este, Herrería | 64 | Puente 10 (33, 24) | Puente 14 (1, 24) |
| 13 | Puente Este Remoto (Museo) | Este, Museo | 64 | Puente 11 (33, 24) | Puente 15 (1, 24) |
| 14 | Puente Este Extremo (Herrería) | Este, Herrería | 64 | Puente 12 (33, 24) | Cerrado |
| 15 | Puente Este Extremo (Museo) | Este, Museo | 64 | Puente 13 (33, 24) | Cerrado |
<!-- /fichas-pasos -->

## Fichas: residencias y vagoneta

Número de la residencia que se asigna por defecto a cada portal; el servidor puede cambiarla con `DoorSlotOverrides`.

<!-- fichas-portales -->
| Puente | Norte izquierda | Norte derecha | Sur izquierda | Sur derecha | Destino de vagoneta | Dibujo |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 05 | 06 | 07 | 08 | `Pelican4Ever_Plaza` | `Abierto` |
| 2 | 09 | 10 | 11 | 12 | `Pelican4Ever_Bridge_2` | `Abierto` |
| 3 | 13 | 14 | 15 | 16 | `Pelican4Ever_Bridge_3` | `OesteSellado` |
| 4 | 17 | 18 | 19 | 20 | `Pelican4Ever_Bridge_4` | `Abierto` |
| 5 | 21 | 22 | 23 | 24 | `Pelican4Ever_Bridge_5` | `Abierto` |
| 6 | 25 | 26 | 27 | 28 | `Pelican4Ever_Bridge_6` | `Abierto` |
| 7 | 29 | 30 | 31 | 32 | `Pelican4Ever_Bridge_7` | `Abierto` |
| 8 | 33 | 34 | 35 | 36 | `Pelican4Ever_Bridge_8` | `Abierto` |
| 9 | 37 | 38 | 39 | 40 | `Pelican4Ever_Bridge_9` | `Abierto` |
| 10 | 41 | 42 | 43 | 44 | `Pelican4Ever_Bridge_10` | `Abierto` |
| 11 | 45 | 46 | 47 | 48 | `Pelican4Ever_Bridge_11` | `Abierto` |
| 12 | 49 | 50 | 51 | 52 | `Pelican4Ever_Bridge_12` | `Abierto` |
| 13 | 53 | 54 | 55 | 56 | `Pelican4Ever_Bridge_13` | `Abierto` |
| 14 | 57 | 58 | 59 | 60 | `Pelican4Ever_Bridge_14` | `EsteSellado` |
| 15 | 61 | 62 | 63 | 64 | `Pelican4Ever_Bridge_15` | `EsteSellado` |
<!-- /fichas-portales -->
