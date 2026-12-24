using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Pelican4Ever.Core.Economy;
using Pelican4Ever.Framework;
using Pelican4Ever.Models;
using Pelican4Ever.UI;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.Tools;
using SObject = StardewValley.Object;

namespace Pelican4Ever.Modules
{
    /// <summary>
    /// Gestiona el Tablón de Mercado Vecinal Asíncrono (TASK-503).
    /// Permite compraventa de productos entre vecinos sin coincidencia horaria.
    /// </summary>
    public sealed partial class CommunityMarketModule : IModule
    {
        private static ModContext? context;

        public string Name => "CommunityMarket";

        public ModuleSide Side => ModuleSide.Both;

        public void Register(ModContext ctx)
        {
            context = ctx;
            RegisterDeliveries(ctx);
            RegisterAssets(ctx);
            ctx.Helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => CompleteMarketDeposits();

            ctx.Helper.Events.Input.ButtonPressed += OnButtonPressed;
            ctx.Helper.Events.GameLoop.GameLaunched += OnGameLaunched;
            ctx.Helper.Events.GameLoop.SaveLoaded += OnSaveLoaded;
            ctx.Helper.Events.Multiplayer.PeerConnected += OnPeerConnected;
            ctx.Helper.Events.Multiplayer.ModMessageReceived += OnModMessageReceived;
        }

        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            RegisterMarketCommands();
        }

        private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
        {
            RegisterMarketCommands();
            if (Context.IsMainPlayer && context != null)
            {
                var protectedIds = new HashSet<string>(
                    context.WorldState.PendingMarketDeliveries.Values.Select(d => d.ListingId),
                    StringComparer.Ordinal);
                CommunityMarketLogic.PruneSoldListings(
                    context.WorldState.MarketListings,
                    context.Config.MarketSoldHistoryLimit,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromDays(context.Config.MarketSoldHistoryMaxDays),
                    protectedIds);
            }
            CheckPendingMarketGold(Game1.player);
        }

        private void OnPeerConnected(object? sender, PeerConnectedEventArgs e)
        {
            if (Context.IsMainPlayer && context != null)
            {
                // Sincronizar estado completo del mercado al cliente que entra
                context.Helper.Multiplayer.SendMessage(
                    context.WorldState.MarketListings,
                    MarketMessages.SyncMarketState,
                    new[] { context.Manifest.UniqueID },
                    new[] { e.Peer.PlayerID }
                );

                Farmer? joinedFarmer = Game1.GetPlayer(e.Peer.PlayerID);
                if (joinedFarmer != null)
                {
                    CheckPendingMarketGold(joinedFarmer);
                }
            }
        }

        private static void RegisterMarketCommands()
        {
            try
            {
                if (!ChatCommands.Exists("market"))
                {
                    ChatCommands.Register(
                        "market",
                        (command, chat) => OpenMarketMenu(),
                        name => "Abre el Tablón del Mercado Vecinal (/market o /mercado)",
                        new[] { "mercado" },
                        mainOnly: false,
                        multiplayerOnly: true,
                        cheatsOnly: false
                    );
                }
            }
            catch (Exception ex)
            {
                context?.Monitor.Log($"[CommunityMarketModule] Error registrando comando /market: {ex}", LogLevel.Warn);
            }
        }

        private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
        {
            if (!Context.IsWorldReady || context == null)
                return;

            if (!e.Button.IsActionButton())
                return;

            // Respaldo de interacción para el puesto de Town si un mapa en caché aún no recargó la propiedad Action
            if (Game1.currentLocation is { } location && Game1.activeClickableMenu == null)
            {
                Vector2 grabTile = e.Cursor.GrabTile;
                if (CommunityMarketLogic.IsMarketInteractionTile(location.NameOrUniqueName, (int)grabTile.X, (int)grabTile.Y))
                {
                    OpenMarketMenu();
                    context.Helper.Input.Suppress(e.Button);
                }
            }
        }

        public static void OpenMarketMenu()
        {
            if (context == null || Game1.currentLocation == null)
                return;

            MarkMarketNoticeSeen();
            Game1.playSound("bigSelect");
            Game1.activeClickableMenu = new CommunityMarketMenu(context);
        }

        internal static void RequestBuyListing(MarketListing listing) => ExecutePurchase(listing);

        internal static (bool Ok, string Error) RequestPublishListing(Item item, int price) => PublishListing(item, price);

        internal static bool CanSellMarketItem(Item? item, out string errorKey)
        {
            if (item == null)
            {
                errorKey = "market.invalid_item";
                return false;
            }
            if (item is Tool && !(item is MeleeWeapon || item is Slingshot))
            {
                errorKey = "market.cannot_sell_tools";
                return false;
            }
            if (item is SObject questObj && questObj.questItem.Value)
            {
                errorKey = "market.invalid_item";
                return false;
            }
            if (item is SObject obj && !string.IsNullOrEmpty(obj.preservedParentSheetIndex.Value))
            {
                errorKey = "market.invalid_item";
                return false;
            }
            if (item is MeleeWeapon weapon && (weapon.enchantments.Count > 0 || weapon.GetTotalForgeLevels() > 0))
            {
                errorKey = "market.invalid_item";
                return false;
            }
            if (item is CombinedRing)
            {
                errorKey = "market.invalid_item";
                return false;
            }
            errorKey = string.Empty;
            return true;
        }

        internal static void RequestCancelListing(MarketListing listing) => CancelListing(listing);

        internal static bool HasLocalDepositInFlight() =>
            context != null && Game1.player != null
            && context.WorldState.MarketListings.Any(l => l.SellerId == Game1.player.UniqueMultiplayerID && l.DepositSlot.HasValue);

        internal static int GetPendingMarketGoldForLocalPlayer()
        {
            if (context == null || Game1.player == null)
                return 0;

            return context.WorldState.Players.TryGetValue(Game1.player.UniqueMultiplayerID, out var record)
                ? record.PendingMarketGold
                : 0;
        }

        internal static void NotifyMarketStateChanged()
        {
            UpdateUnseenListingNotice();
            if (Game1.activeClickableMenu is CommunityMarketMenu marketMenu)
                marketMenu.RefreshListings();
        }

        private static void ExecutePurchase(MarketListing listing)
        {
            if (context == null) return;

            if (Game1.player.Money < listing.PriceGold)
            {
                Game1.drawObjectDialogue(I18n.Get("market.not_enough_gold", new { price = listing.PriceGold, current = Game1.player.Money }));
                return;
            }

            Item itemToReceive = ItemRegistry.Create(listing.ItemId, listing.Stack, listing.Quality);
            if (!Game1.player.couldInventoryAcceptThisItem(itemToReceive))
            {
                Game1.drawObjectDialogue(I18n.Get("market.inventory_full"));
                return;
            }

            if (Context.IsMainPlayer)
            {
                HandleBuyListing(Game1.player.UniqueMultiplayerID, listing.ListingId);
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new BuyListingPayload { ListingId = listing.ListingId },
                    MarketMessages.BuyListingRequest,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID }
                );
            }
        }

        private static (bool Ok, string Error) PublishListing(Item item, int price)
        {
            if (context == null) return (false, I18n.Get("market.invalid_item"));

            if (!CanSellMarketItem(item, out string reasonKey))
                return (false, I18n.Get(reasonKey));

            var (valid, error) = CommunityMarketLogic.ValidateNewListing(item.QualifiedItemId, item.Stack, price);
            if (!valid)
                return (false, error);

            int slot = Game1.player.Items.IndexOf(item);
            if (slot < 0)
                return (false, I18n.Get("market.invalid_item"));

            var payload = new CreateListingPayload
            {
                RequestId = Guid.NewGuid().ToString("N"),
                InventorySlot = slot,
                ItemId = item.QualifiedItemId,
                Stack = item.Stack,
                Quality = item.Quality,
                PriceGold = price
            };

            if (Context.IsMainPlayer)
                HandleCreateListing(Game1.player.UniqueMultiplayerID, payload);
            else
                context.Helper.Multiplayer.SendMessage(payload, MarketMessages.CreateListingRequest,
                    new[] { context.Manifest.UniqueID }, new[] { Game1.MasterPlayer.UniqueMultiplayerID });
            return (true, string.Empty);
        }

        private static void CancelListing(MarketListing listing)
        {
            if (context == null) return;

            if (Context.IsMainPlayer)
            {
                HandleCancelListing(Game1.player.UniqueMultiplayerID, listing.ListingId);
            }
            else
            {
                context.Helper.Multiplayer.SendMessage(
                    new CancelListingPayload { ListingId = listing.ListingId },
                    MarketMessages.CancelListingRequest,
                    new[] { context.Manifest.UniqueID },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID }
                );
            }
        }

        private void OnModMessageReceived(object? sender, ModMessageReceivedEventArgs e)
        {
            if (context == null || e.FromModID != context.Manifest.UniqueID)
                return;

            if (HandleDeliveryMessage(e))
                return;

            if (Context.IsMainPlayer)
            {
                if (e.Type == MarketMessages.CreateListingRequest)
                {
                    var payload = e.ReadAs<CreateListingPayload>();
                    if (payload != null)
                    {
                        HandleCreateListing(e.FromPlayerID, payload);
                    }
                }
                else if (e.Type == MarketMessages.BuyListingRequest)
                {
                    var payload = e.ReadAs<BuyListingPayload>();
                    if (payload != null)
                    {
                        HandleBuyListing(e.FromPlayerID, payload.ListingId);
                    }
                }
                else if (e.Type == MarketMessages.CancelListingRequest)
                {
                    var payload = e.ReadAs<CancelListingPayload>();
                    if (payload != null)
                    {
                        HandleCancelListing(e.FromPlayerID, payload.ListingId);
                    }
                }
            }

            if (!Context.IsMainPlayer && Context.IsWorldReady && e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID)
            {
                if (e.Type == MarketMessages.ReserveListing)
                    ApplyMarketDeposit(e.ReadAs<MarketListing>());
                else if (e.Type == MarketMessages.ListingRejected)
                    ShowListingRejected();
                else if (e.Type == MarketMessages.ListingPublished && e.ReadAs<MarketListing>() is { } listing
                    && listing.SellerId == Game1.player.UniqueMultiplayerID)
                    ShowListingPublished(listing);
            }

            if (!Context.IsMainPlayer && Context.IsWorldReady && e.FromPlayerID == Game1.MasterPlayer.UniqueMultiplayerID && e.Type == MarketMessages.SyncMarketState)
            {
                var syncedList = e.ReadAs<List<MarketListing>>();
                if (syncedList != null)
                {
                    context.WorldState.MarketListings = syncedList;
                    NotifyMarketStateChanged();
                }
            }
        }

        private static void HandleBuyListing(long buyerId, string listingId)
        {
            if (context == null) return;

            MarketListing? listing = context.WorldState.MarketListings.FirstOrDefault(l => l.ListingId == listingId);
            if (listing?.IsReserved != true || listing.IsSold || HasPendingDelivery(listingId))
                return;

            Farmer? buyer = Game1.GetPlayer(buyerId);
            if (buyer == null || !buyer.isActive()) return;

            var result = CommunityMarketLogic.ValidatePurchase(listing, buyerId, buyer.Money);
            if (result.Status != MarketTransactionStatus.Success)
            {
                context.Monitor.Log($"[CommunityMarketModule] Compra de {listingId} rechazada: {result.Message}", LogLevel.Warn);
                return;
            }

            bool localBuyer = buyerId == Game1.player.UniqueMultiplayerID;
            if (localBuyer && !TryDeliverLocalItem(buyer, ItemRegistry.Create(listing.ItemId, listing.Stack, listing.Quality)))
                return;

            result = CommunityMarketLogic.BuyListing(listing, buyerId, buyer.Name, buyer.Money);
            DailyRolloverModule.SetFarmerMoney(buyer, result.RemainingBuyerGold);
            if (localBuyer)
                CreditMarketSeller(listing, result.SellerProfit);
            else
                QueueDelivery(listing, buyerId, isReturn: false);
            BroadcastMarketSync();
        }

        private static void CreditMarketSeller(MarketListing listing, int sellerProfit)
        {
            if (context == null) return;
            Farmer? seller = Game1.GetPlayer(listing.SellerId);
            if (seller != null && seller.isActive())
            {
                DailyRolloverModule.SetFarmerMoney(seller, seller.Money + sellerProfit);
                if (seller.UniqueMultiplayerID == Game1.player.UniqueMultiplayerID)
                {
                    Game1.addHUDMessage(new HUDMessage(I18n.Get("market.listing_sold", new { item = listing.ItemDisplayName, gold = sellerProfit }), HUDMessage.newQuest_type));
                }
            }
            else
            {
                // Vendedor offline: acumular en PendingMarketGold
                var record = context.WorldState.GetOrCreatePlayer(listing.SellerId, listing.SellerName);
                record.PendingMarketGold += sellerProfit;
                context.Monitor.Log($"[CommunityMarketModule] Vendedor {listing.SellerId} offline: acumulados {sellerProfit}g en PendingMarketGold.", LogLevel.Info);
            }

        }

        private static void HandleCancelListing(long requesterId, string listingId)
        {
            if (context == null) return;

            MarketListing? listing = context.WorldState.MarketListings.FirstOrDefault(l => l.ListingId == listingId);
            if (listing?.IsReserved != true || HasPendingDelivery(listingId)) return;

            var result = CommunityMarketLogic.CancelListing(listing, requesterId);
            if (result.Status != MarketTransactionStatus.Success)
                return;

            Farmer? seller = Game1.GetPlayer(requesterId);
            if (seller == null || !seller.isActive())
                return;

            if (requesterId != Game1.player.UniqueMultiplayerID)
            {
                QueueDelivery(listing, requesterId, isReturn: true);
                return;
            }

            Item returnedItem = ItemRegistry.Create(listing.ItemId, listing.Stack, listing.Quality);
            if (!TryDeliverLocalItem(seller, returnedItem))
                return;

            context.WorldState.MarketListings.Remove(listing);
            if (seller.UniqueMultiplayerID == Game1.player.UniqueMultiplayerID)
            {
                Game1.addHUDMessage(new HUDMessage(I18n.Get("market.listing_withdrawn", new { item = listing.ItemDisplayName }), HUDMessage.newQuest_type));
            }

            BroadcastMarketSync();
        }

        /// <summary>Entrega en el proceso propietario; restaura el inventario si la operación queda incompleta.</summary>
        private static bool TryDeliverLocalItem(Farmer farmer, Item item)
        {
            if (!farmer.IsLocalPlayer)
                throw new InvalidOperationException("La entrega debe ejecutarse en el cliente propietario del granjero.");
            if (!farmer.couldInventoryAcceptThisItem(item))
            {
                context?.Monitor.Log($"[CommunityMarketModule] Entrega rechazada para {farmer.Name}: inventario lleno; la oferta y el oro no cambian.", LogLevel.Warn);
                return false;
            }

            Item?[] previous = farmer.Items.ToArray();
            int[] stacks = previous.Select(i => i?.Stack ?? 0).ToArray();
            try
            {
                if (farmer.addItemToInventory(item) == null)
                    return true;
            }
            catch (Exception ex)
            {
                context?.Monitor.Log($"[CommunityMarketModule] No se pudo entregar el objeto a {farmer.Name}: {ex}", LogLevel.Error);
            }

            // No cobrar ni cerrar la oferta si una entrega inesperadamente incompleta alteró varias pilas.
            for (int i = 0; i < previous.Length; i++)
            {
                if (previous[i] is Item original)
                    original.Stack = stacks[i];
                farmer.Items[i] = previous[i];
            }
            context?.Monitor.Log($"[CommunityMarketModule] Entrega incompleta a {farmer.Name}; inventario restaurado y oferta conservada.", LogLevel.Error);
            return false;
        }

        private static void CheckPendingMarketGold(Farmer player)
        {
            if (context == null) return;

            if (context.WorldState.Players.TryGetValue(player.UniqueMultiplayerID, out var record) && record.PendingMarketGold > 0)
            {
                int pending = record.PendingMarketGold;
                DailyRolloverModule.SetFarmerMoney(player, player.Money + pending);
                if (player.UniqueMultiplayerID == Game1.player.UniqueMultiplayerID)
                {
                    Game1.addHUDMessage(new HUDMessage(I18n.Get("market.offline_profits", new { gold = pending }), HUDMessage.newQuest_type));
                }
                record.PendingMarketGold = 0;
                context.Monitor.Log($"[CommunityMarketModule] Cobrados {pending}g pendientes para jugador {player.Name} ({player.UniqueMultiplayerID}).", LogLevel.Info);
            }
        }

        private static void BroadcastMarketSync()
        {
            if (context == null) return;

            if (Context.IsMainPlayer)
            {
                var protectedIds = new HashSet<string>(
                    context.WorldState.PendingMarketDeliveries.Values.Select(d => d.ListingId),
                    StringComparer.Ordinal);
                CommunityMarketLogic.PruneSoldListings(
                    context.WorldState.MarketListings,
                    context.Config.MarketSoldHistoryLimit,
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromDays(context.Config.MarketSoldHistoryMaxDays),
                    protectedIds);
            }

            NotifyMarketStateChanged();

            context.Helper.Multiplayer.SendMessage(
                context.WorldState.MarketListings,
                MarketMessages.SyncMarketState,
                new[] { context.Manifest.UniqueID }
            );
        }
    }
}
