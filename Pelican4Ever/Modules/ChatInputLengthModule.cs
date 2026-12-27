using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Pelican4Ever.Core.Admin;
using Pelican4Ever.Core.Chat;
using Pelican4Ever.Framework;
using StardewModdingAPI;
using StardewValley;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Permite escribir mensajes de chat más largos (<see cref="ChatInputLengthLogic.LengthMultiplier"/>). Solo cambia el
    /// cuadro de quien escribe: el juego ya reparte en líneas los mensajes que recibe, así que los clientes sin este cambio
    /// también los leen enteros.
    /// </summary>
    /// <remarks>
    /// Los miembros de <c>ChatTextBox</c> y <c>ChatSnippet</c> se buscan por reflexión: una referencia directa a uno que
    /// falte en Android impediría cargar el mod entero. Si falta alguno, el chat se queda como en el juego original.
    /// </remarks>
    public sealed class ChatInputLengthModule : IModule
    {
        /// <summary>Lo que <see cref="Prefix_Draw"/> sustituye mientras se dibuja el cuadro.</summary>
        private sealed record FullText(object Snippets, float Width);

        private static readonly Type? BoxType = typeof(Game1).Assembly.GetType("StardewValley.Menus.ChatTextBox");
        private static readonly Type? SnippetType = typeof(Game1).Assembly.GetType("StardewValley.Menus.ChatSnippet");
        private static readonly PropertyInfo? BoxWidth = BoxType == null ? null : AccessTools.Property(BoxType, "Width");
        private static readonly FieldInfo? BoxSnippets = BoxType == null ? null : AccessTools.Field(BoxType, "finalText");
        private static readonly FieldInfo? BoxTextWidth = BoxType == null ? null : AccessTools.Field(BoxType, "currentWidth");
        private static readonly FieldInfo? SnippetText = SnippetType == null ? null : AccessTools.Field(SnippetType, "message");
        private static readonly FieldInfo? SnippetWidth = SnippetType == null ? null : AccessTools.Field(SnippetType, "myLength");
        private static readonly ConstructorInfo? NewTextSnippet = SnippetType == null
            ? null
            : AccessTools.Constructor(SnippetType, new[] { typeof(string), typeof(LocalizedContentManager.LanguageCode) });

        private static ModContext? context;
        private static bool drawFailed;

        public string Name => "ChatInputLength";

        public ModuleSide Side => ModuleSide.Client;

        public void Register(ModContext ctx)
        {
            context = ctx;

            // Sin poder mostrar el final del texto no se amplía el límite: se escribiría a ciegas fuera del cuadro.
            MethodInfo? draw = BoxType == null ? null : AccessTools.DeclaredMethod(BoxType, "Draw");
            MethodInfo? receiveText = BoxType == null ? null : AccessTools.DeclaredMethod(BoxType, "RecieveTextInput", new[] { typeof(string) });
            if (draw == null || receiveText == null || BoxWidth == null || BoxSnippets == null || BoxTextWidth == null
                || SnippetText == null || SnippetWidth == null || NewTextSnippet == null)
            {
                ctx.Monitor.Log("[ChatInputLength] El chat de esta versión del juego es distinto: se mantiene su límite de longitud.", LogLevel.Debug);
                return;
            }

            bool drawPatched = ctx.Patch(
                "ChatTextBox.Draw",
                Name,
                PatchCriticality.Experience,
                draw,
                prefix: new HarmonyMethod(typeof(ChatInputLengthModule), nameof(Prefix_Draw)),
                finalizer: new HarmonyMethod(typeof(ChatInputLengthModule), nameof(Finalizer_Draw)),
                optional: true);
            if (!drawPatched)
                return;

            PatchLimit(ctx, "ChatTextBox.RecieveTextInput", receiveText);
            MethodInfo? receiveEmoji = AccessTools.DeclaredMethod(BoxType, "receiveEmoji", new[] { typeof(int) });
            if (receiveEmoji != null)
                PatchLimit(ctx, "ChatTextBox.receiveEmoji", receiveEmoji);
        }

        private void PatchLimit(ModContext ctx, string name, MethodInfo method) =>
            ctx.Patch(
                name,
                Name,
                PatchCriticality.Experience,
                method,
                prefix: new HarmonyMethod(typeof(ChatInputLengthModule), nameof(Prefix_Limit)),
                finalizer: new HarmonyMethod(typeof(ChatInputLengthModule), nameof(Finalizer_Limit)),
                optional: true);

        /// <summary>El juego compara lo escrito con el ancho del cuadro: mientras decide, el cuadro mide el triple.</summary>
        private static void Prefix_Limit(object __instance, out int __state)
        {
            __state = -1;
            if (context == null || !context.IsModEnabled || drawFailed)
                return;

            int width = (int)BoxWidth!.GetValue(__instance)!;
            __state = width;
            BoxWidth.SetValue(__instance, width * ChatInputLengthLogic.LengthMultiplier);
        }

        private static void Finalizer_Limit(object __instance, int __state)
        {
            if (__state >= 0)
                BoxWidth!.SetValue(__instance, __state);
        }

        /// <summary>Si lo escrito no cabe, el juego dibuja solo el final; <see cref="Finalizer_Draw"/> repone el texto entero.</summary>
        private static void Prefix_Draw(object __instance, out object? __state)
        {
            __state = null;
            if (context == null || drawFailed)
                return;

            try
            {
                float textWidth = (float)BoxTextWidth!.GetValue(__instance)!;
                int boxWidth = (int)BoxWidth!.GetValue(__instance)!;
                if (!ChatInputLengthLogic.Overflows(textWidth, boxWidth))
                    return;

                var full = (IList)BoxSnippets!.GetValue(__instance)!;
                IList tail = BuildVisibleTail(full, boxWidth, out float tailWidth);
                __state = new FullText(full, textWidth);
                BoxSnippets.SetValue(__instance, tail);
                BoxTextWidth.SetValue(__instance, tailWidth);
            }
            catch (Exception ex)
            {
                drawFailed = true;
                context.Monitor.Log($"[ChatInputLength] No se pudo mostrar un mensaje largo; vuelve el límite del juego: {ex}", LogLevel.Warn);
            }
        }

        private static void Finalizer_Draw(object __instance, object? __state)
        {
            if (__state is not FullText full)
                return;
            BoxSnippets!.SetValue(__instance, full.Snippets);
            BoxTextWidth!.SetValue(__instance, full.Width);
        }

        private static IList BuildVisibleTail(IList full, int boxWidth, out float width)
        {
            var segments = new List<ChatInputLengthLogic.Segment>(full.Count);
            foreach (object? snippet in full)
                segments.Add(new ChatInputLengthLogic.Segment((string?)SnippetText!.GetValue(snippet), WidthOf(snippet!)));

            ChatInputLengthLogic.TailStart start = ChatInputLengthLogic.FindVisibleTail(segments, boxWidth, text => WidthOf(CreateSnippet(text)));

            var tail = (IList)Activator.CreateInstance(full.GetType())!;
            width = 0f;
            for (int i = start.Segment; i < full.Count; i++)
            {
                object snippet = i == start.Segment && start.Character > 0
                    ? CreateSnippet(segments[i].Text!.Substring(start.Character))
                    : full[i]!;
                tail.Add(snippet);
                width += WidthOf(snippet);
            }

            return tail;
        }

        private static object CreateSnippet(string text) =>
            NewTextSnippet!.Invoke(new object[] { text, LocalizedContentManager.CurrentLanguageCode });

        private static float WidthOf(object snippet) => (float)SnippetWidth!.GetValue(snippet)!;
    }
}
