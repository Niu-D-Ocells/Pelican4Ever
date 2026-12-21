using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Framework;
using Pelican4Ever.Modules;
using StardewValley;
using StardewValley.Menus;

namespace Pelican4Ever.UI
{
    /// <summary>
    /// Menú nativo del Relicario de los Junimos (Issues #18–#20).
    /// Muestra los 6 ecos paralelos del Centro Comunitario, sus ofrendas con conteo real en inventario,
    /// recompensas duplicadas (×2), contador por misión y el hito final 6/6.
    /// </summary>
    public sealed class JunimoEchoMenu : IClickableMenu
    {
        private const int PreferredWidth = 920;
        private const int PreferredHeight = 680;
        private const int InnerMargin = 28;
        private const int RowHeight = 58;
        private const float PillScale = 2.5f;

        private readonly ModContext context;
        private readonly List<(ClickableComponent Button, JunimoEchoStep Step)> stepRows = new();
        private ClickableComponent? grandButton;
        private readonly Dictionary<string, Item> itemCache = new(StringComparer.Ordinal);

        private string? bannerText;
        private bool bannerIsError;
        private int bannerTicks;
        private string hoverText = string.Empty;
        private int rowsStartY;

        public JunimoEchoMenu(ModContext ctx)
            : base(0, 0, PreferredWidth, PreferredHeight, showUpperRightCloseButton: true)
        {
            context = ctx;
            RecalculateLayout();
        }

        public void Refresh() => RecalculateLayout();

        public void ShowBanner(string message, bool isError)
        {
            bannerText = message;
            bannerIsError = isError;
            bannerTicks = 240;
        }

        private void RecalculateLayout()
        {
            width = Math.Min(PreferredWidth, Math.Max(480, Game1.uiViewport.Width - 24));
            height = Math.Min(PreferredHeight, Math.Max(420, Game1.uiViewport.Height - 24));
            Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
            xPositionOnScreen = Math.Max(0, (int)topLeft.X);
            yPositionOnScreen = Math.Max(0, (int)topLeft.Y);

            if (upperRightCloseButton != null)
            {
                upperRightCloseButton.bounds = new Rectangle(
                    xPositionOnScreen + width - 36,
                    yPositionOnScreen - 12,
                    48,
                    48);
            }

            string greeting = Game1.parseText(GetGreetingText(), Game1.smallFont, width - InnerMargin * 2 - 16);
            int greetH = (int)Math.Ceiling(Game1.smallFont.MeasureString(greeting).Y);
            rowsStartY = yPositionOnScreen + 74 + greetH + 14;

            stepRows.Clear();
            int btnW = 148;
            for (int i = 0; i < JunimoEchoCatalog.Steps.Count; i++)
            {
                var step = JunimoEchoCatalog.Steps[i];
                var btnRect = new Rectangle(
                    xPositionOnScreen + width - InnerMargin - btnW - 10,
                    rowsStartY + i * RowHeight + 10,
                    btnW,
                    44);
                stepRows.Add((new ClickableComponent(btnRect, step.StepId), step));
            }

            int grandY = rowsStartY + JunimoEchoCatalog.Steps.Count * RowHeight + 12;
            grandButton = new ClickableComponent(
                new Rectangle(xPositionOnScreen + width - InnerMargin - btnW - 10, grandY + 12, btnW, 44),
                JunimoEchoCatalog.GrandRewardStepId);
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            base.gameWindowSizeChanged(oldBounds, newBounds);
            RecalculateLayout();
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (bannerTicks > 0)
            {
                bannerTicks--;
                if (bannerTicks == 0)
                    bannerText = null;
            }
        }

        public override void receiveKeyPress(Keys key)
        {
            if (key == Keys.Escape || Game1.options.doesInputListContain(Game1.options.menuButton, key))
            {
                exitThisMenu();
                Game1.playSound("bigDeSelect");
                return;
            }
            base.receiveKeyPress(key);
        }

        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
            exitThisMenu();
            if (playSound)
                Game1.playSound("bigDeSelect");
        }

        public override void receiveGamePadButton(Buttons b)
        {
            if (b == Buttons.B)
            {
                exitThisMenu();
                Game1.playSound("bigDeSelect");
                return;
            }
            base.receiveGamePadButton(b);
        }

        public override void performHoverAction(int x, int y)
        {
            base.performHoverAction(x, y);
            hoverText = string.Empty;

            JunimoEchoRecord record = JunimoEchoModule.GetLocalPlayerRecord();
            for (int i = 0; i < stepRows.Count; i++)
            {
                var (btn, step) = stepRows[i];
                var rowRect = new Rectangle(xPositionOnScreen + InnerMargin, rowsStartY + i * RowHeight, width - InnerMargin * 2, RowHeight - 4);
                if (!rowRect.Contains(x, y))
                    continue;

                if (btn.containsPoint(x, y))
                {
                    var status = JunimoEchoCatalog.GetStepStatus(step, record, JunimoEchoModule.IsRoomGloballyComplete(step));
                    if (status == JunimoEchoStepStatus.RoomLocked)
                        hoverText = I18n.Get("junimo_echo.error.room_locked");
                    else if (status == JunimoEchoStepStatus.Completed)
                        hoverText = I18n.Get("junimo_echo.ui.completed_badge");
                    else if (!JunimoEchoModule.LocalPlayerMeetsRequirements(step))
                        hoverText = I18n.Get("junimo_echo.error.missing_offering");
                    else
                        hoverText = I18n.Get("junimo_echo.ui.offer_tooltip");
                }
                else
                {
                    hoverText = BuildRewardTooltip(step);
                }
                return;
            }

            if (grandButton != null && grandButton.containsPoint(x, y))
            {
                hoverText = record.GrandRewardClaimed
                    ? I18n.Get("junimo_echo.ui.completed_badge")
                    : (record.TotalStepsCompleted >= JunimoEchoCatalog.Steps.Count
                        ? I18n.Get("junimo_echo.grand.reward_hint")
                        : I18n.Get("junimo_echo.error.grand_locked"));
            }
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (upperRightCloseButton != null && upperRightCloseButton.containsPoint(x, y))
                return;

            JunimoEchoRecord record = JunimoEchoModule.GetLocalPlayerRecord();

            foreach (var (btn, step) in stepRows)
            {
                if (!btn.containsPoint(x, y))
                    continue;

                var status = JunimoEchoCatalog.GetStepStatus(step, record, JunimoEchoModule.IsRoomGloballyComplete(step));
                if (status == JunimoEchoStepStatus.Available && JunimoEchoModule.LocalPlayerMeetsRequirements(step))
                {
                    JunimoEchoModule.RequestClaimStep(step.StepId);
                    RecalculateLayout();
                }
                else
                {
                    Game1.playSound("cancel");
                }
                return;
            }

            if (grandButton != null && grandButton.containsPoint(x, y))
            {
                if (JunimoEchoCatalog.ValidateGrandRewardClaim(Game1.player.UniqueMultiplayerID, record).Success)
                {
                    JunimoEchoModule.RequestClaimGrandReward();
                    RecalculateLayout();
                }
                else
                {
                    Game1.playSound("cancel");
                }
            }
        }

        public override void draw(SpriteBatch b)
        {
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

            JunimoEchoRecord record = JunimoEchoModule.GetLocalPlayerRecord();
            string counterText = $"{record.TotalStepsCompleted} / {JunimoEchoCatalog.Steps.Count}";
            Vector2 csz = Game1.dialogueFont.MeasureString(counterText);
            float counterX = xPositionOnScreen + width - csz.X - 58;
            Utility.drawTextWithShadow(b, counterText, Game1.dialogueFont, new Vector2(counterX, yPositionOnScreen + 22), new Color(46, 130, 68));

            string title = I18n.Get("junimo_echo.shrine.name");
            DrawFittedText(b, title, Game1.dialogueFont, new Vector2(xPositionOnScreen + InnerMargin, yPositionOnScreen + 22), counterX - (xPositionOnScreen + InnerMargin) - 24f, Game1.textColor);

            string greeting = Game1.parseText(GetGreetingText(), Game1.smallFont, width - InnerMargin * 2 - 16);
            Utility.drawTextWithShadow(b, greeting, Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 4, yPositionOnScreen + 68), Game1.textColor * 0.82f);

            for (int i = 0; i < stepRows.Count; i++)
            {
                var (btn, step) = stepRows[i];
                int rowY = rowsStartY + i * RowHeight;
                int rowH = RowHeight - 4;

                bool roomOpen = JunimoEchoModule.IsRoomGloballyComplete(step);
                var status = JunimoEchoCatalog.GetStepStatus(step, record, roomOpen);
                bool canMeet = status == JunimoEchoStepStatus.Available && JunimoEchoModule.LocalPlayerMeetsRequirements(step);

                Color rowBg = status switch
                {
                    JunimoEchoStepStatus.Completed => new Color(224, 245, 224),
                    JunimoEchoStepStatus.RoomLocked => new Color(230, 228, 224),
                    _ => Color.White
                };

                drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15), xPositionOnScreen + InnerMargin, rowY, width - InnerMargin * 2, rowH, rowBg, 3f, drawShadow: false);

                // Vista compacta de recompensa duplicada (×2)
                string rewText = BuildRewardTag(step);
                Vector2 rwSize = Game1.smallFont.MeasureString(rewText);
                Utility.drawTextWithShadow(b, rewText, Game1.smallFont, new Vector2(btn.bounds.X - rwSize.X - 14, rowY + 6), new Color(175, 108, 18));

                float textX = xPositionOnScreen + InnerMargin + 14;
                float maxTitleW = Math.Max(80f, btn.bounds.X - rwSize.X - textX - 24f);
                string stepTitle = $"{I18n.Get(step.NameKey)}  [{record.GetStepCounter(step.StepId)}]";
                DrawFittedText(b, stepTitle, Game1.smallFont, new Vector2(textX, rowY + 6), maxTitleW, Game1.textColor);

                string reqSummary = BuildRequirementSummary(step);
                DrawFittedText(
                    b,
                    reqSummary,
                    Game1.smallFont,
                    new Vector2(textX, rowY + 28),
                    Math.Max(120f, btn.bounds.X - textX - 18f),
                    canMeet || status == JunimoEchoStepStatus.Completed ? new Color(46, 118, 52) : Game1.textColor * 0.72f);

                Color btnTint = status switch
                {
                    JunimoEchoStepStatus.Completed => new Color(190, 232, 190),
                    JunimoEchoStepStatus.RoomLocked => Color.Gray * 0.6f,
                    _ => canMeet ? new Color(186, 240, 170) : Color.Wheat * 0.85f
                };
                string btnLabel = status switch
                {
                    JunimoEchoStepStatus.Completed => I18n.Get("junimo_echo.ui.completed_btn"),
                    JunimoEchoStepStatus.RoomLocked => I18n.Get("junimo_echo.ui.locked_btn"),
                    _ => I18n.Get("junimo_echo.ui.offer_btn")
                };

                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), btn.bounds.X, btn.bounds.Y, btn.bounds.Width, btn.bounds.Height, btnTint, PillScale, drawShadow: false);
                Vector2 bls = Game1.smallFont.MeasureString(btnLabel);
                Utility.drawTextWithShadow(b, btnLabel, Game1.smallFont, new Vector2(btn.bounds.X + (btn.bounds.Width - bls.X) / 2f, btn.bounds.Y + (btn.bounds.Height - bls.Y) / 2f), Game1.textColor);
            }

            // Fila del Hito Final 6/6
            if (grandButton != null)
            {
                int grandY = rowsStartY + JunimoEchoCatalog.Steps.Count * RowHeight + 12;
                bool canGrand = JunimoEchoCatalog.ValidateGrandRewardClaim(Game1.player.UniqueMultiplayerID, record).Success;
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15), xPositionOnScreen + InnerMargin, grandY, width - InnerMargin * 2, 68, record.GrandRewardClaimed ? new Color(224, 245, 224) : new Color(255, 246, 210), 3f, drawShadow: false);
                DrawFittedText(b, I18n.Get("junimo_echo.grand.title"), Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 14, grandY + 8), grandButton.bounds.X - (xPositionOnScreen + InnerMargin) - 40, Game1.textColor);
                DrawFittedText(b, I18n.Get("junimo_echo.grand.reward_hint"), Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 14, grandY + 34), grandButton.bounds.X - (xPositionOnScreen + InnerMargin) - 40, new Color(175, 108, 18));

                string gLabel = record.GrandRewardClaimed
                    ? I18n.Get("junimo_echo.ui.completed_btn")
                    : (canGrand ? I18n.Get("junimo_echo.ui.claim_btn") : $"{record.TotalStepsCompleted}/6");
                Color gTint = record.GrandRewardClaimed
                    ? new Color(190, 232, 190)
                    : (canGrand ? new Color(255, 222, 130) : Color.Gray * 0.6f);
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), grandButton.bounds.X, grandButton.bounds.Y, grandButton.bounds.Width, grandButton.bounds.Height, gTint, PillScale, drawShadow: false);
                Vector2 gls = Game1.smallFont.MeasureString(gLabel);
                Utility.drawTextWithShadow(b, gLabel, Game1.smallFont, new Vector2(grandButton.bounds.X + (grandButton.bounds.Width - gls.X) / 2f, grandButton.bounds.Y + (grandButton.bounds.Height - gls.Y) / 2f), Game1.textColor);
            }

            if (!string.IsNullOrEmpty(bannerText))
            {
                string wrapped = Game1.parseText(bannerText, Game1.smallFont, width - InnerMargin * 2 - 48);
                Vector2 msz = Game1.smallFont.MeasureString(wrapped);
                int bw = Math.Min(width - InnerMargin * 2, (int)Math.Ceiling(msz.X) + 40);
                int bh = (int)Math.Ceiling(msz.Y) + 22;
                int bx = xPositionOnScreen + (width - bw) / 2;
                int by = yPositionOnScreen + height - bh - 12;
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), bx, by, bw, bh, bannerIsError ? new Color(255, 226, 200) : new Color(216, 248, 212));
                Utility.drawTextWithShadow(b, wrapped, Game1.smallFont, new Vector2(bx + (bw - msz.X) / 2f, by + (bh - msz.Y) / 2f), bannerIsError ? Color.DarkRed : new Color(30, 100, 40));
            }

            base.draw(b);
            if (!string.IsNullOrEmpty(hoverText))
                drawHoverText(b, hoverText, Game1.smallFont);
            drawMouse(b);
        }

        private string GetGreetingText()
        {
            JunimoEchoRecord record = JunimoEchoModule.GetLocalPlayerRecord();
            if (record.TotalStepsCompleted >= JunimoEchoCatalog.Steps.Count)
                return I18n.Get("junimo_echo.dialogue.all_done");

            bool anyUnlocked = JunimoEchoCatalog.Steps.Any(JunimoEchoModule.IsRoomGloballyComplete);
            return anyUnlocked
                ? I18n.Get("junimo_echo.dialogue.greeting")
                : I18n.Get("junimo_echo.dialogue.none_unlocked");
        }

        private string BuildRequirementSummary(JunimoEchoStep step)
        {
            var parts = new List<string>(step.Requirements.Count);
            foreach (JunimoEchoRequirement req in step.Requirements)
            {
                if (req.IsGold)
                {
                    parts.Add($"{Game1.player.Money:N0}/{req.Amount:N0}g");
                }
                else
                {
                    string name = GetItemDisplayName(req.ItemId);
                    int owned = JunimoEchoModule.CountOwnedItem(Game1.player, req.ItemId);
                    parts.Add($"{name} {owned}/{req.Amount}");
                }
            }
            return string.Join(" · ", parts);
        }

        private string BuildRewardTag(JunimoEchoStep step) =>
            step.RewardGold > 0
                ? $"×2 · +{step.RewardGold:N0}g"
                : "×2";

        private string BuildRewardTooltip(JunimoEchoStep step)
        {
            var lines = step.Rewards.Select(r => $"{r.Amount}× {GetItemDisplayName(r.ItemId)}").ToList();
            if (step.RewardGold > 0)
                lines.Add($"+{step.RewardGold:N0}g");
            return string.Join("\n", lines);
        }

        private string GetItemDisplayName(string qualifiedId)
        {
            if (!itemCache.TryGetValue(qualifiedId, out Item? item))
            {
                item = ItemRegistry.Create(qualifiedId);
                itemCache[qualifiedId] = item;
            }
            return item.DisplayName;
        }

        private static void DrawFittedText(SpriteBatch b, string text, SpriteFont font, Vector2 pos, float maxWidth, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;

            string display = text;
            if (font.MeasureString(display).X > maxWidth)
            {
                const string ellipsis = "...";
                int len = display.Length;
                while (len > 1 && font.MeasureString(display.Substring(0, len) + ellipsis).X > maxWidth)
                    len--;
                display = display.Substring(0, Math.Max(1, len)).TrimEnd() + ellipsis;
            }
            Utility.drawTextWithShadow(b, display, font, pos, color);
        }
    }
}
