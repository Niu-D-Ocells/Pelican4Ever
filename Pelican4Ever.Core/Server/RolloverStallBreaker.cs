using System;

namespace Pelican4Ever.Core.Server
{
    /// <summary>Qué hacer con el menú que retiene el cambio de día de un host desatendido.</summary>
    public enum RolloverStallAction
    {
        None = 0,
        /// <summary>Cerrar el menú por su salida nativa (<c>exitThisMenu</c>).</summary>
        ExitMenu = 1,
        /// <summary>Volver a pulsar el OK del resumen de envíos.</summary>
        ConfirmShipping = 2
    }

    /// <summary>Menú nocturno visto en un tick, ya clasificado por el módulo.</summary>
    public sealed class RolloverStallObservation
    {
        /// <summary>Host desatendido con resolución automática y rollover en <c>AdvancingDay</c>.</summary>
        public bool Eligible { get; init; }
        /// <summary>Guardado nativo en curso o <c>SaveGameMenu</c> abierto: nunca se toca.</summary>
        public bool IsSaving { get; init; }
        /// <summary>Identidad del menú activo; <c>0</c> si no hay ninguno.</summary>
        public int MenuInstanceId { get; init; }
        /// <summary>Subida de nivel que solo informa: no hay nada que decidir.</summary>
        public bool IsInformationalLevelUp { get; init; }
        public bool IsShippingMenu { get; init; }
        public bool ShippingAcceptsInput { get; init; }
        public long MonotonicNowMs { get; init; }
    }

    /// <summary>
    /// Último recurso del rollover (ADR-0017 §4): mientras el día no termina de cambiar no entra ningún jugador, así
    /// que en un host desatendido la disponibilidad manda sobre proteger el menú. Ningún menú, conocido o no, retiene
    /// el cambio de día más de <see cref="StallTimeoutMs"/>. La partida ya está guardada y respaldada en ese punto.
    /// </summary>
    public sealed class RolloverStallBreaker
    {
        public const int StallTimeoutMs = 60_000;

        private int menuInstanceId;
        private long sinceMs;

        public void Reset()
        {
            menuInstanceId = 0;
            sinceMs = 0;
        }

        public RolloverStallAction Observe(RolloverStallObservation observation, int informationalDelayMs)
        {
            if (observation == null)
                throw new ArgumentNullException(nameof(observation));

            if (!observation.Eligible || observation.IsSaving || observation.MenuInstanceId == 0)
            {
                Reset();
                return RolloverStallAction.None;
            }

            if (observation.MenuInstanceId != menuInstanceId)
            {
                menuInstanceId = observation.MenuInstanceId;
                sinceMs = observation.MonotonicNowMs;
                return RolloverStallAction.None;
            }

            // El resumen de envíos aloja su propio guardado mientras no admite entrada: solo cuenta el tiempo útil.
            if (observation.IsShippingMenu && !observation.ShippingAcceptsInput)
            {
                sinceMs = observation.MonotonicNowMs;
                return RolloverStallAction.None;
            }

            int timeoutMs = observation.IsInformationalLevelUp
                ? Math.Clamp(informationalDelayMs, 1, StallTimeoutMs)
                : StallTimeoutMs;
            if (observation.MonotonicNowMs - sinceMs < timeoutMs)
                return RolloverStallAction.None;

            // Si la acción no surte efecto se repite tras otro plazo completo.
            sinceMs = observation.MonotonicNowMs;
            return observation.IsShippingMenu ? RolloverStallAction.ConfirmShipping : RolloverStallAction.ExitMenu;
        }
    }
}
