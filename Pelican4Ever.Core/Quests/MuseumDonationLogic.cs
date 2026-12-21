using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.Quests
{
    public enum MuseumItemDisplayState
    {
        MissingInBoth,
        InMuseumOnly,
        DonableNow,
        DonatedByPlayer
    }

    public enum MuseumDonationFailure
    {
        None,
        InvalidItemId,
        AlreadyDonatedByPlayer
    }

    public sealed record MuseumDonationOutcome(
        bool Success,
        MuseumDonationFailure Failure,
        string NormalizedItemId,
        string ReceiptId,
        int PersonalTotal,
        bool UnlockedRustyKey
    );

    /// <summary>
    /// Lógica de dominio pura para la colección personal de Gunther / Museo:
    /// vitrina compartida intacta + donación estricta de máximo 1 ítem por jugador de cada tipo.
    /// </summary>
    public static class MuseumDonationLogic
    {
        public const int RustyKeyDonationThreshold = 60;
        public const int CompleteCollectionAchievementId = 5;
        public const string ReceiptModDataPrefix = "Pelican4Ever/Museum/Donation/";

        /// <summary>Piezas raras que piden confirmación explícita antes de donar la única unidad.</summary>
        private static readonly HashSet<string> RareConfirmItemIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "(O)74",  // Prismatic Shard
            "(O)107"  // Dinosaur Egg
        };

        public static string NormalizeQualifiedObjectId(string? rawId)
        {
            if (string.IsNullOrWhiteSpace(rawId))
                return string.Empty;

            string trimmed = rawId.Trim();
            if (trimmed.StartsWith("(O)", StringComparison.OrdinalIgnoreCase))
                return "(O)" + trimmed.Substring(3);

            if (trimmed.StartsWith("(", StringComparison.Ordinal))
                return trimmed;

            return "(O)" + trimmed;
        }

        public static string ToUnqualifiedObjectId(string? qualifiedOrRawId)
        {
            string qualified = NormalizeQualifiedObjectId(qualifiedOrRawId);
            return qualified.StartsWith("(O)", StringComparison.OrdinalIgnoreCase)
                ? qualified.Substring(3)
                : qualified;
        }

        public static string BuildReceiptId(long playerId, string? itemId)
        {
            string normalized = NormalizeQualifiedObjectId(itemId);
            return $"{playerId}_{ToUnqualifiedObjectId(normalized)}";
        }

        public static string BuildModDataReceiptKey(string? itemId) =>
            ReceiptModDataPrefix + NormalizeQualifiedObjectId(itemId);

        public static bool RequiresRareConfirmation(string? itemId) =>
            RareConfirmItemIds.Contains(NormalizeQualifiedObjectId(itemId));

        public static MuseumItemDisplayState GetDisplayState(
            string? itemId,
            ISet<string>? playerDonations,
            ISet<string>? globalMuseumItems,
            bool playerHasInInventory)
        {
            string normalized = NormalizeQualifiedObjectId(itemId);
            if (string.IsNullOrEmpty(normalized))
                return MuseumItemDisplayState.MissingInBoth;

            if (playerDonations != null && playerDonations.Contains(normalized))
                return MuseumItemDisplayState.DonatedByPlayer;

            if (playerHasInInventory)
                return MuseumItemDisplayState.DonableNow;

            if (globalMuseumItems != null && globalMuseumItems.Contains(normalized))
                return MuseumItemDisplayState.InMuseumOnly;

            return MuseumItemDisplayState.MissingInBoth;
        }

        public static MuseumDonationOutcome ValidateDonation(
            long playerId,
            string? rawItemId,
            ISet<string>? playerDonations)
        {
            string normalized = NormalizeQualifiedObjectId(rawItemId);
            if (string.IsNullOrEmpty(normalized))
                return new MuseumDonationOutcome(false, MuseumDonationFailure.InvalidItemId, string.Empty, string.Empty, playerDonations?.Count ?? 0, false);

            string receiptId = BuildReceiptId(playerId, normalized);
            if (playerDonations != null && playerDonations.Contains(normalized))
                return new MuseumDonationOutcome(false, MuseumDonationFailure.AlreadyDonatedByPlayer, normalized, receiptId, playerDonations.Count, false);

            int nextTotal = (playerDonations?.Count ?? 0) + 1;
            return new MuseumDonationOutcome(true, MuseumDonationFailure.None, normalized, receiptId, nextTotal, nextTotal >= RustyKeyDonationThreshold);
        }

        public static MuseumDonationOutcome RecordDonation(
            long playerId,
            string? rawItemId,
            ISet<string> playerDonations)
        {
            if (playerDonations == null)
                throw new ArgumentNullException(nameof(playerDonations));

            MuseumDonationOutcome validation = ValidateDonation(playerId, rawItemId, playerDonations);
            if (!validation.Success)
                return validation;

            playerDonations.Add(validation.NormalizedItemId);
            return validation with { PersonalTotal = playerDonations.Count, UnlockedRustyKey = playerDonations.Count >= RustyKeyDonationThreshold };
        }

        /// <summary>
        /// Calcula el conteo de donaciones personales por etiqueta de contexto (<c>MuseumRewards.TargetContextTags</c>)
        /// para alimentar <c>LibraryMuseum.GetDonatedByContextTag</c>.
        /// </summary>
        public static Dictionary<string, int> CountPersonalDonationsByTag(
            IEnumerable<string>? playerDonations,
            IEnumerable<string>? targetTags,
            Func<string, string, bool> hasBaseTag)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (targetTags == null)
                return result;

            foreach (string tag in targetTags)
                result[tag] = 0;

            if (playerDonations == null || result.Count == 0)
                return result;

            string[] keys = result.Keys.ToArray();
            foreach (string rawId in playerDonations.Select(NormalizeQualifiedObjectId).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(rawId))
                    continue;

                foreach (string tag in keys)
                {
                    if (tag.Length == 0 || hasBaseTag(rawId, tag))
                        result[tag]++;
                }
            }

            return result;
        }

        /// <summary>
        /// Realiza un backfill único de las piezas ya expuestas en <c>MuseumPieces</c> hacia la colección
        /// personal del anfitrión en guardados existentes, sin alterar a otros jugadores.
        /// </summary>
        public static int BackfillHostDonations(
            ISet<string> hostDonations,
            IEnumerable<string>? globalMuseumPieces,
            bool alreadyBackfilled)
        {
            if (alreadyBackfilled || hostDonations == null || globalMuseumPieces == null || hostDonations.Count > 0)
                return 0;

            int added = 0;
            foreach (string raw in globalMuseumPieces)
            {
                string normalized = NormalizeQualifiedObjectId(raw);
                if (!string.IsNullOrEmpty(normalized) && hostDonations.Add(normalized))
                    added++;
            }
            return added;
        }
    }
}
