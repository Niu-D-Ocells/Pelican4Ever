using System;
using System.Collections.Generic;
using System.Linq;
using Pelican4Ever.Core.Localization;

namespace Pelican4Ever.Core.Economy
{
    public enum MarketCategoryFilter
    {
        All,
        Crops,
        Fish,
        Artisan,
        Resources,
        Other
    }

    public enum MarketSortOrder
    {
        Newest,
        PriceAsc,
        PriceDesc
    }

    public sealed record MarketPageResult<T>(
        IReadOnlyList<T> Items,
        int PageIndex,
        int TotalPages,
        int TotalCount
    );

    public enum MarketTransactionStatus
    {
        Success,
        AlreadySold,
        CannotBuyOwnListing,
        InsufficientFunds,
        InvalidListing,
        InvalidPrice,
        InvalidStack,
        NotTheSeller,
        DepositInFlight
    }

    public record MarketTransactionResult(
        MarketTransactionStatus Status,
        string Message,
        int RemainingBuyerGold = 0,
        int SellerProfit = 0
    );

    /// <summary>
    /// Lógica de dominio pura para el mercado vecinal asíncrono (TASK-503).
    /// </summary>
    public static class CommunityMarketLogic
    {
        public const int MinPrice = 1;
        public const int MaxPrice = 999999;
        public const int DefaultPageSize = 6;
        public const int DefaultSoldHistoryLimit = 50;
        public const int DefaultSoldHistoryMaxDays = 7;

        public static bool IsDepositObserved(MarketListing listing, bool slotEmpty, long currentCount) =>
            listing.DepositSlot.HasValue && !listing.IsReserved && slotEmpty
            && listing.Stack > 0 && listing.DepositCountBefore >= listing.Stack
            && currentCount == listing.DepositCountBefore - listing.Stack;

        /// <summary>
        /// Comprueba si la baldosa pulsada corresponde al Puesto del Mercado Vecinal fijo en Pelican Town
        /// (huella 3×2 en tiles 62..64, Y 68..69; zona reservada 61..65, Y 67..71).
        /// En la Granja Host y residencias privadas el puesto es un edificio construible en <c>Data/Buildings</c>.
        /// </summary>
        public static bool IsMarketInteractionTile(string? locationName, int tileX, int tileY)
        {
            return MarketStallPlacementLogic.IsTownStallTile(locationName, tileX, tileY);
        }

        /// <summary>
        /// Filtra y ordena las ofertas activas del mercado vecinal según vista, categoría y criterio de ordenación.
        /// </summary>
        public static IReadOnlyList<MarketListing> FilterAndSortListings(
            IEnumerable<MarketListing>? source,
            long viewerId,
            bool mineOnly,
            MarketCategoryFilter category = MarketCategoryFilter.All,
            MarketSortOrder sort = MarketSortOrder.Newest,
            Func<MarketListing, MarketCategoryFilter>? categoryResolver = null)
        {
            if (source == null)
                return Array.Empty<MarketListing>();

            IEnumerable<MarketListing> query = mineOnly
                ? source.Where(l => !l.IsSold && l.SellerId == viewerId && (l.IsReserved || l.DepositSlot.HasValue))
                : source.Where(l => l.IsReserved && !l.IsSold && l.SellerId != viewerId);

            if (!mineOnly && category != MarketCategoryFilter.All && categoryResolver != null)
                query = query.Where(l => categoryResolver(l) == category);

            query = sort switch
            {
                MarketSortOrder.PriceAsc => query.OrderBy(l => l.PriceGold).ThenByDescending(l => l.CreatedAtUtc),
                MarketSortOrder.PriceDesc => query.OrderByDescending(l => l.PriceGold).ThenByDescending(l => l.CreatedAtUtc),
                _ => query.OrderByDescending(l => l.CreatedAtUtc).ThenBy(l => l.PriceGold)
            };

            return query.ToList();
        }

        /// <summary>Pagina una colección ordenada con índice acotado a <c>[0, TotalPages - 1]</c>.</summary>
        public static MarketPageResult<T> Paginate<T>(IReadOnlyList<T>? items, int pageIndex, int pageSize = DefaultPageSize)
        {
            if (items == null || items.Count == 0)
                return new MarketPageResult<T>(Array.Empty<T>(), 0, 1, 0);

            int safePageSize = Math.Max(1, pageSize);
            int totalPages = (int)Math.Ceiling(items.Count / (double)safePageSize);
            int clampedPage = Math.Clamp(pageIndex, 0, totalPages - 1);
            int skip = clampedPage * safePageSize;
            int take = Math.Min(safePageSize, items.Count - skip);

            var slice = new List<T>(take);
            for (int i = 0; i < take; i++)
                slice.Add(items[skip + i]);

            return new MarketPageResult<T>(slice, clampedPage, totalPages, items.Count);
        }

        /// <summary>
        /// Poda únicamente ofertas ya vendidas antiguas o por encima del límite histórico,
        /// sin tocar ofertas activas, reservadas ni depósitos en curso.
        /// </summary>
        public static int PruneSoldListings(
            IList<MarketListing>? listings,
            int maxSoldToKeep,
            DateTimeOffset nowUtc,
            TimeSpan maxSoldAge,
            ISet<string>? protectedListingIds = null)
        {
            if (listings == null || listings.Count == 0)
                return 0;

            int safeLimit = Math.Max(0, maxSoldToKeep);
            DateTimeOffset cutoff = maxSoldAge <= TimeSpan.Zero ? DateTimeOffset.MaxValue : nowUtc - maxSoldAge;

            var soldOrdered = listings
                .Where(l => l.IsSold && (protectedListingIds == null || !protectedListingIds.Contains(l.ListingId)))
                .OrderByDescending(l => l.SoldAtUtc ?? l.CreatedAtUtc)
                .ToList();

            var toRemove = new HashSet<MarketListing>();
            for (int i = 0; i < soldOrdered.Count; i++)
            {
                MarketListing candidate = soldOrdered[i];
                DateTimeOffset soldAt = candidate.SoldAtUtc ?? candidate.CreatedAtUtc;
                if (i >= safeLimit || (maxSoldAge > TimeSpan.Zero && soldAt < cutoff))
                    toRemove.Add(candidate);
            }

            if (toRemove.Count == 0)
                return 0;

            for (int i = listings.Count - 1; i >= 0; i--)
            {
                if (toRemove.Contains(listings[i]))
                    listings.RemoveAt(i);
            }

            return toRemove.Count;
        }

        /// <summary>
        /// Clasifica un objeto por categoría vanilla de Stardew Valley (<c>Object.Category</c>)
        /// para el filtro rápido del menú de mercado.
        /// </summary>
        public static MarketCategoryFilter ClassifyCategory(int vanillaCategory) => vanillaCategory switch
        {
            -75 or -79 or -80 or -81 => MarketCategoryFilter.Crops,   // vegetales, frutas, flores, forraje
            -4 => MarketCategoryFilter.Fish,                          // peces
            -26 or -27 or -18 or -14 or -5 or -6 => MarketCategoryFilter.Artisan, // artesanales, jarabes, animales
            -16 or -15 or -12 or -2 or -28 => MarketCategoryFilter.Resources,     // recursos, menas, minerales, gemas, botín
            _ => MarketCategoryFilter.Other
        };

        /// <summary>
        /// Determina si las coordenadas corresponden a la entrada o tablón de la tienda de Pierre en Town (tiles 40..45, Y 55..58).
        /// </summary>
        public static bool IsPierresDoorArea(string? locationName, int tileX, int tileY)
        {
            if (!string.Equals(locationName, "Town", StringComparison.OrdinalIgnoreCase))
                return false;

            return tileX >= 40 && tileX <= 45 && tileY >= 55 && tileY <= 58;
        }

        /// <summary>
        /// Valida si una nueva oferta cumple con las restricciones de precio y cantidad.
        /// </summary>
        public static (bool Valid, string Error) ValidateNewListing(string itemId, int stack, int priceGold, ITranslationProvider? translations = null)
        {
            var provider = translations ?? CoreI18n.Current;
            if (string.IsNullOrWhiteSpace(itemId))
                return (false, provider.Get("market.invalid_item"));

            if (stack <= 0)
                return (false, provider.Get("market.stack_greater_than_zero"));

            if (priceGold < MinPrice || priceGold > MaxPrice)
                return (false, provider.Get("market.price_range", new { min = MinPrice, max = MaxPrice }));

            return (true, string.Empty);
        }

        /// <summary>
        /// Valida la compra y calcula el oro sin cerrar la oferta antes de entregar el objeto.
        /// </summary>
        public static MarketTransactionResult ValidatePurchase(MarketListing? listing, long buyerId, int buyerGold, ITranslationProvider? translations = null)
        {
            var provider = translations ?? CoreI18n.Current;
            if (listing == null)
                return new MarketTransactionResult(MarketTransactionStatus.InvalidListing, provider.Get("market.listing_not_found"));

            if (listing.IsSold)
                return new MarketTransactionResult(MarketTransactionStatus.AlreadySold, provider.Get("market.already_bought"));

            if (listing.SellerId == buyerId)
                return new MarketTransactionResult(MarketTransactionStatus.CannotBuyOwnListing, provider.Get("market.cannot_buy_own"));

            if (buyerGold < listing.PriceGold)
                return new MarketTransactionResult(
                    MarketTransactionStatus.InsufficientFunds,
                    provider.Get("market.not_enough_gold", new { price = listing.PriceGold, current = buyerGold })
                );

            int remainingGold = buyerGold - listing.PriceGold;
            return new MarketTransactionResult(
                MarketTransactionStatus.Success,
                provider.Get("market.purchase_success", new { item = listing.ItemDisplayName, stack = listing.Stack, price = listing.PriceGold }),
                RemainingBuyerGold: remainingGold,
                SellerProfit: listing.PriceGold
            );
        }

        /// <summary>Confirma una compra después de validar y entregar el objeto en el hilo del anfitrión.</summary>
        public static MarketTransactionResult BuyListing(MarketListing? listing, long buyerId, string buyerName, int buyerGold, ITranslationProvider? translations = null)
        {
            MarketTransactionResult result = ValidatePurchase(listing, buyerId, buyerGold, translations);
            if (result.Status != MarketTransactionStatus.Success)
                return result;

            listing!.IsSold = true;
            listing.BuyerId = buyerId;
            listing.BuyerName = buyerName;
            listing.SoldAtUtc = DateTimeOffset.UtcNow;
            return result;
        }

        /// <summary>
        /// Procesa la retirada de una oferta activa por parte de su vendedor original.
        /// </summary>
        public static MarketTransactionResult CancelListing(MarketListing? listing, long requesterId, ITranslationProvider? translations = null)
        {
            var provider = translations ?? CoreI18n.Current;
            if (listing == null)
                return new MarketTransactionResult(MarketTransactionStatus.InvalidListing, provider.Get("market.listing_not_found"));

            if (listing.IsSold)
                return new MarketTransactionResult(MarketTransactionStatus.AlreadySold, provider.Get("market.already_sold"));

            if (listing.SellerId != requesterId)
                return new MarketTransactionResult(MarketTransactionStatus.NotTheSeller, provider.Get("market.not_the_seller"));

            return new MarketTransactionResult(
                MarketTransactionStatus.Success,
                provider.Get("market.withdrawn_success", new { item = listing.ItemDisplayName, stack = listing.Stack })
            );
        }
    }
}
