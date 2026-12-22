using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.Quests
{
    /// <summary>
    /// Catálogo y reglas puras de los Contratos de Desarrollo Joja (ADR-0021):
    /// contraparte complementaria de <see cref="JunimoEchoCatalog"/> para la ruta JojaMart,
    /// con 6 contratos paralelos (5 proyectos CD + Cine Joja), recompensas duplicadas (×2),
    /// contador por misión y exclusividad de ruta sin alterar <c>JojaCDMenu</c> ni el evento <c>502261</c>.
    /// </summary>
    public static class JojaContractCatalog
    {
        public const string ActionId = "Pelican4Ever_JojaContract";
        public const string KioskTileSheetId = "z_Pelican4Ever_JojaKiosk";
        public const string KioskAssetKey = "Maps/z_Pelican4Ever_JojaKiosk";
        public const string GlowAssetKey = "Mods/Pelican4Ever.SVRTMP/JojaKiosk_Glow";
        public const string GrandRewardStepId = "GrandContract";
        public const string ReceiptModDataPrefix = "Pelican4Ever/JojaContract/";
        public const string JojaMemberMailId = "JojaMember";
        public const int RewardMultiplier = 2;

        /// <summary>
        /// Posiciones candidatas (base en capa <c>Buildings</c>) en <c>Maps/JojaMart</c> (30×30):
        /// zona abierta entre el pasillo principal (13..14,29) y el mostrador de Morris (19..24,23..25),
        /// sin obstruir <c>JojaShop</c> (10,24..25) ni <c>JoinJoja</c> (21,25).
        /// </summary>
        public static IReadOnlyList<(int X, int Y)> JojaMartCandidateTiles { get; } = new (int X, int Y)[]
        {
            (17, 23),
            (26, 24),
            (16, 23),
            (25, 24),
            (18, 22),
            (17, 22)
        };

        /// <summary>
        /// Posiciones candidatas (base en capa <c>Buildings</c>) en <c>Maps/CommunityCenter_Joja</c> (70×30):
        /// suelo abierto del almacén Joja con fila superior (<c>y - 1</c>) despejada en <c>Front</c>.
        /// </summary>
        public static IReadOnlyList<(int X, int Y)> WarehouseCandidateTiles { get; } = new (int X, int Y)[]
        {
            (30, 14),
            (34, 14),
            (28, 14),
            (32, 14),
            (26, 14)
        };

        /// <summary>
        /// Los 6 contratos paralelos de la ruta Joja (5 proyectos de <c>JojaCDMenu</c> + Cine Joja).
        /// Todos los aportes son independientes de la estación (compatibles con reloj 1:1)
        /// y todas las recompensas están duplicadas (×2).
        /// </summary>
        public static IReadOnlyList<JojaContractStep> Steps { get; } = new JojaContractStep[]
        {
            new(
                StepId: "CraftsRoom",
                PrimaryMailId: "jojaCraftsRoom",
                FallbackCcMailId: "ccCraftsRoom",
                VanillaProjectCost: 25000,
                NameKey: "joja_contract.step.crafts.name",
                HintKey: "joja_contract.step.crafts.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 5000, IsGold: true),
                    new JojaContractRequirement("(O)388", 100) // Wood
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)167", 6),  // Joja Cola (3 × 2)
                    new JojaContractReward("(O)770", 40), // Mixed Seeds (20 × 2)
                    new JojaContractReward("(O)725", 4)   // Oak Resin (2 × 2)
                },
                RewardGold: 0
            ),
            new(
                StepId: "Pantry",
                PrimaryMailId: "jojaPantry",
                FallbackCcMailId: "ccPantry",
                VanillaProjectCost: 35000,
                NameKey: "joja_contract.step.pantry.name",
                HintKey: "joja_contract.step.pantry.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 7000, IsGold: true),
                    new JojaContractRequirement("(O)382", 15) // Coal
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)621", 2),  // Quality Sprinkler (1 × 2)
                    new JojaContractReward("(O)369", 20)  // Quality Fertilizer (10 × 2)
                },
                RewardGold: 0
            ),
            new(
                StepId: "FishTank",
                PrimaryMailId: "jojaFishTank",
                FallbackCcMailId: "ccFishTank",
                VanillaProjectCost: 20000,
                NameKey: "joja_contract.step.fishtank.name",
                HintKey: "joja_contract.step.fishtank.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 4000, IsGold: true),
                    new JojaContractRequirement("(O)334", 5) // Copper Bar
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)219", 4), // Trout Soup (2 × 2)
                    new JojaContractReward("(O)687", 2)  // Dressed Spinner (1 × 2)
                },
                RewardGold: 1000
            ),
            new(
                StepId: "BoilerRoom",
                PrimaryMailId: "jojaBoilerRoom",
                FallbackCcMailId: "ccBoilerRoom",
                VanillaProjectCost: 15000,
                NameKey: "joja_contract.step.boiler.name",
                HintKey: "joja_contract.step.boiler.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 3000, IsGold: true),
                    new JojaContractRequirement("(O)335", 5) // Iron Bar
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)337", 2), // Iridium Bar (1 × 2)
                    new JojaContractReward("(O)749", 6)  // Omni Geode (3 × 2)
                },
                RewardGold: 1000
            ),
            new(
                StepId: "Vault",
                PrimaryMailId: "jojaVault",
                FallbackCcMailId: "ccVault",
                VanillaProjectCost: 40000,
                NameKey: "joja_contract.step.vault.name",
                HintKey: "joja_contract.step.vault.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 10000, IsGold: true)
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)72", 4),  // Diamond (2 × 2)
                    new JojaContractReward("(O)287", 6), // Bomb (3 × 2)
                    new JojaContractReward("(O)253", 4)  // Triple Shot Espresso (2 × 2)
                },
                RewardGold: 0
            ),
            new(
                StepId: "MovieTheater",
                PrimaryMailId: "ccMovieTheaterJoja",
                FallbackCcMailId: "ccMovieTheater",
                VanillaProjectCost: 500000,
                NameKey: "joja_contract.step.theater.name",
                HintKey: "joja_contract.step.theater.hint",
                Requirements: new[]
                {
                    new JojaContractRequirement("GOLD", 12500, IsGold: true),
                    new JojaContractRequirement("(O)395", 4) // Coffee
                },
                Rewards: new[]
                {
                    new JojaContractReward("(O)337", 4), // Iridium Bar (2 × 2)
                    new JojaContractReward("(O)74", 2)   // Prismatic Shard (1 × 2)
                },
                RewardGold: 0
            )
        };

        /// <summary>Recompensa corporativa final duplicada (×2) al alcanzar 6/6 contratos completados.</summary>
        public static IReadOnlyList<JojaContractReward> GrandRewardItems { get; } = new[]
        {
            new JojaContractReward("(O)74", 2) // Prismatic Shard (1 × 2)
        };

        public const int GrandRewardGold = 7500;

        public static IReadOnlyList<(int X, int Y)> GetCandidateTilesForLocation(string? locationName)
        {
            if (string.Equals(locationName, "CommunityCenter", StringComparison.OrdinalIgnoreCase))
                return WarehouseCandidateTiles;
            if (string.Equals(locationName, "JojaMart", StringComparison.OrdinalIgnoreCase))
                return JojaMartCandidateTiles;
            return Array.Empty<(int X, int Y)>();
        }

        public static JojaContractStep? FindStep(string? stepId)
        {
            if (string.IsNullOrWhiteSpace(stepId))
                return null;
            return Steps.FirstOrDefault(s => string.Equals(s.StepId, stepId, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsJojaContractAction(string? actionString)
        {
            if (string.IsNullOrWhiteSpace(actionString))
                return false;
            string trimmed = actionString.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            string token = spaceIdx >= 0 ? trimmed.Substring(0, spaceIdx) : trimmed;
            return string.Equals(token, ActionId, StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildReceiptId(long playerId, string stepId) =>
            $"{playerId}_{stepId.ToLowerInvariant()}";

        public static string BuildModDataReceiptKey(string receiptId) =>
            ReceiptModDataPrefix + receiptId;

        /// <summary>
        /// Determina si un proyecto Joja está completado globalmente en el servidor (case-insensitive
        /// para tolerar variantes heredadas como <c>JojaVault</c>). Mantiene exclusividad frente a la ruta CC:
        /// los 5 proyectos CD exigen siempre <c>JojaMember</c> (evita que reparar el invernadero privado del host
        /// por vía Joja abra el contrato <c>Pantry</c> en un servidor CC); <c>MovieTheater</c> acepta
        /// <c>ccMovieTheaterJoja</c> o <c>JojaMember</c> + <c>ccMovieTheater</c>.
        /// </summary>
        public static bool IsProjectUnlockedByMails(JojaContractStep step, IEnumerable<string>? masterMails)
        {
            if (masterMails == null)
                return false;

            bool isJojaMember = false;
            bool hasPrimary = false;
            bool hasFallbackCc = false;

            foreach (string raw in masterMails)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                if (string.Equals(raw, step.PrimaryMailId, StringComparison.OrdinalIgnoreCase))
                    hasPrimary = true;
                if (string.Equals(raw, JojaMemberMailId, StringComparison.OrdinalIgnoreCase))
                    isJojaMember = true;
                if (string.Equals(raw, step.FallbackCcMailId, StringComparison.OrdinalIgnoreCase))
                    hasFallbackCc = true;
            }

            if (string.Equals(step.StepId, "MovieTheater", StringComparison.OrdinalIgnoreCase))
                return hasPrimary || (isJojaMember && hasFallbackCc);

            return isJojaMember && (hasPrimary || hasFallbackCc);
        }

        public static JojaContractStepStatus GetStepStatus(
            JojaContractStep step,
            JojaContractRecord? record,
            bool isProjectGloballyComplete)
        {
            if (record != null && record.CompletedSteps.Contains(step.StepId))
                return JojaContractStepStatus.Completed;

            return isProjectGloballyComplete
                ? JojaContractStepStatus.Available
                : JojaContractStepStatus.ProjectLocked;
        }

        public static JojaContractClaimOutcome ValidateStepClaim(
            string? stepId,
            long playerId,
            JojaContractRecord? record,
            bool isProjectGloballyComplete)
        {
            JojaContractStep? step = FindStep(stepId);
            if (step == null)
                return new JojaContractClaimOutcome(false, JojaContractClaimFailure.UnknownStep, string.Empty, 0, record?.TotalStepsCompleted ?? 0);

            record?.EnsureInitialized();
            string receiptId = BuildReceiptId(playerId, step.StepId);

            if (record != null && (record.CompletedSteps.Contains(step.StepId) || record.ClaimedRewardReceipts.Contains(receiptId)))
                return new JojaContractClaimOutcome(false, JojaContractClaimFailure.AlreadyCompleted, receiptId, record.GetStepCounter(step.StepId), record.TotalStepsCompleted);

            if (!isProjectGloballyComplete)
                return new JojaContractClaimOutcome(false, JojaContractClaimFailure.ProjectNotCompletedGlobally, receiptId, record?.GetStepCounter(step.StepId) ?? 0, record?.TotalStepsCompleted ?? 0);

            return new JojaContractClaimOutcome(true, JojaContractClaimFailure.None, receiptId, (record?.GetStepCounter(step.StepId) ?? 0) + 1, (record?.TotalStepsCompleted ?? 0) + 1);
        }

        public static JojaContractClaimOutcome RecordStepCompletion(
            string stepId,
            long playerId,
            JojaContractRecord record,
            bool isProjectGloballyComplete)
        {
            JojaContractClaimOutcome validation = ValidateStepClaim(stepId, playerId, record, isProjectGloballyComplete);
            if (!validation.Success)
                return validation;

            JojaContractStep step = FindStep(stepId)!;
            record.EnsureInitialized();
            record.CompletedSteps.Add(step.StepId);
            int nextCount = record.GetStepCounter(step.StepId) + 1;
            record.StepCompletionCounters[step.StepId] = nextCount;
            record.ClaimedRewardReceipts.Add(validation.ReceiptId);

            return new JojaContractClaimOutcome(true, JojaContractClaimFailure.None, validation.ReceiptId, nextCount, record.TotalStepsCompleted);
        }

        public static JojaContractClaimOutcome ValidateGrandRewardClaim(long playerId, JojaContractRecord? record)
        {
            record?.EnsureInitialized();
            string receiptId = BuildReceiptId(playerId, GrandRewardStepId);

            if (record != null && (record.GrandRewardClaimed || record.ClaimedRewardReceipts.Contains(receiptId)))
                return new JojaContractClaimOutcome(false, JojaContractClaimFailure.AlreadyClaimed, receiptId, 1, record.TotalStepsCompleted);

            if (record == null || record.TotalStepsCompleted < Steps.Count)
                return new JojaContractClaimOutcome(false, JojaContractClaimFailure.NotAllStepsCompleted, receiptId, 0, record?.TotalStepsCompleted ?? 0);

            return new JojaContractClaimOutcome(true, JojaContractClaimFailure.None, receiptId, 1, record.TotalStepsCompleted);
        }

        public static JojaContractClaimOutcome RecordGrandRewardClaim(long playerId, JojaContractRecord record)
        {
            JojaContractClaimOutcome validation = ValidateGrandRewardClaim(playerId, record);
            if (!validation.Success)
                return validation;

            record.EnsureInitialized();
            record.GrandRewardClaimed = true;
            record.ClaimedRewardReceipts.Add(validation.ReceiptId);
            record.StepCompletionCounters[GrandRewardStepId] = record.GetStepCounter(GrandRewardStepId) + 1;

            return new JojaContractClaimOutcome(true, JojaContractClaimFailure.None, validation.ReceiptId, record.GetStepCounter(GrandRewardStepId), record.TotalStepsCompleted);
        }
    }
}
