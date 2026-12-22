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
    /// Menú nativo de la Terminal Joja (ADR-0021).
    /// Muestra los 6 contratos paralelos de la ruta Joja (5 proyectos CD + Cine Joja),
    /// sus aportes con conteo real, recompensas duplicadas (×2), contador por misión y el bono final 6/6.
    /// </summary>
    public sealed class JojaContractMenu : IClickableMenu
    {
        private const int PreferredWidth = 920;
        private const int PreferredHeight = 760;
        private const int InnerMargin = 28;
        private const int MaxRowHeight = 72;
        private const int MinRowHeight = 46;
        private const float PillScale = 2.5f;

        private static readonly Color JojaBlue = new(28, 92, 168);
        private static readonly Color JojaRowDone = new(212, 236, 252);
        private static readonly Color JojaRowLocked = new(226, 228, 234);
        private static readonly Color JojaBtnReady = new(146, 206, 252);
        private static readonly Color JojaBtnDone = new(184, 222, 248);

        private readonly ModContext context;
        private readonly List<(ClickableComponent Button, JojaContractStep Step)> stepRows = new();
        private ClickableComponent? grandButton;
        private readonly Dictionary<string, Item> itemCache = new(StringComparer.Ordinal);

        private string? bannerText;
        private bool bannerIsError;
        private int bannerTicks;
        private string hoverText = string.Empty;
        private int rowsStartY;
        private int rowHeight = MaxRowHeight;
        private int grandY;
        private int grandHeight = 74;
        private float rowTextScale = 0.85f;
        private string cachedGreeting = string.Empty;
        private int greetingY;

        public JojaContractMenu(ModContext ctx)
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
            height = Math.Min(PreferredHeight, Math.Max(440, Game1.uiViewport.Height - 24));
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

            float greetScale = height < 620 ? 0.8f : 0.9f;
            float greetWrapWidth = Math.Max(160f, (width - InnerMargin * 2 - 12f) / greetScale);
            cachedGreeting = Game1.parseText(GetGreetingText(), Game1.smallFont, (int)greetWrapWidth);
            int greetH = (int)Math.Ceiling(Game1.smallFont.MeasureString(cachedGreeting).Y * greetScale);
            greetingY = yPositionOnScreen + 60;
            rowsStartY = greetingY + greetH + 10;

            int bottomPadding = 20;
            int grandGap = 8;
            int stepCount = JojaContractCatalog.Steps.Count;
            int availHeight = Math.Max(260, yPositionOnScreen + height - bottomPadding - rowsStartY);
            grandHeight = Math.Min(74, Math.Max(54, availHeight / 7 + 8));
            rowHeight = Math.Min(MaxRowHeight, Math.Max(MinRowHeight, (availHeight - grandGap - grandHeight) / Math.Max(1, stepCount)));
            int innerBoxH = rowHeight - 4;
            rowTextScale = innerBoxH >= 64 ? 0.9f : (innerBoxH >= 54 ? 0.8f : 0.72f);

            stepRows.Clear();
            int btnW = Math.Min(148, Math.Max(108, width / 5));
            int btnH = Math.Min(42, Math.Max(30, innerBoxH - 16));
            for (int i = 0; i < stepCount; i++)
            {
                var step = JojaContractCatalog.Steps[i];
                var btnRect = new Rectangle(
                    xPositionOnScreen + width - InnerMargin - btnW - 10,
                    rowsStartY + i * rowHeight + Math.Max(4, (innerBoxH - btnH) / 2),
                    btnW,
                    btnH);
                stepRows.Add((new ClickableComponent(btnRect, step.StepId), step));
            }

            grandY = rowsStartY + stepCount * rowHeight + grandGap;
            int grandBtnH = Math.Min(44, Math.Max(30, grandHeight - 18));
            grandButton = new ClickableComponent(
                new Rectangle(
                    xPositionOnScreen + width - InnerMargin - btnW - 10,
                    grandY + Math.Max(4, (grandHeight - grandBtnH) / 2),
                    btnW,
                    grandBtnH),
                JojaContractCatalog.GrandRewardStepId);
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

            JojaContractRecord record = JojaContractModule.GetLocalPlayerRecord();
            for (int i = 0; i < stepRows.Count; i++)
            {
                var (btn, step) = stepRows[i];
                var rowRect = new Rectangle(xPositionOnScreen + InnerMargin, rowsStartY + i * rowHeight, width - InnerMargin * 2, rowHeight - 4);
                if (!rowRect.Contains(x, y))
                    continue;

                if (btn.containsPoint(x, y))
                {
                    var status = JojaContractCatalog.GetStepStatus(step, record, JojaContractModule.IsProjectGloballyComplete(step));
                    if (status == JojaContractStepStatus.ProjectLocked)
                        hoverText = I18n.Get("joja_contract.error.project_locked");
                    else if (status == JojaContractStepStatus.Completed)
                        hoverText = I18n.Get("joja_contract.ui.completed_badge");
                    else if (!JojaContractModule.LocalPlayerMeetsRequirements(step))
                        hoverText = I18n.Get("joja_contract.error.missing_offering");
                    else
                        hoverText = I18n.Get("joja_contract.ui.submit_tooltip");
                }
                else
                {
                    hoverText = BuildRewardTooltip(step);
                }
                return;
            }

            if (grandButton != null)
            {
                var grandRowRect = new Rectangle(xPositionOnScreen + InnerMargin, grandY, width - InnerMargin * 2, grandHeight);
                if (grandRowRect.Contains(x, y))
                {
                    hoverText = record.GrandRewardClaimed
                        ? I18n.Get("joja_contract.ui.completed_badge")
                        : (record.TotalStepsCompleted >= JojaContractCatalog.Steps.Count
                            ? I18n.Get("joja_contract.grand.reward_hint")
                            : I18n.Get("joja_contract.error.grand_locked"));
                }
            }
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (Game1.player == null || (upperRightCloseButton != null && upperRightCloseButton.containsPoint(x, y)))
                return;

            JojaContractRecord record = JojaContractModule.GetLocalPlayerRecord();

            foreach (var (btn, step) in stepRows)
            {
                if (!btn.containsPoint(x, y))
                    continue;

                var status = JojaContractCatalog.GetStepStatus(step, record, JojaContractModule.IsProjectGloballyComplete(step));
                if (status == JojaContractStepStatus.Available && JojaContractModule.LocalPlayerMeetsRequirements(step))
                {
                    JojaContractModule.RequestClaimStep(step.StepId);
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
                if (JojaContractCatalog.ValidateGrandRewardClaim(Game1.player.UniqueMultiplayerID, record).Success)
                {
                    JojaContractModule.RequestClaimGrandReward();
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
            if (Game1.player == null)
                return;

            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen, yPositionOnScreen, width, height, new Color(224, 236, 250));

            JojaContractRecord record = JojaContractModule.GetLocalPlayerRecord();
            string counterText = $"{record.TotalStepsCompleted} / {JojaContractCatalog.Steps.Count}";
            Vector2 csz = Game1.dialogueFont.MeasureString(counterText);
            float counterX = xPositionOnScreen + width - csz.X - 58;
            Utility.drawTextWithShadow(b, counterText, Game1.dialogueFont, new Vector2(counterX, yPositionOnScreen + 16), JojaBlue);

            string title = I18n.Get("joja_contract.kiosk.name");
            DrawFittedText(b, title, Game1.dialogueFont, new Vector2(xPositionOnScreen + InnerMargin, yPositionOnScreen + 16), Math.Max(40f, counterX - (xPositionOnScreen + InnerMargin) - 24f), JojaBlue, 1f);

            float greetScale = height < 620 ? 0.8f : 0.9f;
            Utility.drawTextWithShadow(b, cachedGreeting, Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 2, greetingY), Game1.textColor * 0.85f, greetScale);

            for (int i = 0; i < stepRows.Count; i++)
            {
                var (btn, step) = stepRows[i];
                int rowY = rowsStartY + i * rowHeight;
                int rowH = rowHeight - 4;

                bool projectOpen = JojaContractModule.IsProjectGloballyComplete(step);
                var status = JojaContractCatalog.GetStepStatus(step, record, projectOpen);
                bool canMeet = status == JojaContractStepStatus.Available && JojaContractModule.LocalPlayerMeetsRequirements(step);

                Color rowBg = status switch
                {
                    JojaContractStepStatus.Completed => JojaRowDone,
                    JojaContractStepStatus.ProjectLocked => JojaRowLocked,
                    _ => Color.White
                };

                drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15), xPositionOnScreen + InnerMargin, rowY, width - InnerMargin * 2, rowH, rowBg, 2f, drawShadow: false);

                float lineH = Game1.smallFont.LineSpacing * rowTextScale;
                float innerPad = Math.Max(6f, (rowH - lineH * 2f - 2f) / 2f);
                float line1Y = rowY + innerPad;
                float line2Y = rowY + innerPad + lineH + 2f;

                string rewText = BuildRewardTag(step);
                float rwWidth = Game1.smallFont.MeasureString(rewText).X * rowTextScale;
                Utility.drawTextWithShadow(b, rewText, Game1.smallFont, new Vector2(btn.bounds.X - rwWidth - 14f, line1Y), JojaBlue, rowTextScale);

                float textX = xPositionOnScreen + InnerMargin + 14;
                float maxTitleW = Math.Max(20f, btn.bounds.X - rwWidth - textX - 24f);
                string stepTitle = $"{I18n.Get(step.NameKey)}  [{record.GetStepCounter(step.StepId)}]";
                DrawFittedText(b, stepTitle, Game1.smallFont, new Vector2(textX, line1Y), maxTitleW, Game1.textColor, rowTextScale);

                string reqSummary = BuildRequirementSummary(step);
                DrawFittedText(
                    b,
                    reqSummary,
                    Game1.smallFont,
                    new Vector2(textX, line2Y),
                    Math.Max(20f, btn.bounds.X - textX - 16f),
                    canMeet || status == JojaContractStepStatus.Completed ? new Color(26, 98, 158) : Game1.textColor * 0.78f,
                    rowTextScale);

                Color btnTint = status switch
                {
                    JojaContractStepStatus.Completed => JojaBtnDone,
                    JojaContractStepStatus.ProjectLocked => Color.Gray * 0.6f,
                    _ => canMeet ? JojaBtnReady : Color.Wheat * 0.85f
                };
                string btnLabel = status switch
                {
                    JojaContractStepStatus.Completed => I18n.Get("joja_contract.ui.completed_btn"),
                    JojaContractStepStatus.ProjectLocked => I18n.Get("joja_contract.ui.locked_btn"),
                    _ => I18n.Get("joja_contract.ui.submit_btn")
                };

                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), btn.bounds.X, btn.bounds.Y, btn.bounds.Width, btn.bounds.Height, btnTint, PillScale, drawShadow: false);
                DrawCenteredFittedText(b, btnLabel, Game1.smallFont, btn.bounds, Game1.textColor, rowTextScale);
            }

            if (grandButton != null)
            {
                bool canGrand = JojaContractCatalog.ValidateGrandRewardClaim(Game1.player.UniqueMultiplayerID, record).Success;
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(384, 396, 15, 15), xPositionOnScreen + InnerMargin, grandY, width - InnerMargin * 2, grandHeight, record.GrandRewardClaimed ? JojaRowDone : new Color(238, 246, 255), 2f, drawShadow: false);

                float gScale = grandHeight >= 66 ? 0.9f : 0.8f;
                float gLineH = Game1.smallFont.LineSpacing * gScale;
                float gPad = Math.Max(7f, (grandHeight - gLineH * 2f - 2f) / 2f);
                float maxGrandTextW = Math.Max(20f, grandButton.bounds.X - (xPositionOnScreen + InnerMargin) - 28f);

                DrawFittedText(b, I18n.Get("joja_contract.grand.title"), Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 14, grandY + gPad), maxGrandTextW, JojaBlue, gScale);
                DrawFittedText(b, I18n.Get("joja_contract.grand.reward_hint"), Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin + 14, grandY + gPad + gLineH + 2f), maxGrandTextW, new Color(46, 98, 160), gScale);

                string gLabel = record.GrandRewardClaimed
                    ? I18n.Get("joja_contract.ui.completed_btn")
                    : (canGrand ? I18n.Get("joja_contract.ui.claim_btn") : $"{record.TotalStepsCompleted}/{JojaContractCatalog.Steps.Count}");
                Color gTint = record.GrandRewardClaimed
                    ? JojaBtnDone
                    : (canGrand ? new Color(255, 222, 130) : Color.Gray * 0.6f);
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), grandButton.bounds.X, grandButton.bounds.Y, grandButton.bounds.Width, grandButton.bounds.Height, gTint, PillScale, drawShadow: false);
                DrawCenteredFittedText(b, gLabel, Game1.smallFont, grandButton.bounds, Game1.textColor, gScale);
            }

            if (!string.IsNullOrEmpty(bannerText))
            {
                string wrapped = Game1.parseText(bannerText, Game1.smallFont, Math.Max(160, width - InnerMargin * 2 - 48));
                Vector2 msz = Game1.smallFont.MeasureString(wrapped);
                int bw = Math.Min(width - InnerMargin * 2, (int)Math.Ceiling(msz.X) + 40);
                int bh = (int)Math.Ceiling(msz.Y) + 22;
                int bx = xPositionOnScreen + (width - bw) / 2;
                int by = Math.Max(8, yPositionOnScreen - bh - 8);
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), bx, by, bw, bh, bannerIsError ? new Color(255, 226, 200) : new Color(206, 234, 255));
                Utility.drawTextWithShadow(b, wrapped, Game1.smallFont, new Vector2(bx + (bw - msz.X) / 2f, by + (bh - msz.Y) / 2f), bannerIsError ? Color.DarkRed : JojaBlue);
            }

            base.draw(b);
            if (!string.IsNullOrEmpty(hoverText))
                drawHoverText(b, hoverText, Game1.smallFont);
            drawMouse(b);
        }

        private string GetGreetingText()
        {
            JojaContractRecord record = JojaContractModule.GetLocalPlayerRecord();
            if (record.TotalStepsCompleted >= JojaContractCatalog.Steps.Count)
                return I18n.Get("joja_contract.dialogue.all_done");

            bool anyUnlocked = JojaContractCatalog.Steps.Any(JojaContractModule.IsProjectGloballyComplete);
            return anyUnlocked
                ? I18n.Get("joja_contract.dialogue.greeting")
                : I18n.Get("joja_contract.dialogue.none_unlocked");
        }

        private string BuildRequirementSummary(JojaContractStep step)
        {
            var parts = new List<string>(step.Requirements.Count);
            foreach (JojaContractRequirement req in step.Requirements)
            {
                if (req.IsGold)
                {
                    parts.Add($"{Game1.player.Money:N0}/{req.Amount:N0}g");
                }
                else
                {
                    string name = GetItemDisplayName(req.ItemId);
                    int owned = JojaContractModule.CountOwnedItem(Game1.player, req.ItemId);
                    parts.Add($"{name} {owned}/{req.Amount}");
                }
            }
            return string.Join(" · ", parts);
        }

        private static string BuildRewardTag(JojaContractStep step) =>
            step.RewardGold > 0
                ? $"×{JojaContractCatalog.RewardMultiplier} · +{step.RewardGold:N0}g"
                : $"×{JojaContractCatalog.RewardMultiplier}";

        private string BuildRewardTooltip(JojaContractStep step)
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

        private static void DrawCenteredFittedText(SpriteBatch b, string text, SpriteFont font, Rectangle bounds, Color color, float scale)
        {
            if (string.IsNullOrEmpty(text))
                return;

            string display = FitText(text, font, Math.Max(16f, bounds.Width - 14f), scale);
            Vector2 sz = font.MeasureString(display) * scale;
            Utility.drawTextWithShadow(b, display, font, new Vector2(bounds.X + (bounds.Width - sz.X) / 2f, bounds.Y + (bounds.Height - sz.Y) / 2f), color, scale);
        }

        private static string FitText(string text, SpriteFont font, float maxWidth, float scale)
        {
            if (string.IsNullOrEmpty(text) || font.MeasureString(text).X * scale <= maxWidth)
                return text;

            const string ellipsis = "...";
            int len = text.Length;
            while (len > 1 && font.MeasureString(text.Substring(0, len) + ellipsis).X * scale > maxWidth)
                len--;
            return text.Substring(0, Math.Max(1, len)).TrimEnd() + ellipsis;
        }

        private static void DrawFittedText(SpriteBatch b, string text, SpriteFont font, Vector2 pos, float maxWidth, Color color, float scale)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Utility.drawTextWithShadow(b, FitText(text, font, maxWidth, scale), font, pos, color, scale);
        }
    }
}
