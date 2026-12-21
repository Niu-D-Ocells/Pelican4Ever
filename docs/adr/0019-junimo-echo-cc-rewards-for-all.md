# ADR-0019: Ecos de los Junimos — Centro Comunitario con Recompensas para Todos (`#18`, `#19`, `#20`)

* **Estado:** Aceptado
* **Fecha:** 2026-12-21
* **Ámbito:** `Pelican4Ever.Core/Quests/{JunimoEchoModels,JunimoEchoCatalog}.cs`, `Pelican4Ever.Core/Players/PlayerRecord.cs`, `Pelican4Ever.Core/World/ServerWorldState.cs`, `Pelican4Ever/Models/JunimoEchoModels.cs`, `Pelican4Ever/Modules/JunimoEchoModule.cs`, `Pelican4Ever/UI/JunimoEchoMenu.cs`, `Pelican4Ever/assets/junimo_echo/*`, `Pelican4Ever/i18n/{default,es,zh-CN}.json`

## Contexto

Los lotes (*bundles*) del Centro Comunitario en Stardew Valley son globales al anfitrión (`CommunityCenter.areasComplete`, `bundles`). En un servidor persistente 24/7, cuando los primeros jugadores completan una sala o restauran el edificio, el resto de vecinos pierde la oportunidad de vivir la misión y recibir sus recompensas.

Los issues `#18` (objetivo global), `#19` (diseño de cadena paralela con recompensas duplicadas y contador por misión) y `#20` (interlocutor/máquina) definen el requisito sin romper el guardado vanilla ni duplicar la cinemática de restauración.

## Decisión

1. **Cadena paralela optativa sin tocar el estado vanilla (`#18`):**
   * **No** se reabren ni alteran `CommunityCenter.areasComplete`, `bundles`, `numberOfStarsOnPlaque` ni el evento de restauración del pueblo.
   * Cada jugador puede completar de forma **optativa e individual** una cadena paralela de 6 pasos (*Ecos de los Junimos*) conforme sus salas equivalentes se hayan completado globalmente en el servidor.
2. **Tabla de pasos, recompensas duplicadas (`×2`) y contador por misión (`#19`):**
   * Las ofrendas son independientes de la estación (compatibles con el reloj 1:1 donde cada estación dura 28 días reales).
   * Todas las recompensas están duplicadas (`RewardMultiplier = 2`) y se entregan **exactamente una vez por jugador y paso** mediante recibo único (`Pelican4Ever/JunimoEcho/<playerId>_<stepId>` en `modData` y `ClaimedRewardReceipts` en `ServerWorldState`).

| Paso (`StepId`) | Sala CC (`Area`) | Correo host | Ofrenda | Recompensa duplicada (`×2`) |
| --- | --- | --- | --- | --- |
| `CraftsRoom` | `1` | `ccCraftsRoom` | Madera `(O)388` ×99 + Madera noble `(O)709` ×10 | Resina de roble `(O)725` ×4 + Semillas variadas `(O)770` ×40 + `1.000g` |
| `Pantry` | `0` | `ccPantry` | Queso `(O)424` ×2 + Mayonesa `(O)306` ×2 | Aspersor de calidad `(O)621` ×2 + `2.000g` |
| `FishTank` | `2` | `ccFishTank` | Cebo `(O)685` ×50 + Fibra `(O)771` ×30 + Alga `(O)152` ×5 | Plato del mar `(O)242` ×4 + Anzuelo giratorio `(O)687` ×2 + `1.500g` |
| `BoilerRoom` | `3` | `ccBoilerRoom` | Lingote de hierro `(O)335` ×4 + Lingote de oro `(O)336` ×2 + Cuarzo `(O)80` ×4 | Lingote de iridio `(O)337` ×2 + Omnigeoda `(O)749` ×6 + `1.500g` |
| `Vault` | `4` | `ccVault` | `10.000g` | Diamante `(O)72` ×4 + Megabomba `(O)287` ×6 + Expreso triple `(O)253` ×4 |
| `Bulletin` | `5` | `ccBulletin` | Café `(O)395` ×4 + Jarabe de arce `(O)724` ×2 + Tela `(O)428` ×2 | Calabaza dorada `(O)373` ×2 + `2.500g` |
| `GrandEcho` (`6/6`) | — | — | Completar los 6 ecos | Esquirla prismática `(O)74` ×2 + `5.000g` |

3. **Persistencia en `ServerWorldState` (`SchemaVersion = 11`):**
   * `PlayerRecord.JunimoEcho` guarda `CompletedSteps`, `StepCompletionCounters` (contador individual por misión), `ClaimedRewardReceipts` y `GrandRewardClaimed`.
   * Migración segura `v10 → v11` que inicializa `JunimoEcho` en todos los registros previos.
4. **Interlocutor: máquina *Relicario de los Junimos* (`#20`):**
   * Se elige una **máquina/altar fija `1×2`** en vez de un NPC móvil: cero interferencia con horarios, festivales ni NPCs vanilla, disponible 24/7 en el reloj 1:1 y sprite pixel art propio (`assets/junimo_echo/junimo_echo_{shrine,glow}.png`, `16×32` px) auditado con `pixel-art`.
   * Se coloca determinísticamente en el vestíbulo de `Maps/CommunityCenter_Refurbished` y `Maps/CommunityCenter_Ruins` (primera casilla libre de `ShrineCandidateTiles`, `Front` arriba y `Buildings` abajo sin propiedad `Passable` para colisión nativa, `Action = "Pelican4Ever_JunimoEcho"`).
   * Todos los diálogos y textos están localizados en `i18n/{default,es,zh-CN}.json` y se presentan en `JunimoEchoMenu` (`IClickableMenu`). Atajo opcional `/ecos` (`/junimo`).

## Consecuencias

* **Positivas:**
  * Los guardados vanilla siguen intactos y la cinemática de restauración nunca se duplica.
  * El host no escribe en `farmer.modData` ajeno: confirma el consumo/entrega remota en dos pasos (`ConsumeOffering` → `ClaimAck`) con recibo idempotente en `modData` antes de marcar el paso como completado.
  * Cero impacto en horarios ni festivales de NPCs vanilla.
* **Pendiente de verificación en vivo:**
  * Prueba multicliente real con ≥2 jugadores conectados y verificación visual del `Relicario` dentro del Centro Comunitario (ruinas y restaurado).
* **Compatibilidad (`ADR-0012`):**
  * La próxima release (`v0.6.3`) deberá elevar `ClientVersionPolicy.MinCompatibleClientVersion` al añadir `assets/junimo_echo/`, mensajes de red (`JunimoEchoModels.cs`) y edición de mapas del Centro Comunitario.
