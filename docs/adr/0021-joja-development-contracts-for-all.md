# ADR-0021: Contratos de Desarrollo Joja — Misiones Joja con Recompensas para Todos

* **Estado:** Aceptado
* **Fecha:** 2026-12-21
* **Ámbito:** `Pelican4Ever.Core/Quests/{JojaContractModels,JojaContractCatalog}.cs`, `Pelican4Ever.Core/Players/PlayerRecord.cs`, `Pelican4Ever.Core/World/ServerWorldState.cs`, `Pelican4Ever/Models/JojaContractModels.cs`, `Pelican4Ever/Modules/JojaContractModule.cs`, `Pelican4Ever/UI/JojaContractMenu.cs`, `Pelican4Ever/assets/joja_echo/*`, `Pelican4Ever/i18n/{default,es,zh-CN}.json`

## Contexto

Igual que ocurre con los lotes del Centro Comunitario ([`ADR-0019`](0019-junimo-echo-cc-rewards-for-all.md)), los proyectos de desarrollo comunitario de **JojaMart** (`JojaCDMenu` y la compra del cine por Morris) modifican correos globales del anfitrión (`jojaCraftsRoom`, `jojaPantry`, `jojaFishTank`, `jojaBoilerRoom`, `jojaVault`, `ccMovieTheaterJoja` y sus equivalentes `cc*`). En un servidor persistente 24/7, cuando un jugador paga un proyecto o desbloquea la membresía Joja, el resto de vecinos pierde la oportunidad de vivir ese encargo corporativo y obtener sus recompensas individuales.

Este ADR define la contraparte complementaria de `ADR-0019` para la ruta Joja, respetando la exclusividad de ruta de Stardew Valley y sin interferir con el flujo vanilla de Morris ni con la ceremonia `502261`.

## Decisión

1. **Cadena paralela optativa y exclusividad de ruta Joja:**
   * **No** se alteran `JojaMart.JoinJoja`, `JojaCDMenu`, `mailReceived`, `eventsSeen` (`502261`) ni `theaterBuildDate`.
   * Cada contrato se desbloquea individualmente conforme el proyecto Joja equivalente se haya completado globalmente en el servidor:
     * Para los 5 proyectos clásicos (`CraftsRoom`, `Pantry`, `FishTank`, `BoilerRoom`, `Vault`): se exige **`JojaMember`** junto con `joja<Paso>` (*case-insensitive*, tolera variantes heredadas como `JojaVault`) **o** `cc<Paso>`. Así, reparar el invernadero privado del host por vía Joja en una partida de Centro Comunitario no filtra el contrato `Pantry`.
     * Para el 6.º paso (`MovieTheater`, equivalente de ruta Joja al `Bulletin Board` que Joja no tiene): se exige `ccMovieTheaterJoja` **o** `JojaMember` + `ccMovieTheater`.
   * En un guardado de ruta pura Centro Comunitario (sin `JojaMember` ni `ccMovieTheaterJoja`), los 6 contratos permanecen bloqueados; recíprocamente, en ruta Joja (`JojaMember`), `JunimoEchoModule` (`ADR-0019`) bloquea los ecos para evitar el doble cobro vía `/ecos`.
2. **Tabla de contratos, recompensas corporativas duplicadas (`×2`) y contador por misión:**
   * Los aportes combinan oro y suministros industriales independientes de la estación (compatibles con el reloj 1:1).
   * Todas las recompensas están duplicadas (`RewardMultiplier = 2`) y se acreditan **exactamente una vez por jugador y paso** mediante recibo único (`Pelican4Ever/JojaContract/<playerId>_<stepId>` en `modData` y `ClaimedRewardReceipts` en `ServerWorldState`).

| Paso (`StepId`) | Proyecto Joja (vanilla) | Correo host | Aporte individual | Recompensa duplicada (`×2`) |
| --- | --- | --- | --- | --- |
| `CraftsRoom` | Puente (`25.000g`) | `jojaCraftsRoom` / `ccCraftsRoom` | `5.000g` + Madera `(O)388` ×100 | Joja-Cola `(O)167` ×6 + Semillas variadas `(O)770` ×40 + Resina de roble `(O)725` ×4 |
| `Pantry` | Invernadero (`35.000g`) | `jojaPantry` / `ccPantry` | `7.000g` + Carbón `(O)382` ×15 | Aspersor de calidad `(O)621` ×2 + Fertilizante de calidad `(O)369` ×20 |
| `FishTank` | Bateo (`20.000g`) | `jojaFishTank` / `ccFishTank` | `4.000g` + Lingote de cobre `(O)334` ×5 | Sopa de trucha `(O)219` ×4 + Anzuelo giratorio `(O)687` ×2 + `1.000g` |
| `BoilerRoom` | Vagonetas (`15.000g`) | `jojaBoilerRoom` / `ccBoilerRoom` | `3.000g` + Lingote de hierro `(O)335` ×5 | Lingote de iridio `(O)337` ×2 + Omnigeoda `(O)749` ×6 + `1.000g` |
| `Vault` | Autobús (`40.000g`) | `jojaVault` / `ccVault` | `10.000g` | Diamante `(O)72` ×4 + Bomba `(O)287` ×6 + Expreso triple `(O)253` ×4 |
| `MovieTheater` | Cine Joja (`500.000g`) | `ccMovieTheaterJoja` / `ccMovieTheater` | `12.500g` + Café `(O)395` ×4 | Lingote de iridio `(O)337` ×4 + Esquirla prismática `(O)74` ×2 |
| `GrandContract` (`6/6`) | — | — | Completar los 6 contratos | Esquirla prismática `(O)74` ×2 + `7.500g` |

3. **Persistencia en `ServerWorldState` (`SchemaVersion = 13`):**
   * `PlayerRecord.JojaContracts` guarda `CompletedSteps`, `StepCompletionCounters` (contador individual por contrato), `ClaimedRewardReceipts` y `GrandRewardClaimed`.
   * Migración segura `v12 → v13` que inicializa `JojaContracts` en todos los registros previos.
4. **Interlocutor: *Terminal Joja* (`1×2`):**
   * Máquina fija **`1×2`** con sprite pixel art propio (`assets/joja_echo/joja_kiosk.png` y `joja_kiosk_glow.png`, `16×32` px) auditado con `pixel-art`: cero interferencia con horarios de Morris, mostrador `JoinJoja` `(21,25)` ni festivales.
   * Colocación determinística (primera casilla libre de su lista de candidatas, `Front` arriba y `Buildings` abajo **sin propiedad `Passable`** para colisión nativa, `Action = "Pelican4Ever_JojaContract"`) en `Maps/JojaMart` (`(17,23)`, `(26,24)`, `(16,23)`, `(25,24)`, `(18,22)`, `(17,22)`) y `Maps/CommunityCenter_Joja` (`(30,14)`, `(34,14)`, `(28,14)`, `(32,14)`, `(26,14)`).
   * Menú nativo `JojaContractMenu` (`IClickableMenu`) con estética corporativa azul Joja, ajuste dinámico de viewport/texto y atajo de chat `/joja` (`/contratos`). Localización completa en `i18n/{default,es,zh-CN}.json`.
5. **Seguridad multijugador:**
   * Transacción remota en dos pasos (`ConsumeOffering` → `ClaimAck`) validada con **nonce aleatorio y TTL (`20 s`)** (`Guid.NewGuid().ToString("N")`) por `(PlayerId, StepId)` en memoria del host, evitando *soft-locks* si se pierde un paquete.
   * El host nunca escribe en `farmer.modData` ajeno y siempre usa `DailyRolloverModule.SetFarmerMoney`.
   * Al entregar en cliente, los ítems se resuelven desde el catálogo autoritativo local y el recibo `modData` se escribe tras construirlos y validar la ubicación de caída.
   * Al sincronizar (`SendSyncTo`), si `GrandRewardClaimed` es cierto en un cliente remoto, se reenvía `DeliverReward` de forma idempotente (sin doble envío inicial) para cubrir posibles pérdidas de paquete.

## Consecuencias

* **Positivas:**
  * Completa la paridad de progreso individual entre ruta Centro Comunitario (`ADR-0019`) y ruta Joja (`ADR-0021`).
  * Mantiene intactos los guardados vanilla, la ceremonia `502261` y el mostrador de Morris.
  * Evita doble cobro/entrega y forja de `ClaimAck` desde el primer commit.
* **Pendiente de verificación en vivo:**
  * Prueba multicliente real con ≥2 jugadores en una partida con ruta Joja activa y verificación visual de la *Terminal Joja* en `JojaMart` y `CommunityCenter_Joja`.
* **Compatibilidad (`ADR-0012`):**
  * La próxima release (`v0.7.0`) deberá elevar `ClientVersionPolicy.MinCompatibleClientVersion` al añadir `assets/joja_echo/`, mensajes de red (`JojaContractModels.cs`) y edición de mapas `JojaMart` / `CommunityCenter_Joja`.
