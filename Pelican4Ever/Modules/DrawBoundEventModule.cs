using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Server;
using Pelican4Ever.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Events;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Salta los eventos nocturnos que solo avanzan al dibujarse (<see cref="DrawBoundEventPolicy"/>) cuando nadie los
    /// dibuja. En modo <c>headless</c> se saltan siempre; en <c>human</c> y <c>agent</c> se mira si han salido fotogramas de
    /// verdad, no lo que diga la configuración.
    ///
    /// Actúa en dos puntos: al elegir el evento de la noche, para que ni empiece, y durante su <c>tickUpdate</c>, por si
    /// se deja de dibujar a mitad (caduca un préstamo, se minimiza la ventana). El segundo termina el evento por su
    /// salida nativa: <c>Game1</c> llama a <c>makeChangesToLocation</c> y sigue con el cambio de día.
    ///
    /// No se pierde nada del mundo: el avión de Qi apunta <c>sawQiPlane</c> (lo que activa las cajas misteriosas) en su
    /// constructor, que ya se ha ejecutado cuando se salta.
    /// </summary>
    public sealed class DrawBoundEventModule : IModule
    {
        private static ModContext? context;

        // Empieza en «sin dibujar»: solo un fotograma real demuestra lo contrario.
        private static int ticksSinceLastFrame = DrawBoundEventPolicy.NotRenderingAfterTicks;
        private static FarmEvent? skippedMidway;

        public string Name => "DrawBoundEvents";

        public ModuleSide Side => ModuleSide.Host;

        public void Register(ModContext ctx)
        {
            context = ctx;
            ctx.Helper.Events.GameLoop.UpdateTicked += OnUpdateTicked;

            // SuppressDraw evita justo esta llamada, así que es la medida fiel de si se dibuja.
            ctx.Patch(
                "GameRunner.Draw (medida de fotogramas)",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(GameRunner), "Draw", new[] { typeof(GameTime) }),
                postfix: new HarmonyMethod(typeof(DrawBoundEventModule), nameof(Postfix_GameRunner_Draw)));
            ctx.Patch(
                "Utility.pickFarmEvent (eventos sin dibujado)",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(Utility), nameof(Utility.pickFarmEvent)),
                postfix: new HarmonyMethod(typeof(DrawBoundEventModule), nameof(Postfix_Utility_pickFarmEvent)) { priority = Priority.Last });
            ctx.Patch(
                "QiPlaneEvent.tickUpdate (eventos sin dibujado)",
                Name,
                PatchCriticality.Experience,
                AccessTools.Method(typeof(QiPlaneEvent), nameof(QiPlaneEvent.tickUpdate)),
                postfix: new HarmonyMethod(typeof(DrawBoundEventModule), nameof(Postfix_FarmEvent_tickUpdate)));
        }

        private static void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            if (ticksSinceLastFrame < int.MaxValue)
                ticksSinceLastFrame++;
        }

        public static void Postfix_GameRunner_Draw() => ticksSinceLastFrame = 0;

        public static void Postfix_Utility_pickFarmEvent(ref FarmEvent? __result)
        {
            if (__result == null || !Context.IsMainPlayer)
                return;

            DrawBoundEventAction action = Decide(__result);
            if (action == DrawBoundEventAction.Deliver)
                return;

            Report(__result, action, midway: false);
            __result = null;
        }

        public static void Postfix_FarmEvent_tickUpdate(FarmEvent __instance, ref bool __result)
        {
            if (__result || !Context.IsMainPlayer)
                return;

            DrawBoundEventAction action = Decide(__instance);
            if (action == DrawBoundEventAction.Deliver)
                return;

            if (!ReferenceEquals(skippedMidway, __instance))
            {
                skippedMidway = __instance;
                Report(__instance, action, midway: true);
            }
            __result = true;
        }

        private static DrawBoundEventAction Decide(FarmEvent farmEvent)
        {
            if (context == null)
                return DrawBoundEventAction.Deliver;

            HostMode mode = HostModeResolver.Resolve(
                context.Config.HostMode,
                !string.IsNullOrEmpty(context.Config.AutoHostSaveName),
                context.Config.AgentHost);
            return DrawBoundEventPolicy.Decide(
                mode,
                farmEvent.GetType().FullName,
                DrawBoundEventPolicy.IsRendering(ticksSinceLastFrame));
        }

        private static void Report(FarmEvent farmEvent, DrawBoundEventAction action, bool midway)
        {
            string name = farmEvent.GetType().Name;
            string why = action == DrawBoundEventAction.SkipHeadless ? "servidor headless" : "el anfitrión no está dibujando";
            string summary = midway
                ? $"Evento nocturno {name} terminado a mitad: solo avanza al dibujarse y {why}."
                : $"Evento nocturno {name} saltado: solo avanza al dibujarse y {why}.";
            context?.Monitor.Log($"[DrawBoundEvents] {summary}", LogLevel.Info);
            AdminApiModule.EventLog.Append(
                HostEventTypes.HostEventResolved,
                Game1.Date?.TotalDays ?? 0,
                Game1.timeOfDay,
                summary,
                new Dictionary<string, object?>
                {
                    ["nightEvent"] = name,
                    ["action"] = action.ToString(),
                    ["midway"] = midway
                });
        }
    }
}
