using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.Quests
{
    /// <summary>
    /// Catálogo y reglas puras del Relicario de los Junimos (Issues #18, #19 y #20):
    /// cadena paralela optativa por jugador que replica las 6 salas del Centro Comunitario
    /// con recompensas duplicadas (×2), contador por misión y sin re-ejecutar eventos globales.
    /// </summary>
    public static class JunimoEchoCatalog
    {
        public const string ActionId = "Pelican4Ever_JunimoEcho";
        public const string ShrineTileSheetId = "z_Pelican4Ever_JunimoEcho";
        public const string ShrineAssetKey = "Maps/z_Pelican4Ever_JunimoEcho";
        public const string GlowAssetKey = "Mods/Pelican4Ever.SVRTMP/JunimoEcho_Glow";
        public const string GrandRewardStepId = "GrandEcho";
        public const string ReceiptModDataPrefix = "Pelican4Ever/JunimoEcho/";
        public const int RewardMultiplier = 2;

        /// <summary>
        /// Posiciones candidatas (base en capa <c>Buildings</c>) en el vestíbulo central del Centro Comunitario,
        /// lejos de la puerta (32,23), su marco en (30,18)/(34,18), la pecera (38,9) y el cofre de recompensas perdidas (22,10).
        /// </summary>
        public static IReadOnlyList<(int X, int Y)> ShrineCandidateTiles { get; } = new (int X, int Y)[]
        {
            (28, 18),
            (36, 18),
            (28, 16),
            (36, 16),
            (27, 19),
            (37, 19)
        };

        /// <summary>
        /// Los 6 pasos paralelos a las salas del Centro Comunitario. Las ofrendas evitan cultivos
        /// estacionales para que cualquier vecino pueda completarlas con el reloj 1:1 en cualquier estación.
        /// Todas las recompensas están duplicadas (×2).
        /// </summary>
        public static IReadOnlyList<JunimoEchoStep> Steps { get; } = new JunimoEchoStep[]
        {
            new(
                StepId: "CraftsRoom",
                AreaNumber: 1,
                RoomMailId: "ccCraftsRoom",
                NameKey: "junimo_echo.step.crafts.name",
                OfferingHintKey: "junimo_echo.step.crafts.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("(O)388", 99), // Wood
                    new JunimoEchoRequirement("(O)709", 10)  // Hardwood
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)725", 4),  // Oak Resin (2 × 2)
                    new JunimoEchoReward("(O)770", 40)  // Mixed Seeds (20 × 2)
                },
                RewardGold: 1000
            ),
            new(
                StepId: "Pantry",
                AreaNumber: 0,
                RoomMailId: "ccPantry",
                NameKey: "junimo_echo.step.pantry.name",
                OfferingHintKey: "junimo_echo.step.pantry.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("(O)424", 2), // Cheese
                    new JunimoEchoRequirement("(O)306", 2)  // Mayonnaise
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)621", 2)   // Quality Sprinkler (1 × 2)
                },
                RewardGold: 2000
            ),
            new(
                StepId: "FishTank",
                AreaNumber: 2,
                RoomMailId: "ccFishTank",
                NameKey: "junimo_echo.step.fishtank.name",
                OfferingHintKey: "junimo_echo.step.fishtank.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("(O)685", 50), // Bait
                    new JunimoEchoRequirement("(O)771", 30), // Fiber
                    new JunimoEchoRequirement("(O)152", 5)   // Seaweed
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)242", 4),  // Dish O' The Sea (2 × 2)
                    new JunimoEchoReward("(O)687", 2)   // Dressed Spinner (1 × 2)
                },
                RewardGold: 1500
            ),
            new(
                StepId: "BoilerRoom",
                AreaNumber: 3,
                RoomMailId: "ccBoilerRoom",
                NameKey: "junimo_echo.step.boiler.name",
                OfferingHintKey: "junimo_echo.step.boiler.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("(O)335", 4), // Iron Bar
                    new JunimoEchoRequirement("(O)336", 2), // Gold Bar
                    new JunimoEchoRequirement("(O)80", 4)   // Quartz
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)337", 2),  // Iridium Bar (1 × 2)
                    new JunimoEchoReward("(O)749", 6)   // Omni Geode (3 × 2)
                },
                RewardGold: 1500
            ),
            new(
                StepId: "Vault",
                AreaNumber: 4,
                RoomMailId: "ccVault",
                NameKey: "junimo_echo.step.vault.name",
                OfferingHintKey: "junimo_echo.step.vault.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("GOLD", 10000, IsGold: true)
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)72", 4),   // Diamond (2 × 2)
                    new JunimoEchoReward("(O)287", 6),  // Bomb (3 × 2)
                    new JunimoEchoReward("(O)253", 4)   // Triple Shot Espresso (2 × 2)
                },
                RewardGold: 0
            ),
            new(
                StepId: "Bulletin",
                AreaNumber: 5,
                RoomMailId: "ccBulletin",
                NameKey: "junimo_echo.step.bulletin.name",
                OfferingHintKey: "junimo_echo.step.bulletin.hint",
                Requirements: new[]
                {
                    new JunimoEchoRequirement("(O)395", 4), // Coffee
                    new JunimoEchoRequirement("(O)724", 2), // Maple Syrup
                    new JunimoEchoRequirement("(O)428", 2)  // Cloth
                },
                Rewards: new[]
                {
                    new JunimoEchoReward("(O)373", 2)   // Golden Pumpkin (1 × 2)
                },
                RewardGold: 2500
            )
        };

        /// <summary>Recompensa final duplicada (×2) al alcanzar 6/6 ecos completados.</summary>
        public static IReadOnlyList<JunimoEchoReward> GrandRewardItems { get; } = new[]
        {
            new JunimoEchoReward("(O)74", 2) // Prismatic Shard (1 × 2)
        };

        public const int GrandRewardGold = 5000;

        public static JunimoEchoStep? FindStep(string? stepId)
        {
            if (string.IsNullOrWhiteSpace(stepId))
                return null;
            return Steps.FirstOrDefault(s => string.Equals(s.StepId, stepId, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsJunimoEchoAction(string? actionString)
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

        public static JunimoEchoStepStatus GetStepStatus(
            JunimoEchoStep step,
            JunimoEchoRecord? record,
            bool isRoomGloballyComplete)
        {
            if (record != null && record.CompletedSteps.Contains(step.StepId))
                return JunimoEchoStepStatus.Completed;

            return isRoomGloballyComplete
                ? JunimoEchoStepStatus.Available
                : JunimoEchoStepStatus.RoomLocked;
        }

        public static JunimoEchoClaimOutcome ValidateStepClaim(
            string? stepId,
            long playerId,
            JunimoEchoRecord? record,
            bool isRoomGloballyComplete)
        {
            JunimoEchoStep? step = FindStep(stepId);
            if (step == null)
                return new JunimoEchoClaimOutcome(false, JunimoEchoClaimFailure.UnknownStep, string.Empty, 0, record?.TotalStepsCompleted ?? 0);

            record?.EnsureInitialized();
            string receiptId = BuildReceiptId(playerId, step.StepId);

            if (record != null && (record.CompletedSteps.Contains(step.StepId) || record.ClaimedRewardReceipts.Contains(receiptId)))
                return new JunimoEchoClaimOutcome(false, JunimoEchoClaimFailure.AlreadyCompleted, receiptId, record.GetStepCounter(step.StepId), record.TotalStepsCompleted);

            if (!isRoomGloballyComplete)
                return new JunimoEchoClaimOutcome(false, JunimoEchoClaimFailure.RoomNotCompletedGlobally, receiptId, record?.GetStepCounter(step.StepId) ?? 0, record?.TotalStepsCompleted ?? 0);

            return new JunimoEchoClaimOutcome(true, JunimoEchoClaimFailure.None, receiptId, (record?.GetStepCounter(step.StepId) ?? 0) + 1, (record?.TotalStepsCompleted ?? 0) + 1);
        }

        public static JunimoEchoClaimOutcome RecordStepCompletion(
            string stepId,
            long playerId,
            JunimoEchoRecord record,
            bool isRoomGloballyComplete)
        {
            JunimoEchoClaimOutcome validation = ValidateStepClaim(stepId, playerId, record, isRoomGloballyComplete);
            if (!validation.Success)
                return validation;

            JunimoEchoStep step = FindStep(stepId)!;
            record.EnsureInitialized();
            record.CompletedSteps.Add(step.StepId);
            int nextCount = record.GetStepCounter(step.StepId) + 1;
            record.StepCompletionCounters[step.StepId] = nextCount;
            record.ClaimedRewardReceipts.Add(validation.ReceiptId);

            return new JunimoEchoClaimOutcome(true, JunimoEchoClaimFailure.None, validation.ReceiptId, nextCount, record.TotalStepsCompleted);
        }

        public static JunimoEchoClaimOutcome ValidateGrandRewardClaim(long playerId, JunimoEchoRecord? record)
        {
            record?.EnsureInitialized();
            string receiptId = BuildReceiptId(playerId, GrandRewardStepId);

            if (record != null && (record.GrandRewardClaimed || record.ClaimedRewardReceipts.Contains(receiptId)))
                return new JunimoEchoClaimOutcome(false, JunimoEchoClaimFailure.AlreadyClaimed, receiptId, 1, record.TotalStepsCompleted);

            if (record == null || record.TotalStepsCompleted < Steps.Count)
                return new JunimoEchoClaimOutcome(false, JunimoEchoClaimFailure.NotAllStepsCompleted, receiptId, 0, record?.TotalStepsCompleted ?? 0);

            return new JunimoEchoClaimOutcome(true, JunimoEchoClaimFailure.None, receiptId, 1, record.TotalStepsCompleted);
        }

        public static JunimoEchoClaimOutcome RecordGrandRewardClaim(long playerId, JunimoEchoRecord record)
        {
            JunimoEchoClaimOutcome validation = ValidateGrandRewardClaim(playerId, record);
            if (!validation.Success)
                return validation;

            record.EnsureInitialized();
            record.GrandRewardClaimed = true;
            record.ClaimedRewardReceipts.Add(validation.ReceiptId);
            record.StepCompletionCounters[GrandRewardStepId] = record.GetStepCounter(GrandRewardStepId) + 1;

            return new JunimoEchoClaimOutcome(true, JunimoEchoClaimFailure.None, validation.ReceiptId, record.GetStepCounter(GrandRewardStepId), record.TotalStepsCompleted);
        }
    }
}
