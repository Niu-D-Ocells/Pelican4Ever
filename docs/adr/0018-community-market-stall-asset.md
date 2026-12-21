# ADR-0018: Puesto Físico del Mercado Vecinal (`Data/Buildings` + Prop en `Town` + Menú Nativo)

* **Estado:** Aceptado
* **Fecha:** 2026-12-21
* **Ámbito:** `Pelican4Ever.Core/Economy/{CommunityMarketLogic,MarketStallPlacementLogic}.cs`, `Pelican4Ever.Core/Config/ServerConfig.cs`, `Pelican4Ever/Modules/{CommunityMarketModule,CommunityMarketAssets,CommunityMarketDeposits}.cs`, `Pelican4Ever/UI/CommunityMarketMenu.cs`, `Pelican4Ever/assets/market/*`, `Pelican4Ever/i18n/{default,es,zh-CN}.json`

## Contexto

El Mercado Vecinal asíncrono (`TASK-503`) nació como una zona invisible de interacción en `Town` (`56..60, 68..72`, erróneamente documentada como «Fuente del Pueblo») y en la Granja Host (`74..76, 14..16`), con una interfaz basada en diálogos `QuestionDialog` limitada a 5 ofertas, sin iconos ni calidad visual, y sin poda de histórico en `ServerWorldState.MarketListings`.

Además, al revisar los invariantes de seguridad del servidor:
1. En `Town`, la zona `61..65, 67..71` (+5 en X, -1 en Y respecto al rectángulo previo) ofrece un descampado despejado lejos de la caravana/casa mejorada de Pam (`72,68`), con un único tile de basura vanilla (`Town:47` en `63,68`).
2. `VisitorGuardModule.Prefix_ObjectCheckForAction` bloquea `Chest` y `bigCraftable` en ubicaciones protegidas (`ProtectPublicHubs = true` en `Farm` y puentes) y residencias ajenas sin permiso de edición; en cambio, un `Building` (`ActionTiles`) o un tile con propiedad `Action` en el mapa permite la interacción segura de todos los jugadores sin abrir excepciones en la guardia.

## Decisión

1. **Asset físico único de `3×2` (`Pelican4Ever_MarketStall`):**
   * Sprite estacional de `48×64` px por estación empaquetado en `Pelican4Ever/assets/market/market_stall_sheet.png` (`192×64`, `SeasonOffset = (48, 0)`), más los PNGs individuales estacionales, el overlay dinámico de mercancía (`market_stall_stock_overlay.png`) y la máscara de farol nocturno (`market_stall_glow.png`).
   * Sin variante compacta `1×2`.
2. **Colocación dual estilo vanilla:**
   * **Fijo en `Town` (incondicional en `AssetRequested` para `Maps/Town`, independiente de `FarmSlotCount`):** se registra el tilesheet estacional `z_Pelican4Ever_MarketStall` (`Maps/z_Pelican4Ever_MarketStall_{season}`, `3×4` tiles), se limpia `Buildings[63,68]` (`Town:47`), se colocan las filas superiores (`y=66..67`) en **`Front`** y la huella `3×2` (`y=68..69`) en **`Buildings` sin propiedad `Passable`** (en Stardew 1.6 su mera presencia, incluso `"F"`, desactiva la colisión en `GameLocation.isCollidingPosition`), con `Action = "Pelican4Ever_Market"` en las tres casillas frontales (`62..64, 69`). El overlay de mercancía y el brillo del farolillo nocturno (`1800–0600`) se dibujan en el postfix `GameLocation.draw.MarketStallOverlays` dentro del pase `FrontToBack`.
   * **Construible por el anfitrión y residentes en `Data/Buildings` (`Pelican4Ever_MarketStall`):** `Builder = "Robin"`, **`BuildDays = 2`**, coste base configurable en `ServerConfig` (`500g`, `100` madera, `25` piedra), `ActionTiles` frontales con `Pelican4Ever_Market` y sin auto-colocación en la Granja Host (el anfitrión decide dónde construirlo o moverlo). No se almacena estado de ofertas dentro del edificio, por lo que demolerlo no pierde datos.
3. **Acción nativa y compatibilidad con `VisitorGuardModule`:**
   * Se elimina la zona invisible de `Farm` y la interacción pasa por el parche `GameLocation.performAction.MarketStall` (`PatchCriticality.Experience` en `PatchRegistry`), manteniendo `/market` y `/mercado` como atajo de chat y la comprobación de huella de `Town` como respaldo.
4. **Menú nativo `CommunityMarketMenu` (`IClickableMenu`):**
   * Tres pestañas (*Explorar*, *Publicar* desde inventario completo, *Mis ofertas*), iconos reales con estrella de calidad, filtro por categoría, ordenación, paginación (`6` filas/página), tooltip de precio unitario, aviso claro ante depósito en vuelo y refresco en vivo al recibir `SyncMarketState`.
5. **Poda segura del histórico:**
   * El Host poda únicamente ofertas ya vendidas (`IsSold = true`) en `BroadcastMarketSync()` según `MarketSoldHistoryLimit` (`50`) y `MarketSoldHistoryMaxDays` (`7`), sin alterar ofertas activas ni depósitos/entregas pendientes.

## Consecuencias

* **Positivas:**
  * Descubribilidad visual inmediata estilo Pelican Town en las 4 estaciones, con farol nocturno y señalización de ventas pendientes.
  * El depósito observado (`CommunityMarketDeposits`) y la entrega idempotente por recibo (`CommunityMarketDelivery`) se conservan intactos sin cambios de protocolo de red.
  * Compatible con `ProtectPublicHubs` y residencias ajenas sin debilitar `VisitorGuardModule`.
* **Compatibilidad (`ADR-0012`):**
  * Al añadir assets en `Pelican4Ever/assets/market/` y cambiar la composición de `Maps/Town` / `Data/Buildings` / `CommunityMarketModule`, la próxima release deberá elevar `ClientVersionPolicy.MinCompatibleClientVersion`.
