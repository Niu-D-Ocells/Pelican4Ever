# ADR-0020: Colección Personal de Gunther (1 Ítem por Jugador de Cada)

* **Estado:** Aceptado
* **Fecha:** 2026-12-21
* **Ámbito:** `Pelican4Ever.Core/Quests/MuseumDonationLogic.cs`, `Pelican4Ever.Core/Players/PlayerRecord.cs`, `Pelican4Ever.Core/World/ServerWorldState.cs`, `Pelican4Ever.Core/Config/ServerConfig.cs`, `Pelican4Ever/Models/MuseumModels.cs`, `Pelican4Ever/Modules/PersonalMuseumModule.cs`, `Pelican4Ever/UI/GuntherCollectionMenu.cs`, `Pelican4Ever/i18n/{default,es,zh-CN}.json`

## Contexto

En Stardew Valley 1.6.15, `LibraryMuseum` almacena las donaciones en un diccionario global (`Game1.netWorldState.Value.MuseumPieces`) y evalúa `GetDonatedByContextTag` sobre ese conjunto compartido. En un servidor persistente 24/7, cuando un jugador dona una pieza, los demás no pueden donarla ni completar su propia colección o recompensas.

## Decisión

1. **Modelo dual (vitrina compartida + colección personal):**
   * La vitrina física del pueblo (`MuseumPieces`) se conserva visible para todos y **nunca** se vacía ni duplica piezas en las mesas.
   * Cada jugador dispone de `PlayerRecord.MuseumDonations` (`HashSet<string>` normalizado a `QualifiedItemId`) con un **límite estricto de `1` ítem por jugador de cada tipo** (artefactos y minerales, incluidos los de mods con tag `museum_donatable`).
2. **Colocación manual de la primera copia:**
   * Si el jugador lleva una pieza que **aún no figura** en `MuseumPieces`, el diálogo de Gunther ofrece la opción vanilla «Donar» (`OpenDonationMenu()`), y pulsarla en `GuntherCollectionMenu` abre esa misma pantalla para que el jugador **elija manualmente el pedestal**.
   * Al colocarla en `MuseumMenu.receiveLeftClick`, el mod acredita la pieza tanto en el museo compartido como en `PlayerRecord.MuseumDonations` del jugador (verificando en el host mediante `RecordPlaced` que acaba de añadirse al museo y sin consumir una segunda unidad). `Rearrange` vanilla sigue intacto.
3. **Protocolo seguro multijugador (`ConsumeItem → DonateAck`):**
   * El cliente propietario descuenta **exactamente `1` unidad**, guarda su recibo idempotente `Pelican4Ever/Museum/Donation/<QualifiedItemId>` en `modData` y confirma al host con `MuseumDonateAck` (con `inFlightDonations` en el host para evitar carreras). El host nunca escribe en `farmer.modData` ajeno.
4. **Recompensas 100% individuales y Llave Oxidada:**
   * Los parches `LibraryMuseum.getRewardsForPlayer.PersonalScope` y `LibraryMuseum.GetDonatedByContextTag.PersonalCount` evalúan `Data/MuseumRewards` sobre `PlayerRecord.MuseumDonations`.
   * Al alcanzar `60` donaciones personales (configurable con `IndividualMuseumRustyKey = true`), el jugador recibe su propia Llave Oxidada (`HasRustyKey`), respetando cualquier desbloqueo previo heredado de `HostEventRelayModule`.
5. **Backfill único del anfitrión (`SchemaVersion = 12`):**
   * En guardados existentes, el anfitrión recibe un único backfill desde `MuseumPieces` (controlado por `ServerWorldState.MuseumHostBackfillDone`); el resto de jugadores arranca en `0` y puede donar `1` copia de cada pieza.
6. **Menú visual `GuntherCollectionMenu` (`IClickableMenu`):**
   * `LibraryMuseum.OpenGuntherDialogueMenu.Personal` ofrece la opción vanilla «Donar» cuando el jugador tiene piezas nuevas para el museo y siempre la colección personal (sin `mutex` global), con pestañas *Artefactos* / *Minerales*, 4 estados visuales (*donada por ti*, *en mochila lista para donar/colocar*, *solo en vitrina global*, *sin donar*) y confirmación explícita para piezas raras (`(O)74` Esquirla prismática y `(O)107` Huevo de dinosaurio).

## Consecuencias

* **Positivas:**
  * Todos los jugadores ven la colección del museo y pueden donar `1` copia de cada pieza para ganar sus propias recompensas, recetas y logro `5`.
  * Cero bloqueos de `mutex` al consultar o donar en paralelo.
* **Compatibilidad (`ADR-0012`):**
  * La release `v0.6.3` deberá elevar `ClientVersionPolicy.MinCompatibleClientVersion` por nuevos mensajes de red (`MuseumModels.cs`) y cambios de reglas en cliente/host.
* **Pendiente de verificación en vivo:**
  * Prueba multicliente real con ≥2 jugadores confirmando donación paralela de la misma pieza, bloqueo del duplicado por jugador y recompensas individuales.
