using System;
using System.Collections.Generic;
using System.Linq;

namespace Pelican4Ever.Core.Quests
{
    public enum JunimoEchoStepStatus
    {
        RoomLocked,
        Available,
        Completed
    }

    public enum JunimoEchoClaimFailure
    {
        None,
        UnknownStep,
        RoomNotCompletedGlobally,
        AlreadyCompleted,
        AlreadyClaimed,
        NotAllStepsCompleted
    }

    public sealed record JunimoEchoRequirement(string ItemId, int Amount, bool IsGold = false);

    public sealed record JunimoEchoReward(string ItemId, int Amount);

    public sealed record JunimoEchoStep(
        string StepId,
        int AreaNumber,
        string RoomMailId,
        string NameKey,
        string OfferingHintKey,
        IReadOnlyList<JunimoEchoRequirement> Requirements,
        IReadOnlyList<JunimoEchoReward> Rewards,
        int RewardGold
    );

    public sealed record JunimoEchoClaimOutcome(
        bool Success,
        JunimoEchoClaimFailure Failure,
        string ReceiptId,
        int NewStepCount,
        int NewTotalCompleted
    );

    /// <summary>
    /// Estado por jugador de la cadena paralela «Ecos de los Junimos» (Issues #18 y #19),
    /// persistido en <see cref="Players.PlayerRecord.JunimoEcho"/> dentro de <see cref="World.ServerWorldState"/>.
    /// </summary>
    public sealed class JunimoEchoRecord
    {
        /// <summary>Pasos completados por este jugador (entrega única por paso y jugador).</summary>
        public HashSet<string> CompletedSteps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Contador individual por misión/paso (incrementa al completar cada eco).</summary>
        public Dictionary<string, int> StepCompletionCounters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Recibos de entrega idempotente de recompensas ya acreditadas.</summary>
        public HashSet<string> ClaimedRewardReceipts { get; set; } = new(StringComparer.Ordinal);

        /// <summary>Indica si el jugador ya reclamó la recompensa final al alcanzar 6/6 ecos.</summary>
        public bool GrandRewardClaimed { get; set; }

        public int TotalStepsCompleted => CompletedSteps?.Count ?? 0;

        public int GetStepCounter(string stepId)
        {
            if (StepCompletionCounters != null && StepCompletionCounters.TryGetValue(stepId, out int count))
                return count;
            return 0;
        }

        public void EnsureInitialized()
        {
            CompletedSteps ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            StepCompletionCounters ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            ClaimedRewardReceipts ??= new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Entrega pendiente de recompensas de un eco Junimo (para clientes remotos con recibo en <c>modData</c>).
    /// </summary>
    public sealed class PendingJunimoEchoDelivery
    {
        public string ReceiptId { get; set; } = string.Empty;
        public long PlayerId { get; set; }
        public string StepId { get; set; } = string.Empty;
        public List<JunimoEchoReward> Items { get; set; } = new();
        public int Gold { get; set; }
        public bool IsGrandReward { get; set; }
    }
}
