using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Pelican4Ever.Core.Economy;
using Pelican4Ever.Framework;
using Pelican4Ever.Modules;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Tools;

namespace Pelican4Ever.UI
{
    /// <summary>
    /// Menú nativo estilo vanilla para el Puesto del Mercado Vecinal (<see cref="IClickableMenu"/>).
    /// Todas las cajas de texto miden, ajustan o envuelven sus cadenas dinámicamente para evitar desbordes
    /// en español, inglés y chino.
    /// </summary>
    public sealed class CommunityMarketMenu : IClickableMenu
    {
        private enum MarketTab
        {
            Browse = 0,
            Sell = 1,
            Manage = 2
        }

        private const int PreferredWidth = 920;
        private const int PreferredHeight = 650;
        private const int InnerMargin = 28;
        private const int RowHeight = 68;
        private const int RowsPerPage = CommunityMarketLogic.DefaultPageSize;
        private const int InventoryColumns = 12;
        private const int InventoryRows = 3;
        private const int SlotSize = 60;
        private const float PillScale = 2.5f;

        private readonly ModContext context;
        private MarketTab currentTab = MarketTab.Browse;
        private MarketCategoryFilter categoryFilter = MarketCategoryFilter.All;
        private MarketSortOrder sortOrder = MarketSortOrder.Newest;
        private int currentPage;

        private int tabHeight = 56;
        private int filterBarBottomY;
        private int listStartY;
        private int actionBtnWidth = 148;
        private int footerY;

        private readonly List<ClickableComponent> tabButtons = new();
        private readonly List<ClickableComponent> filterButtons = new();
        private ClickableComponent? sortButton;
        private ClickableComponent? prevPageButton;
        private ClickableComponent? nextPageButton;

        private readonly List<(ClickableComponent Bounds, MarketListing Listing)> actionRows = new();
        private readonly List<(ClickableComponent Bounds, int SlotIndex)> inventorySlots = new();
        private readonly Dictionary<string, Item> cachedPreviewItems = new(StringComparer.Ordinal);

        private string hoverText = string.Empty;
        private Item? hoveredItem;
        private string? lastStatusBanner;
        private int statusBannerTicks;

        public CommunityMarketMenu(ModContext ctx)
            : base(0, 0, PreferredWidth, PreferredHeight, showUpperRightCloseButton: true)
        {
            context = ctx;
            RecalculateLayout();
            RebuildRows();
            CommunityMarketModule.MarkMarketNoticeSeen();
        }

        public void RefreshListings()
        {
            cachedPreviewItems.Clear();
            RebuildRows();
        }

        public void ShowStatusBanner(string message)
        {
            lastStatusBanner = message;
            statusBannerTicks = 240;
        }

        private void RecalculateLayout()
        {
            // Pestañas superiores medidas primero para calcular yPositionOnScreen sin valor stale
            string[] tabKeys = { "market.tab.browse", "market.tab.sell", "market.tab.manage" };
            int maxTabTextH = 0;
            var tabSizes = new List<(string Label, Vector2 Size)>(tabKeys.Length);
            foreach (string key in tabKeys)
            {
                string label = I18n.Get(key);
                Vector2 sz = Game1.smallFont.MeasureString(label);
                tabSizes.Add((label, sz));
                if ((int)sz.Y > maxTabTextH) maxTabTextH = (int)sz.Y;
            }
            tabHeight = Math.Max(56, maxTabTextH + 26);

            width = Math.Min(PreferredWidth, Math.Max(480, Game1.uiViewport.Width - 24));
            height = Math.Min(PreferredHeight, Math.Max(420, Game1.uiViewport.Height - tabHeight - 24));
            Vector2 topLeft = Utility.getTopLeftPositionForCenteringOnScreen(width, height);
            xPositionOnScreen = Math.Max(0, (int)topLeft.X);
            yPositionOnScreen = Math.Max(tabHeight + 8, (int)topLeft.Y + 18);

            if (upperRightCloseButton != null)
            {
                upperRightCloseButton.bounds = new Rectangle(
                    xPositionOnScreen + width - 36,
                    yPositionOnScreen - 12,
                    48,
                    48);
            }

            tabButtons.Clear();
            int tabX = xPositionOnScreen + 24;
            int tabGap = 10;
            for (int i = 0; i < tabSizes.Count; i++)
            {
                int tabW = Math.Max(140, (int)Math.Ceiling(tabSizes[i].Size.X) + 40);
                tabButtons.Add(new ClickableComponent(
                    new Rectangle(tabX, yPositionOnScreen - tabHeight + 10, tabW, tabHeight),
                    tabSizes[i].Label)
                {
                    myID = 100 + i
                });
                tabX += tabW + tabGap;
            }

            // Anchura unificada de botón de acción para que nunca desborde Comprar/Retirar
            float buyW = Game1.smallFont.MeasureString(I18n.Get("market.ui.buy_btn")).X;
            float withdrawW = Game1.smallFont.MeasureString(I18n.Get("market.ui.withdraw_btn")).X;
            actionBtnWidth = Math.Max(136, (int)Math.Ceiling(Math.Max(buyW, withdrawW)) + 40);

            // Barra de filtros + ordenación (con salto automático a 2ª fila si no cabe en 1 línea)
            filterButtons.Clear();
            MarketCategoryFilter[] filters =
            {
                MarketCategoryFilter.All,
                MarketCategoryFilter.Crops,
                MarketCategoryFilter.Fish,
                MarketCategoryFilter.Artisan,
                MarketCategoryFilter.Resources,
                MarketCategoryFilter.Other
            };

            string sortLabel = GetSortLabel(sortOrder);
            Vector2 sortSz = Game1.smallFont.MeasureString(sortLabel);
            int sortW = Math.Max(130, (int)Math.Ceiling(sortSz.X) + 32);
            int pillH = Math.Max(40, (int)Math.Ceiling(sortSz.Y) + 16);

            int barX = xPositionOnScreen + InnerMargin;
            int barY = yPositionOnScreen + 78;
            int maxRight = xPositionOnScreen + width - InnerMargin;

            int fx = barX;
            int fy = barY;
            foreach (MarketCategoryFilter f in filters)
            {
                string label = GetCategoryLabel(f);
                Vector2 ls = Game1.smallFont.MeasureString(label);
                int fw = Math.Max(68, (int)Math.Ceiling(ls.X) + 26);

                if (fx + fw > maxRight - sortW - 10 && fx > barX)
                {
                    // Si el resto de filtros se solaparía con el botón de ordenar, saltar a la siguiente línea
                    fx = barX;
                    fy += pillH + 6;
                }

                filterButtons.Add(new ClickableComponent(new Rectangle(fx, fy, fw, pillH), f.ToString())
                {
                    label = label
                });
                fx += fw + 8;
            }

            sortButton = new ClickableComponent(
                new Rectangle(maxRight - sortW, barY, sortW, pillH),
                "Sort")
            {
                label = sortLabel
            };

            filterBarBottomY = fy + pillH;
            listStartY = filterBarBottomY + 12;

            // Pie de paginación (centrado y recalculado según ancho del texto de página)
            footerY = yPositionOnScreen + height - 58;
            UpdatePaginationButtons(totalPages: 1);

            // Rejilla de inventario en pestaña Publicar (calculada tras la nota envuelta)
            inventorySlots.Clear();
            string sellHint = CommunityMarketModule.HasLocalDepositInFlight()
                ? I18n.Get("market.ui.deposit_in_flight")
                : I18n.Get("market.ui.sell_hint");
            string wrappedHint = Game1.parseText(sellHint, Game1.smallFont, width - InnerMargin * 2 - 16);
            int hintHeight = (int)Math.Ceiling(Game1.smallFont.MeasureString(wrappedHint).Y);
            int gridY = Math.Max(yPositionOnScreen + 148, yPositionOnScreen + 96 + hintHeight + 22);

            int maxGridW = width - InnerMargin * 2;
            int slotStep = Math.Min(SlotSize, maxGridW / InventoryColumns);
            int gridW = InventoryColumns * slotStep;
            int gridX = xPositionOnScreen + (width - gridW) / 2;

            int totalSlots = Math.Min(Game1.player.Items.Count, InventoryColumns * InventoryRows);
            for (int i = 0; i < totalSlots; i++)
            {
                int col = i % InventoryColumns;
                int row = i / InventoryColumns;
                inventorySlots.Add((
                    new ClickableComponent(
                        new Rectangle(gridX + col * slotStep, gridY + row * slotStep, slotStep - 4, slotStep - 4),
                        i.ToString()),
                    i));
            }
        }

        private void UpdatePaginationButtons(int totalPages)
        {
            string pageText = I18n.Get("market.ui.page", new { current = currentPage + 1, total = Math.Max(1, totalPages) });
            float textW = Game1.smallFont.MeasureString(pageText).X;
            int centerX = xPositionOnScreen + width / 2;
            int halfW = (int)Math.Ceiling(textW / 2f);
            prevPageButton = new ClickableComponent(new Rectangle(centerX - halfW - 62, footerY, 44, 40), "Prev");
            nextPageButton = new ClickableComponent(new Rectangle(centerX + halfW + 18, footerY, 44, 40), "Next");
        }

        private int GetActiveListStartY(bool mineOnly)
        {
            if (!mineOnly)
                return listStartY;

            int pendingGold = CommunityMarketModule.GetPendingMarketGoldForLocalPlayer();
            string headerText = pendingGold > 0
                ? I18n.Get("market.ui.pending_gold_footer", new { gold = pendingGold })
                : I18n.Get("market.my_listings_title");
            string wrapped = Game1.parseText(headerText, Game1.smallFont, width - InnerMargin * 2 - 8);
            int headerH = (int)Math.Ceiling(Game1.smallFont.MeasureString(wrapped).Y);
            return yPositionOnScreen + 76 + headerH + 12;
        }

        private void RebuildRows()
        {
            actionRows.Clear();
            if (currentTab == MarketTab.Sell)
                return;

            bool mineOnly = currentTab == MarketTab.Manage;
            var filtered = CommunityMarketLogic.FilterAndSortListings(
                context.WorldState.MarketListings,
                Game1.player.UniqueMultiplayerID,
                mineOnly,
                categoryFilter,
                sortOrder,
                ResolveListingCategory);

            var page = CommunityMarketLogic.Paginate(filtered, currentPage, RowsPerPage);
            currentPage = page.PageIndex;
            UpdatePaginationButtons(page.TotalPages);

            int startY = GetActiveListStartY(mineOnly);
            for (int i = 0; i < page.Items.Count; i++)
            {
                var listing = page.Items[i];
                var btnRect = new Rectangle(
                    xPositionOnScreen + width - InnerMargin - actionBtnWidth - 10,
                    startY + i * RowHeight + 10,
                    actionBtnWidth,
                    44);
                actionRows.Add((new ClickableComponent(btnRect, listing.ListingId), listing));
            }
        }

        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            base.gameWindowSizeChanged(oldBounds, newBounds);
            RecalculateLayout();
            RebuildRows();
        }

        public override void update(GameTime time)
        {
            base.update(time);
            if (statusBannerTicks > 0)
            {
                statusBannerTicks--;
                if (statusBannerTicks == 0)
                    lastStatusBanner = null;
            }
        }

        public override void receiveScrollWheelAction(int direction)
        {
            base.receiveScrollWheelAction(direction);
            if (currentTab == MarketTab.Sell)
                return;

            if (direction > 0 && currentPage > 0)
            {
                currentPage--;
                RebuildRows();
                Game1.playSound("shiny4");
            }
            else if (direction < 0)
            {
                int totalPages = GetCurrentTotalPages();
                if (currentPage < totalPages - 1)
                {
                    currentPage++;
                    RebuildRows();
                    Game1.playSound("shiny4");
                }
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
            if (b == Buttons.LeftShoulder)
            {
                int prev = ((int)currentTab + tabButtons.Count - 1) % tabButtons.Count;
                currentTab = (MarketTab)prev;
                currentPage = 0;
                RecalculateLayout();
                RebuildRows();
                Game1.playSound("smallSelect");
                return;
            }
            if (b == Buttons.RightShoulder)
            {
                int next = ((int)currentTab + 1) % tabButtons.Count;
                currentTab = (MarketTab)next;
                currentPage = 0;
                RecalculateLayout();
                RebuildRows();
                Game1.playSound("smallSelect");
                return;
            }
            base.receiveGamePadButton(b);
        }

        public override void performHoverAction(int x, int y)
        {
            base.performHoverAction(x, y);
            hoverText = string.Empty;
            hoveredItem = null;

            if (currentTab == MarketTab.Sell)
            {
                foreach (var (comp, slotIdx) in inventorySlots)
                {
                    if (comp.containsPoint(x, y) && slotIdx < Game1.player.Items.Count && Game1.player.Items[slotIdx] is Item item)
                    {
                        hoveredItem = item;
                        if (item is Tool && !(item is MeleeWeapon || item is Slingshot))
                            hoverText = I18n.Get("market.cannot_sell_tools");
                        return;
                    }
                }
                return;
            }

            bool mineOnly = currentTab == MarketTab.Manage;
            int startY = GetActiveListStartY(mineOnly);
            for (int i = 0; i < actionRows.Count; i++)
            {
                var (btn, listing) = actionRows[i];
                var rowRect = new Rectangle(xPositionOnScreen + InnerMargin, startY + i * RowHeight, width - InnerMargin * 2, RowHeight - 6);
                if (!rowRect.Contains(x, y))
                    continue;

                if (!mineOnly && btn.containsPoint(x, y))
                {
                    Item preview = GetOrCreatePreviewItem(listing);
                    if (Game1.player.Money < listing.PriceGold)
                        hoverText = I18n.Get("market.not_enough_gold", new { price = listing.PriceGold, current = Game1.player.Money });
                    else if (!Game1.player.couldInventoryAcceptThisItem(preview))
                        hoverText = I18n.Get("market.inventory_full");
                    else
                    {
                        int unitPrice = Math.Max(1, listing.PriceGold / Math.Max(1, listing.Stack));
                        hoverText = I18n.Get("market.ui.unit_price_tooltip", new { unit = unitPrice });
                    }
                }
                else
                {
                    hoveredItem = GetOrCreatePreviewItem(listing);
                }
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
                    var nextTab = (MarketTab)i;
                    if (currentTab != nextTab)
                    {
                        currentTab = nextTab;
                        currentPage = 0;
                        RecalculateLayout();
                        RebuildRows();
                        Game1.playSound("smallSelect");
                    }
                    return;
                }
            }

            if (currentTab == MarketTab.Browse)
            {
                foreach (ClickableComponent fb in filterButtons)
                {
                    if (fb.containsPoint(x, y) && Enum.TryParse(fb.name, out MarketCategoryFilter chosen))
                    {
                        if (categoryFilter != chosen)
                        {
                            categoryFilter = chosen;
                            currentPage = 0;
                            RebuildRows();
                            Game1.playSound("smallSelect");
                        }
                        return;
                    }
                }

                if (sortButton != null && sortButton.containsPoint(x, y))
                {
                    sortOrder = sortOrder switch
                    {
                        MarketSortOrder.Newest => MarketSortOrder.PriceAsc,
                        MarketSortOrder.PriceAsc => MarketSortOrder.PriceDesc,
                        _ => MarketSortOrder.Newest
                    };
                    RecalculateLayout();
                    currentPage = 0;
                    RebuildRows();
                    Game1.playSound("smallSelect");
                    return;
                }
            }

            if (currentTab != MarketTab.Sell)
            {
                int totalPages = GetCurrentTotalPages();
                if (prevPageButton != null && prevPageButton.containsPoint(x, y) && currentPage > 0)
                {
                    currentPage--;
                    RebuildRows();
                    Game1.playSound("shwip");
                    return;
                }

                if (nextPageButton != null && nextPageButton.containsPoint(x, y) && currentPage < totalPages - 1)
                {
                    currentPage++;
                    RebuildRows();
                    Game1.playSound("shwip");
                    return;
                }

                foreach (var (btn, listing) in actionRows)
                {
                    if (!btn.containsPoint(x, y))
                        continue;

                    if (currentTab == MarketTab.Browse)
                    {
                        TryBuyListing(listing);
                    }
                    else if (currentTab == MarketTab.Manage)
                    {
                        if (listing.DepositSlot.HasValue)
                        {
                            Game1.playSound("cancel");
                            ShowStatusBanner(I18n.Get("market.ui.deposit_pending"));
                        }
                        else
                        {
                            CommunityMarketModule.RequestCancelListing(listing);
                            Game1.playSound("shwip");
                        }
                    }
                    return;
                }
            }
            else
            {
                foreach (var (comp, slotIdx) in inventorySlots)
                {
                    if (!comp.containsPoint(x, y) || slotIdx >= Game1.player.Items.Count)
                        continue;

                    Item? item = Game1.player.Items[slotIdx];
                    if (item == null)
                        return;

                    if (!CommunityMarketModule.CanSellMarketItem(item, out string reasonKey))
                    {
                        Game1.playSound("cancel");
                        ShowStatusBanner(I18n.Get(reasonKey));
                        return;
                    }

                    if (CommunityMarketModule.HasLocalDepositInFlight())
                    {
                        Game1.playSound("cancel");
                        ShowStatusBanner(I18n.Get("market.ui.deposit_in_flight"));
                        return;
                    }

                    OpenPricePickerForItem(item);
                    return;
                }
            }
        }

        private void TryBuyListing(MarketListing listing)
        {
            if (Game1.player.Money < listing.PriceGold)
            {
                Game1.playSound("cancel");
                ShowStatusBanner(I18n.Get("market.not_enough_gold", new { price = listing.PriceGold, current = Game1.player.Money }));
                return;
            }

            Item itemToReceive = GetOrCreatePreviewItem(listing);
            if (!Game1.player.couldInventoryAcceptThisItem(itemToReceive))
            {
                Game1.playSound("cancel");
                ShowStatusBanner(I18n.Get("market.inventory_full"));
                return;
            }

            CommunityMarketModule.RequestBuyListing(listing);
            Game1.playSound("purchaseClick");
            RebuildRows();
        }

        private void OpenPricePickerForItem(Item item)
        {
            long rawSuggested = (long)item.salePrice(true) * Math.Max(1, item.Stack);
            int suggestedPrice = (int)Math.Clamp(rawSuggested, 10L, CommunityMarketLogic.MaxPrice);
            Game1.playSound("bigSelect");

            bool submitted = false;
            var picker = new NumberSelectionMenu(
                I18n.Get("market.gold_price_prompt", new { item = item.DisplayName, stack = item.Stack }),
                (number, price, who) =>
                {
                    submitted = true;
                    if (number > 0)
                    {
                        var (ok, error) = CommunityMarketModule.RequestPublishListing(item, number);
                        if (ok)
                        {
                            currentTab = MarketTab.Manage;
                            currentPage = 0;
                        }
                        else
                        {
                            Game1.playSound("cancel");
                            ShowStatusBanner(error);
                        }
                    }
                    Game1.activeClickableMenu = this;
                    RecalculateLayout();
                    RebuildRows();
                },
                price: -1,
                minValue: CommunityMarketLogic.MinPrice,
                maxValue: CommunityMarketLogic.MaxPrice,
                defaultNumber: suggestedPrice);

            picker.exitFunction = () =>
            {
                if (!submitted)
                {
                    Game1.activeClickableMenu = this;
                    RecalculateLayout();
                    RebuildRows();
                }
            };

            Game1.activeClickableMenu = picker;
        }

        public override void draw(SpriteBatch b)
        {
            b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.6f);

            // Pestañas superiores
            for (int i = 0; i < tabButtons.Count; i++)
            {
                ClickableComponent tab = tabButtons[i];
                bool selected = (int)currentTab == i;
                int yOffset = selected ? 4 : 0;
                int boxH = tab.bounds.Height + (selected ? 8 : 0);

                drawTextureBox(
                    b,
                    Game1.menuTexture,
                    new Rectangle(0, 256, 60, 60),
                    tab.bounds.X,
                    tab.bounds.Y + yOffset,
                    tab.bounds.Width,
                    boxH,
                    selected ? Color.White : Color.Wheat * 0.85f,
                    1f,
                    drawShadow: !selected);

                Vector2 textSize = Game1.smallFont.MeasureString(tab.name);
                Utility.drawTextWithShadow(
                    b,
                    tab.name,
                    Game1.smallFont,
                    new Vector2(
                        tab.bounds.X + (tab.bounds.Width - textSize.X) / 2f,
                        tab.bounds.Y + yOffset + (tab.bounds.Height - textSize.Y) / 2f),
                    selected ? Game1.textColor : Game1.textColor * 0.78f);
            }

            // Marco principal
            drawTextureBox(
                b,
                Game1.menuTexture,
                new Rectangle(0, 256, 60, 60),
                xPositionOnScreen,
                yPositionOnScreen,
                width,
                height,
                Color.White);

            // Cabecera: título ajustado + oro actual (sin chocar con la X)
            string goldLabel = $"{Game1.player.Money:N0}g";
            Vector2 goldSize = Game1.dialogueFont.MeasureString(goldLabel);
            float goldX = xPositionOnScreen + width - goldSize.X - 58;
            Utility.drawTextWithShadow(
                b,
                goldLabel,
                Game1.dialogueFont,
                new Vector2(goldX, yPositionOnScreen + 24),
                new Color(180, 115, 20));

            string title = I18n.Get("market.stall.name");
            float maxTitleW = Math.Max(160f, goldX - (xPositionOnScreen + InnerMargin) - 24f);
            DrawFittedText(
                b,
                title,
                Game1.dialogueFont,
                new Vector2(xPositionOnScreen + InnerMargin, yPositionOnScreen + 24),
                maxTitleW,
                Game1.textColor);

            if (currentTab == MarketTab.Browse)
                DrawBrowseTab(b);
            else if (currentTab == MarketTab.Sell)
                DrawSellTab(b);
            else
                DrawManageTab(b);

            if (!string.IsNullOrEmpty(lastStatusBanner))
            {
                string wrappedBanner = Game1.parseText(lastStatusBanner, Game1.smallFont, width - InnerMargin * 2 - 48);
                Vector2 msgSize = Game1.smallFont.MeasureString(wrappedBanner);
                int boxW = Math.Min(width - InnerMargin * 2, (int)Math.Ceiling(msgSize.X) + 40);
                int boxH = (int)Math.Ceiling(msgSize.Y) + 26;
                int boxX = xPositionOnScreen + (width - boxW) / 2;
                int boxY = footerY - boxH - 10;
                drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), boxX, boxY, boxW, boxH, new Color(255, 232, 200));
                Utility.drawTextWithShadow(
                    b,
                    wrappedBanner,
                    Game1.smallFont,
                    new Vector2(boxX + (boxW - msgSize.X) / 2f, boxY + (boxH - msgSize.Y) / 2f),
                    Color.DarkRed);
            }

            base.draw(b);

            if (hoveredItem != null)
                drawToolTip(b, hoveredItem.getDescription(), hoveredItem.DisplayName, hoveredItem);
            else if (!string.IsNullOrEmpty(hoverText))
                drawHoverText(b, hoverText, Game1.smallFont);

            drawMouse(b);
        }

        private void DrawBrowseTab(SpriteBatch b)
        {
            foreach (ClickableComponent fb in filterButtons)
            {
                bool active = string.Equals(fb.name, categoryFilter.ToString(), StringComparison.Ordinal);
                drawTextureBox(
                    b,
                    Game1.mouseCursors,
                    new Rectangle(432, 439, 9, 9),
                    fb.bounds.X,
                    fb.bounds.Y,
                    fb.bounds.Width,
                    fb.bounds.Height,
                    active ? new Color(255, 224, 150) : Color.White * 0.92f,
                    PillScale,
                    drawShadow: false);

                Vector2 ts = Game1.smallFont.MeasureString(fb.label);
                Utility.drawTextWithShadow(
                    b,
                    fb.label,
                    Game1.smallFont,
                    new Vector2(
                        fb.bounds.X + (fb.bounds.Width - ts.X) / 2f,
                        fb.bounds.Y + (fb.bounds.Height - ts.Y) / 2f),
                    active ? Game1.textColor : Game1.textColor * 0.78f);
            }

            if (sortButton != null)
            {
                drawTextureBox(
                    b,
                    Game1.mouseCursors,
                    new Rectangle(432, 439, 9, 9),
                    sortButton.bounds.X,
                    sortButton.bounds.Y,
                    sortButton.bounds.Width,
                    sortButton.bounds.Height,
                    new Color(235, 220, 195),
                    PillScale,
                    drawShadow: false);

                Vector2 ts = Game1.smallFont.MeasureString(sortButton.label);
                Utility.drawTextWithShadow(
                    b,
                    sortButton.label,
                    Game1.smallFont,
                    new Vector2(
                        sortButton.bounds.X + (sortButton.bounds.Width - ts.X) / 2f,
                        sortButton.bounds.Y + (sortButton.bounds.Height - ts.Y) / 2f),
                    Game1.textColor);
            }

            DrawListingRows(b, mineOnly: false, startY: GetActiveListStartY(mineOnly: false));
        }

        private void DrawManageTab(SpriteBatch b)
        {
            int pendingGold = CommunityMarketModule.GetPendingMarketGoldForLocalPlayer();
            string header = pendingGold > 0
                ? I18n.Get("market.ui.pending_gold_footer", new { gold = pendingGold })
                : I18n.Get("market.my_listings_title");
            string wrappedHeader = Game1.parseText(header, Game1.smallFont, width - InnerMargin * 2 - 8);
            Utility.drawTextWithShadow(
                b,
                wrappedHeader,
                Game1.smallFont,
                new Vector2(xPositionOnScreen + InnerMargin + 2, yPositionOnScreen + 76),
                pendingGold > 0 ? new Color(60, 130, 50) : Game1.textColor * 0.85f);

            DrawListingRows(b, mineOnly: true, startY: GetActiveListStartY(mineOnly: true));
        }

        private void DrawListingRows(SpriteBatch b, bool mineOnly, int startY)
        {
            if (actionRows.Count == 0)
            {
                string emptyKey = mineOnly ? "market.no_active_listings" : "market.no_listings";
                string emptyText = Game1.parseText(I18n.Get(emptyKey), Game1.dialogueFont, width - InnerMargin * 2 - 64);
                Vector2 es = Game1.dialogueFont.MeasureString(emptyText);
                int availableH = Math.Max(80, footerY - startY - 16);
                Utility.drawTextWithShadow(
                    b,
                    emptyText,
                    Game1.dialogueFont,
                    new Vector2(
                        xPositionOnScreen + (width - es.X) / 2f,
                        startY + (availableH - es.Y) / 2f),
                    Game1.textColor * 0.72f);
            }
            else
            {
                for (int i = 0; i < actionRows.Count; i++)
                {
                    var (btn, listing) = actionRows[i];
                    int rowY = startY + i * RowHeight;
                    int rowH = RowHeight - 6;

                    drawTextureBox(
                        b,
                        Game1.mouseCursors,
                        new Rectangle(384, 396, 15, 15),
                        xPositionOnScreen + InnerMargin,
                        rowY,
                        width - InnerMargin * 2,
                        rowH,
                        Color.White,
                        3f,
                        drawShadow: false);

                    Item preview = GetOrCreatePreviewItem(listing);
                    preview.drawInMenu(
                        b,
                        new Vector2(xPositionOnScreen + InnerMargin + 10, rowY + (rowH - 64) / 2f),
                        0.82f,
                        1f,
                        0.9f,
                        StackDrawType.Draw,
                        Color.White,
                        drawShadow: true);

                    string priceText = $"{listing.PriceGold:N0}g";
                    Vector2 ps = Game1.dialogueFont.MeasureString(priceText);
                    float priceX = btn.bounds.X - ps.X - 18;
                    Utility.drawTextWithShadow(
                        b,
                        priceText,
                        Game1.dialogueFont,
                        new Vector2(priceX, rowY + (rowH - ps.Y) / 2f),
                        new Color(175, 108, 18));

                    float textX = xPositionOnScreen + InnerMargin + 82;
                    float maxTextW = Math.Max(100f, priceX - textX - 16f);

                    string nameLine = $"{listing.ItemDisplayName} (x{listing.Stack})";
                    DrawFittedText(
                        b,
                        nameLine,
                        Game1.smallFont,
                        new Vector2(textX, rowY + 8),
                        maxTextW,
                        Game1.textColor);

                    string subLine = mineOnly
                        ? (listing.DepositSlot.HasValue ? I18n.Get("market.ui.deposit_pending") : I18n.Get("market.ui.active_status"))
                        : I18n.Get("market.ui.seller_line", new { seller = listing.SellerName });
                    DrawFittedText(
                        b,
                        subLine,
                        Game1.smallFont,
                        new Vector2(textX, rowY + 34),
                        maxTextW,
                        Game1.textColor * 0.72f);

                    bool canAct = mineOnly
                        ? !listing.DepositSlot.HasValue
                        : (Game1.player.Money >= listing.PriceGold && Game1.player.couldInventoryAcceptThisItem(preview));

                    Color btnTint = mineOnly
                        ? (canAct ? new Color(255, 200, 185) : Color.Gray * 0.65f)
                        : (canAct ? new Color(186, 240, 170) : Color.Gray * 0.65f);

                    drawTextureBox(
                        b,
                        Game1.mouseCursors,
                        new Rectangle(432, 439, 9, 9),
                        btn.bounds.X,
                        btn.bounds.Y,
                        btn.bounds.Width,
                        btn.bounds.Height,
                        btnTint,
                        PillScale,
                        drawShadow: false);

                    string btnLabel = mineOnly
                        ? (listing.DepositSlot.HasValue ? "..." : I18n.Get("market.ui.withdraw_btn"))
                        : I18n.Get("market.ui.buy_btn");
                    Vector2 bls = Game1.smallFont.MeasureString(btnLabel);
                    Utility.drawTextWithShadow(
                        b,
                        btnLabel,
                        Game1.smallFont,
                        new Vector2(
                            btn.bounds.X + (btn.bounds.Width - bls.X) / 2f,
                            btn.bounds.Y + (btn.bounds.Height - bls.Y) / 2f),
                        canAct ? Game1.textColor : Color.DarkGray);
                }
            }

            int totalPages = GetCurrentTotalPages();
            string pageText = I18n.Get("market.ui.page", new { current = currentPage + 1, total = totalPages });
            Vector2 pts = Game1.smallFont.MeasureString(pageText);
            Utility.drawTextWithShadow(
                b,
                pageText,
                Game1.smallFont,
                new Vector2(xPositionOnScreen + (width - pts.X) / 2f, footerY + (40 - pts.Y) / 2f),
                Game1.textColor);

            if (prevPageButton != null && currentPage > 0)
            {
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), prevPageButton.bounds.X, prevPageButton.bounds.Y, prevPageButton.bounds.Width, prevPageButton.bounds.Height, Color.White, PillScale, drawShadow: false);
                Vector2 ls = Game1.smallFont.MeasureString("<");
                Utility.drawTextWithShadow(b, "<", Game1.smallFont, new Vector2(prevPageButton.bounds.X + (prevPageButton.bounds.Width - ls.X) / 2f, prevPageButton.bounds.Y + (prevPageButton.bounds.Height - ls.Y) / 2f), Game1.textColor);
            }

            if (nextPageButton != null && currentPage < totalPages - 1)
            {
                drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), nextPageButton.bounds.X, nextPageButton.bounds.Y, nextPageButton.bounds.Width, nextPageButton.bounds.Height, Color.White, PillScale, drawShadow: false);
                Vector2 rs = Game1.smallFont.MeasureString(">");
                Utility.drawTextWithShadow(b, ">", Game1.smallFont, new Vector2(nextPageButton.bounds.X + (nextPageButton.bounds.Width - rs.X) / 2f, nextPageButton.bounds.Y + (nextPageButton.bounds.Height - rs.Y) / 2f), Game1.textColor);
            }
        }

        private void DrawSellTab(SpriteBatch b)
        {
            bool depositBusy = CommunityMarketModule.HasLocalDepositInFlight();
            string rawHint = depositBusy
                ? I18n.Get("market.ui.deposit_in_flight")
                : I18n.Get("market.ui.sell_hint");
            string wrappedHint = Game1.parseText(rawHint, Game1.smallFont, width - InnerMargin * 2 - 16);
            Utility.drawTextWithShadow(
                b,
                wrappedHint,
                Game1.smallFont,
                new Vector2(xPositionOnScreen + InnerMargin + 4, yPositionOnScreen + 86),
                depositBusy ? Color.DarkOrange : Game1.textColor);

            foreach (var (comp, slotIdx) in inventorySlots)
            {
                Item? item = slotIdx < Game1.player.Items.Count ? Game1.player.Items[slotIdx] : null;
                bool isBlockedTool = item != null && !CommunityMarketModule.CanSellMarketItem(item, out _);
                bool hovered = comp.containsPoint(Game1.getMouseX(), Game1.getMouseY());

                b.Draw(
                    Game1.menuTexture,
                    comp.bounds,
                    new Rectangle(128, 128, 64, 64),
                    hovered ? new Color(255, 240, 200) : Color.White);

                if (item != null)
                {
                    float slotScale = comp.bounds.Width / 64f;
                    item.drawInMenu(
                        b,
                        new Vector2(comp.bounds.X - 4, comp.bounds.Y - 4),
                        hovered ? slotScale * 1.06f : slotScale * 0.96f,
                        isBlockedTool ? 0.45f : 1f,
                        0.9f,
                        StackDrawType.Draw,
                        isBlockedTool ? Color.Gray : Color.White,
                        drawShadow: true);
                }
            }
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

        private int GetCurrentTotalPages()
        {
            bool mineOnly = currentTab == MarketTab.Manage;
            var filtered = CommunityMarketLogic.FilterAndSortListings(
                context.WorldState.MarketListings,
                Game1.player.UniqueMultiplayerID,
                mineOnly,
                categoryFilter,
                sortOrder,
                ResolveListingCategory);
            return CommunityMarketLogic.Paginate(filtered, currentPage, RowsPerPage).TotalPages;
        }

        private Item GetOrCreatePreviewItem(MarketListing listing)
        {
            if (cachedPreviewItems.TryGetValue(listing.ListingId, out Item? existing))
                return existing;

            Item created = ItemRegistry.Create(listing.ItemId, Math.Max(1, listing.Stack), listing.Quality);
            cachedPreviewItems[listing.ListingId] = created;
            return created;
        }

        private MarketCategoryFilter ResolveListingCategory(MarketListing listing)
        {
            Item item = GetOrCreatePreviewItem(listing);
            return CommunityMarketLogic.ClassifyCategory(item.Category);
        }

        private static string GetCategoryLabel(MarketCategoryFilter filter) => filter switch
        {
            MarketCategoryFilter.Crops => I18n.Get("market.filter.crops"),
            MarketCategoryFilter.Fish => I18n.Get("market.filter.fish"),
            MarketCategoryFilter.Artisan => I18n.Get("market.filter.artisan"),
            MarketCategoryFilter.Resources => I18n.Get("market.filter.resources"),
            MarketCategoryFilter.Other => I18n.Get("market.filter.other"),
            _ => I18n.Get("market.filter.all")
        };

        private static string GetSortLabel(MarketSortOrder sort) => sort switch
        {
            MarketSortOrder.PriceAsc => I18n.Get("market.sort.price_asc"),
            MarketSortOrder.PriceDesc => I18n.Get("market.sort.price_desc"),
            _ => I18n.Get("market.sort.newest")
        };
    }
}
