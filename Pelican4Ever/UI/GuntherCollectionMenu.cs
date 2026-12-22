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
using StardewValley.Locations;
using StardewValley.Menus;

namespace Pelican4Ever.UI
{
    /// <summary>
    /// Menú visual nativo de la colección personal de Gunther (<see cref="IClickableMenu"/>).
    /// Muestra todas las piezas donables (artefactos y minerales) con 4 estados visuales y permite
    /// donar exactamente 1 unidad de cada pieza por jugador sin bloquear el museo compartido.
    /// </summary>
    public sealed class GuntherCollectionMenu : IClickableMenu
    {
        private enum CollectionTab
        {
            Artifacts = 0,
            Minerals = 1
        }

        private const int PreferredWidth = 920;
        private const int PreferredHeight = 660;
        private const int InnerMargin = 28;
        private const int Columns = 12;
        private const int SlotSize = 62;
        private const int TabHeight = 54;

        private readonly ModContext context;
        private readonly LibraryMuseum museum;
        private CollectionTab currentTab = CollectionTab.Artifacts;
        private int scrollRow;

        private readonly List<ClickableComponent> tabButtons = new();
        private ClickableComponent? upArrow;
        private ClickableComponent? downArrow;
        private readonly List<(ClickableComponent Bounds, string ItemId, Item Preview, MuseumItemDisplayState State)> visibleCells = new();

        private readonly Dictionary<string, Item> itemCache = new(StringComparer.OrdinalIgnoreCase);
        private string hoverText = string.Empty;
        private string? bannerText;
        private bool bannerIsError;
        private int bannerTicks;
        private int visibleRows = 6;
        private int maxScrollRow;
        private int gridStartY;
        private int cachedPersonalCount;
        private int cachedGlobalCount;
        private int cachedTotalCount;
        private string cachedLegend = string.Empty;
        private HashSet<string> cachedGlobalIds = new(StringComparer.OrdinalIgnoreCase);

        public GuntherCollectionMenu(ModContext ctx, LibraryMuseum museumLocation)
            : base(0, 0, PreferredWidth, PreferredHeight, showUpperRightCloseButton: true)
        {
            context = ctx;
            museum = museumLocation;
            RecalculateLayout();
            RebuildGrid();
        }

        public void Refresh()
        {
            RebuildGrid();
        }

        public void ShowBanner(string message, bool isError)
        {
            bannerText = message;
            bannerIsError = isError;
            bannerTicks = 220;
        }

        private void RecalculateLayout()
        {
            width = Math.Min(PreferredWidth, Math.Max(480, Game1.uiViewport.Width - 24));
            height = Math.Min(PreferredHeight, Math.Max(420, Game1.uiViewport.Height - TabHeight - 24));
            Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
            xPositionOnScreen = Math.Max(0, (int)topLeft.X);
            yPositionOnScreen = Math.Max(TabHeight + 8, (int)topLeft.Y + 18);

            if (upperRightCloseButton != null)
            {
                upperRightCloseButton.bounds = new Rectangle(
                    xPositionOnScreen + width - 36,
                    yPositionOnScreen - 12,
                    48,
                    48);
            }

            tabButtons.Clear();
            string[] tabKeys = { "museum.tab.artifacts", "museum.tab.minerals" };
            int tx = xPositionOnScreen + 24;
            for (int i = 0; i < tabKeys.Length; i++)
            {
                string label = I18n.Get(tabKeys[i]);
                int tw = Math.Max(160, (int)Math.Ceiling(Game1.smallFont.MeasureString(label).X) + 40);
                tabButtons.Add(new ClickableComponent(new Rectangle(tx, yPositionOnScreen - TabHeight + 8, tw, TabHeight), label));
                tx += tw + 10;
            }

            cachedLegend = Game1.parseText(I18n.Get("museum.menu.legend"), Game1.smallFont, width - InnerMargin * 2);
            int legendH = (int)Math.Ceiling(Game1.smallFont.MeasureString(cachedLegend).Y);
            gridStartY = Math.Max(yPositionOnScreen + 106, yPositionOnScreen + 68 + legendH + 14);

            int availH = Math.Max(SlotSize * 2, yPositionOnScreen + height - 24 - gridStartY);
            visibleRows = Math.Max(2, availH / SlotSize);

            upArrow = new ClickableComponent(new Rectangle(xPositionOnScreen + width - 56, gridStartY, 40, 40), "Up");
            downArrow = new ClickableComponent(new Rectangle(xPositionOnScreen + width - 56, yPositionOnScreen + height - 80, 40, 40), "Down");
        }

        private void RebuildGrid()
        {
            visibleCells.Clear();
            var allCatalog = PersonalMuseumModule.GetDonatableCatalogIds();
            var personal = PersonalMuseumModule.GetLocalDonations();
            cachedGlobalIds = PersonalMuseumModule.GetGlobalMuseumItemIds();
            var global = cachedGlobalIds;
            cachedTotalCount = allCatalog.Count;
            cachedPersonalCount = personal.Count;
            cachedGlobalCount = global.Count;

            var ids = allCatalog.Where(id =>
            {
                bool isArch = ItemContextTagManager.HasBaseTag(id, "item_type_arch");
                return currentTab == CollectionTab.Artifacts ? isArch : !isArch;
            }).OrderBy(id => GetPreviewItem(id).DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

            int totalRows = (int)Math.Ceiling(ids.Count / (double)Columns);
            maxScrollRow = Math.Max(0, totalRows - visibleRows);
            scrollRow = Math.Clamp(scrollRow, 0, maxScrollRow);

            int maxGridW = width - InnerMargin * 2 - 44;
            int step = Math.Min(SlotSize, maxGridW / Columns);
            int gridW = Columns * step;
            int startX = xPositionOnScreen + (width - 36 - gridW) / 2;
            int startY = gridStartY;

            int firstIdx = scrollRow * Columns;
            int count = Math.Min(visibleRows * Columns, ids.Count - firstIdx);
            for (int i = 0; i < count; i++)
            {
                string id = ids[firstIdx + i];
                int col = i % Columns;
                int row = i / Columns;
                var rect = new Rectangle(startX + col * step, startY + row * step, step - 4, step - 4);
                Item preview = GetPreviewItem(id);
                var state = MuseumDonationLogic.GetDisplayState(id, personal, global, PersonalMuseumModule.HasOneInLocalInventory(id));
                visibleCells.Add((new ClickableComponent(rect, id), id, preview, state));
            }
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            base.gameWindowSizeChanged(oldBounds, newBounds);
            RecalculateLayout();
            RebuildGrid();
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

        public override void receiveScrollWheelAction(int direction)
        {
            base.receiveScrollWheelAction(direction);
            if (direction > 0 && scrollRow > 0)
            {
                scrollRow--;
                RebuildGrid();
                Game1.playSound("shiny4");
            }
            else if (direction < 0 && scrollRow < maxScrollRow)
            {
                scrollRow++;
                RebuildGrid();
                Game1.playSound("shiny4");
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
            if (b == Buttons.LeftShoulder || b == Buttons.RightShoulder)
            {
                currentTab = currentTab == CollectionTab.Artifacts ? CollectionTab.Minerals : CollectionTab.Artifacts;
                scrollRow = 0;
                RebuildGrid();
                Game1.playSound("smallSelect");
                return;
            }
            base.receiveGamePadButton(b);
        }

        public override void performHoverAction(int x, int y)
        {
            base.performHoverAction(x, y);
            hoverText = string.Empty;

            foreach (var (comp, _, preview, state) in visibleCells)
            {
                if (!comp.containsPoint(x, y))
                    continue;

                string statusLine = state switch
                {
                    MuseumItemDisplayState.DonatedByPlayer => I18n.Get("museum.state.donated_by_you"),
                    MuseumItemDisplayState.DonableNow => cachedGlobalIds.Contains(comp.name)
                        ? I18n.Get("museum.state.donable_now")
                        : I18n.Get("museum.state.place_in_museum"),
                    MuseumItemDisplayState.InMuseumOnly => I18n.Get("museum.state.in_museum_only"),
                    _ => I18n.Get("museum.state.missing")
                };
                string label = state == MuseumItemDisplayState.MissingInBoth ? "???" : preview.DisplayName;
                hoverText = $"{label}\n{statusLine}";
                return;
            }
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            base.receiveLeftClick(x, y, playSound);
            if (upperRightCloseButton != null && upperRightCloseButton.containsPoint(x, y))
                return;

            for (int i = 0; i < tabButtons.Count; i++)
            {
                if (tabButtons[i].containsPoint(x, y))
                {
                    var next = (CollectionTab)i;
                    if (currentTab != next)
                    {
                        currentTab = next;
                        scrollRow = 0;
                        RebuildGrid();
                        Game1.playSound("smallSelect");
                    }
                    return;
                }
            }

            if (upArrow != null && upArrow.containsPoint(x, y) && scrollRow > 0)
            {
                scrollRow--;
                RebuildGrid();
                Game1.playSound("shwip");
                return;
            }

            if (downArrow != null && downArrow.containsPoint(x, y) && scrollRow < maxScrollRow)
            {
                scrollRow++;
                RebuildGrid();
                Game1.playSound("shwip");
                return;
            }

            foreach (var (comp, itemId, preview, state) in visibleCells)
            {
                if (!comp.containsPoint(x, y))
                    continue;

                if (state == MuseumItemDisplayState.DonableNow)
                {
                    // Si aún NO ha sido donado al museo compartido, abrir la pantalla nativa
                    // para que el jugador elija manualmente en qué pedestal colocarlo.
                    if (!cachedGlobalIds.Contains(itemId))
                    {
                        PersonalMuseumModule.OpenManualDonationMenu(museum);
                        return;
                    }

                    if (MuseumDonationLogic.RequiresRareConfirmation(itemId))
                    {
                        QuestionDialog.Ask(
                            I18n.Get("museum.confirm_rare", new { item = preview.DisplayName }),
                            new[]
                            {
                                new Response("Yes", I18n.Get("common.yes")),
                                new Response("No", I18n.Get("common.no"))
                            },
                            (who, answer) =>
                            {
                                Game1.dialogueUp = false;
                                if (Game1.player != null)
                                    Game1.player.CanMove = true;
                                if (answer == "Yes")
                                    PersonalMuseumModule.RequestDonateItem(itemId);
                                Game1.activeClickableMenu = this;
                                RebuildGrid();
                            });
                    }
                    else
                    {
                        PersonalMuseumModule.RequestDonateItem(itemId);
                        RebuildGrid();
                    }
                }
                else
                {
                    Game1.playSound("cancel");
                }
                return;
            }
        }

        public override void draw(SpriteBatch b)
        {
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

            for (int i = 0; i < tabButtons.Count; i++)
            {
                ClickableComponent tab = tabButtons[i];
                bool selected = (int)currentTab == i;
                int yOff = selected ? 4 : 0;
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), tab.bounds.X, tab.bounds.Y + yOff, tab.bounds.Width, tab.bounds.Height + (selected ? 8 : 0), selected ? Color.White : Color.Wheat * 0.85f, 1f, drawShadow: !selected);
                Vector2 ts = Game1.smallFont.MeasureString(tab.name);
                Utility.drawTextWithShadow(b, tab.name, Game1.smallFont, new Vector2(tab.bounds.X + (tab.bounds.Width - ts.X) / 2f, tab.bounds.Y + yOff + (tab.bounds.Height - ts.Y) / 2f), selected ? Game1.textColor : Game1.textColor * 0.78f);
            }

            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), xPositionOnScreen, yPositionOnScreen, width, height, Color.White);

            string title = I18n.Get("museum.menu.title");
            string stats = $"{cachedPersonalCount}/{cachedTotalCount} · {I18n.Get("museum.menu.global_short", new { count = cachedGlobalCount })}";
            Vector2 ssz = Game1.smallFont.MeasureString(stats);
            Utility.drawTextWithShadow(b, stats, Game1.smallFont, new Vector2(xPositionOnScreen + width - ssz.X - 60, yPositionOnScreen + 28), new Color(46, 118, 52));
            Utility.drawTextWithShadow(b, title, Game1.dialogueFont, new Vector2(xPositionOnScreen + InnerMargin, yPositionOnScreen + 20), Game1.textColor);

            Utility.drawTextWithShadow(b, cachedLegend, Game1.smallFont, new Vector2(xPositionOnScreen + InnerMargin, yPositionOnScreen + 68), Game1.textColor * 0.75f);

            foreach (var (comp, _, preview, state) in visibleCells)
            {
                bool hovered = comp.containsPoint(Game1.getMouseX(), Game1.getMouseY());
                Color slotTint = state switch
                {
                    MuseumItemDisplayState.DonableNow => hovered ? new Color(180, 255, 165) : new Color(210, 250, 200),
                    MuseumItemDisplayState.DonatedByPlayer => new Color(245, 240, 222),
                    _ => hovered ? new Color(235, 225, 205) : Color.White * 0.9f
                };

                b.Draw(Game1.menuTexture, comp.bounds, new Rectangle(128, 128, 64, 64), slotTint);

                float scale = comp.bounds.Width / 64f * 0.9f;
                Vector2 itemPos = new(comp.bounds.X - 4, comp.bounds.Y - 4);
                switch (state)
                {
                    case MuseumItemDisplayState.DonatedByPlayer:
                        preview.drawInMenu(b, itemPos, scale, 1f, 0.9f, StackDrawType.Hide, Color.White, drawShadow: true);
                        b.Draw(Game1.mouseCursors, new Vector2(comp.bounds.Right - 20, comp.bounds.Bottom - 20), new Rectangle(227, 425, 9, 9), Color.LimeGreen, 0f, Vector2.Zero, 2f, SpriteEffects.None, 0.95f);
                        break;
                    case MuseumItemDisplayState.DonableNow:
                        preview.drawInMenu(b, itemPos, scale, 1f, 0.9f, StackDrawType.Hide, Color.White, drawShadow: true);
                        break;
                    case MuseumItemDisplayState.InMuseumOnly:
                        preview.drawInMenu(b, itemPos, scale, 0.45f, 0.9f, StackDrawType.Hide, Color.SlateGray, drawShadow: false);
                        break;
                    default:
                        preview.drawInMenu(b, itemPos, scale, 0.28f, 0.9f, StackDrawType.Hide, Color.Black, drawShadow: false);
                        break;
                }
            }

            if (upArrow != null && scrollRow > 0)
                b.Draw(Game1.mouseCursors, upArrow.bounds, new Rectangle(421, 459, 11, 12), Color.White);
            if (downArrow != null && scrollRow < maxScrollRow)
                b.Draw(Game1.mouseCursors, downArrow.bounds, new Rectangle(421, 472, 11, 12), Color.White);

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

        private Item GetPreviewItem(string qualifiedId)
        {
            if (!itemCache.TryGetValue(qualifiedId, out Item? item))
            {
                item = ItemRegistry.Create(qualifiedId);
                itemCache[qualifiedId] = item;
            }
            return item;
        }
    }
}
