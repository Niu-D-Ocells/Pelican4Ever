using System;
using System.Collections.Generic;

namespace Pelican4Ever.Core.Server
{
    /// <summary>Qué se hace con un evento nocturno que solo avanza al dibujarse.</summary>
    public enum DrawBoundEventAction
    {
        /// <summary>El evento no depende del dibujado, o se está dibujando: sigue su curso.</summary>
        Deliver = 0,

        /// <summary>Servidor <c>headless</c>: se salta siempre, sin preguntar si se dibuja.</summary>
        SkipHeadless = 1,

        /// <summary>Anfitrión humano o agente que en realidad no está dibujando: se salta igual.</summary>
        SkipNotRendering = 2
    }

    /// <summary>
    /// Eventos nocturnos (<c>FarmEvent</c>) cuyo final depende de contadores que solo avanzan en <c>draw()</c>. Sin
    /// dibujado no terminan nunca y retienen el cambio de día, como el avión de Qi el 2026-12-29.
    /// </summary>
    public static class DrawBoundEventPolicy
    {
        /// <summary>
        /// Ticks sin un solo fotograma a partir de los cuales se considera que no se dibuja (2 s a 60 Hz). MonoGame puede
        /// encadenar unos 30 <c>Update</c> por <c>Draw</c> cuando el dibujado va lento, así que 120 no da falsos positivos.
        /// </summary>
        public const int NotRenderingAfterTicks = 120;

        private static readonly HashSet<string> DrawBoundTypes = new(StringComparer.Ordinal)
        {
            // textTimer y finalFadeTimer solo suben en draw(); tickUpdate() espera a finalFadeTimer > 4000.
            "StardewValley.Events.QiPlaneEvent"
        };

        /// <summary>Tipos inventariados en Stardew Valley 1.6.15.</summary>
        public static IReadOnlyCollection<string> KnownTypes => DrawBoundTypes;

        public static bool IsDrawBound(string? eventTypeFullName) =>
            eventTypeFullName != null && DrawBoundTypes.Contains(eventTypeFullName);

        public static bool IsRendering(int ticksSinceLastFrame) => ticksSinceLastFrame < NotRenderingAfterTicks;

        public static DrawBoundEventAction Decide(HostMode mode, string? eventTypeFullName, bool isRendering)
        {
            if (!IsDrawBound(eventTypeFullName))
                return DrawBoundEventAction.Deliver;
            if (mode == HostMode.Headless)
                return DrawBoundEventAction.SkipHeadless;
            return isRendering ? DrawBoundEventAction.Deliver : DrawBoundEventAction.SkipNotRendering;
        }
    }
}
