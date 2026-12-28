using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Pelican4Ever.Core.World;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.Menus;

namespace Pelican4Ever.Framework
{
    public static class QuestionDialog
    {
        private const string PageNextKey = "__P4E_PageNext";
        private const string PagePrevKey = "__P4E_PagePrev";

        /// <summary>
        /// Muestra una pregunta con respuesta por callback. Si ya hay un cuadro de diálogo abierto (estamos dentro
        /// del callback de otra pregunta), la difiere a su cierre: <c>GameLocation.answerDialogue</c> anula
        /// <c>afterQuestion</c> justo después de invocar el callback, así que una pregunta creada ahí perdería su respuesta.
        /// </summary>
        public static void Ask(string question, Response[] choices, GameLocation.afterQuestionBehavior onAnswer)
        {
            if (Game1.activeClickableMenu is not DialogueBox)
            {
                Game1.currentLocation?.createQuestionDialogue(question, choices, onAnswer);
                return;
            }

            Game1.afterFadeFunction? previous = Game1.afterDialogues;
            Game1.afterDialogues = () =>
            {
                previous?.Invoke();
                Game1.currentLocation?.createQuestionDialogue(question, choices, onAnswer);
            };
        }

        /// <summary>
        /// Muestra una lista potencialmente larga de opciones dividida en páginas de <paramref name="pageSize"/>
        /// elementos (más navegación y Cancelar), garantizando que el diálogo quepa en 1280×720 sin cortarse arriba.
        /// </summary>
        public static void AskPaged(
            string question,
            IReadOnlyList<Response> options,
            GameLocation.afterQuestionBehavior onAnswer,
            int pageSize = PagedDialogueLogic.DefaultPageSize,
            string? nextLabel = null,
            string? prevLabel = null,
            string? cancelLabel = null)
        {
            ShowPage(
                question,
                options,
                pageIndex: 0,
                pageSize,
                nextLabel ?? I18n.Get("dialog.more_options"),
                prevLabel ?? I18n.Get("dialog.previous_options"),
                cancelLabel ?? I18n.Get("dialog.cancel"),
                onAnswer);
        }

        private static void ShowPage(
            string question,
            IReadOnlyList<Response> options,
            int pageIndex,
            int pageSize,
            string nextLabel,
            string prevLabel,
            string cancelLabel,
            GameLocation.afterQuestionBehavior onAnswer)
        {
            DialoguePageSlice<Response> slice = PagedDialogueLogic.Slice(options, pageIndex, pageSize);
            var pageChoices = new List<Response>(slice.Items.Count + 3);
            pageChoices.AddRange(slice.Items);
            if (slice.HasNext)
                pageChoices.Add(new Response(PageNextKey, nextLabel));
            if (slice.HasPrevious)
                pageChoices.Add(new Response(PagePrevKey, prevLabel));
            pageChoices.Add(new Response("Cancel", cancelLabel));

            Ask(question, pageChoices.ToArray(), (who, whichAnswer) =>
            {
                if (whichAnswer == PageNextKey)
                {
                    ShowPage(question, options, slice.PageIndex + 1, pageSize, nextLabel, prevLabel, cancelLabel, onAnswer);
                    return;
                }
                if (whichAnswer == PagePrevKey)
                {
                    ShowPage(question, options, slice.PageIndex - 1, pageSize, nextLabel, prevLabel, cancelLabel, onAnswer);
                    return;
                }
                onAnswer(who, whichAnswer);
            });
        }

        /// <summary>
        /// Muestra un aviso en la esquina inferior izquierda con ajuste automático de línea (<c>noIcon = true</c>),
        /// evitando que textos largos se recorten por la derecha a 1280×720. Compatible con PC y Android.
        /// </summary>
        public static void ShowCornerNotice(string text, float durationMs = 10000f, int wrapWidth = 420, bool dismissible = false)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            string wrapped = Game1.dialogueFont != null
                ? Game1.parseText(text, Game1.dialogueFont, wrapWidth)
                : text;

            HUDMessage notice = dismissible ? new DismissibleNotice(wrapped) : new HUDMessage(wrapped);
            notice.noIcon = true;
            notice.timeLeft = durationMs;
            Game1.addHUDMessage(notice);
        }

        public static bool DismissCornerNotice(int x, int y)
        {
            for (int i = Game1.hudMessages.Count - 1; i >= 0; i--)
            {
                if (Game1.hudMessages[i] is DismissibleNotice notice && notice.Bounds.Contains(x, y))
                {
                    Game1.hudMessages.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        private sealed class DismissibleNotice : HUDMessage
        {
            public Rectangle Bounds { get; private set; }

            public DismissibleNotice(string text) : base(text) { }

            public override void draw(SpriteBatch b, int i, ref int heightUsed)
            {
                base.draw(b, i, ref heightUsed);
                // HUDMessage.noIcon apila desde abajo y reserva otra fila en pantallas estrechas.
                Rectangle safe = b.GraphicsDevice.Viewport.GetTitleSafeArea();
                Vector2 size = Game1.dialogueFont.MeasureString(message);
                int y = safe.Bottom - heightUsed - (Game1.uiViewport.Width < 1400 ? 128 : 64);
                Bounds = new Rectangle(safe.Left + 16, y, (int)size.X + 32, (int)size.Y + 32);
            }
        }
    }
}
