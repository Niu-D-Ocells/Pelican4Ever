# ADR-0023: Reloj del HUD con Minutos Reales Exactos sin Cambiar los Ticks de 10 Minutos

* **Estado:** Aceptado (amplía [ADR-0002](0002-realtime-clock-and-epoch-calendar.md))
* **Fecha:** 2026-12-27
* **Ámbito:** `Pelican4Ever.Core/Time/GameClock.cs`, `Pelican4Ever/Modules/RealTimeClockModule.cs`

## Contexto

El motor de Stardew Valley integra el tiempo en tramos de 10 minutos (`Game1.timeOfDay` solo puede valer `0600`, `0610`, `0620`…), y `Game1.performTenMinuteClockUpdate()` procesa máquinas, NPC y eventos con esa granularidad. Sin embargo, en un mundo 1:1 con la hora real quien mira el HUD espera leer la hora real (`06:38`), no el tramo redondeado (`06:30`), como recoge la issue #75.

Cambiar `Game1.timeOfDay` a minutos exactos rompería los ticks del motor y los horarios vanilla; mostrar solo los tramos de 10 minutos deja el reloj visual hasta 9 minutos atrasado.

## Decisión

1. **El motor no cambia:** `GameClock.Read` y `Game1.timeOfDay` siguen avanzando en tramos de 10 minutos (`06:00`–`01:50` → `0600`–`2550`), con `NightHold` y todas las reglas de ADR-0002 intactas.
2. **El reloj visible usa minutos exactos:** `GameClock.GetDisplayTimeOfDay` devuelve la hora real sin redondear a 10 minutos (formato motor `0600`–`2959`) y `RealTimeClockModule.GetEffectiveDisplayTimeOfDay` la inyecta en todas las lecturas de `Game1.timeOfDay` dentro de `DayTimeMoneyBox.draw`.
3. **Formato de minutos de una cifra:** el transpilador inserta `RealTimeClockModule.NormalizeClockMinutes` antes de medir/dibujar el texto del reloj para que `06:5` se muestre como `06:05`, manteniendo el formato de cada idioma.
4. **Durante `NightHold`:** el HUD sigue mostrando la hora real de la madrugada (ahora con minutos exactos), mientras el reloj del motor y la fecha siguen las reglas de ADR-0002.

## Consecuencias

* **Positivas:** el HUD muestra la hora real minuto a minuto sin tocar los ticks, las máquinas ni los horarios vanilla; el ángulo de la aguja del reloj conserva su interpolación actual.
* **Negativas:** el reloj visible y `Game1.timeOfDay` pueden diferir en el minuto dentro del mismo tramo de 10 minutos (p. ej. HUD `06:38`, motor `0630`); `/state` y la API siguen informando `timeOfDay` del motor.
