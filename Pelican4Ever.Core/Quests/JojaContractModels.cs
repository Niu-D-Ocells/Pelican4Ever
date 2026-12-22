using System;
using System.Collections.Generic;

namespace Pelican4Ever.Core.Quests
{
    public enum JojaContractStepStatus
    {
        ProjectLocked,
        Available,
        Completed
    }

    public enum JojaContractClaimFailure
    {
        None,
        UnknownStep,
        ProjectNotCompletedGlobally,
        AlreadyCompleted,
        AlreadyClaimed,
        NotAllStepsCompleted
    }

    public sealed record JojaContractRequirement(string ItemId, int Amount, bool IsGold = false);

    public sealed record JojaContractReward(string ItemId, int Amount);

    public sealed record JojaContractStep(
        string StepId,
        string PrimaryMailId,
        string FallbackCcMailId,
        int VanillaProjectCost,
        string NameKey,
        string HintKey,
        IReadOnlyList<JojaContractRequirement> Requirements,
        IReadOnlyList<JojaContractReward> Rewards,
        int RewardGold
    );

    public sealed record JojaContractClaimOutcome(
        bool Success,
        JojaContractClaimFailure Failure,
        string ReceiptId,
        int NewStepCount,
        int NewTotalCompleted
    );

    /// <summary>
    /// Estado por jugador de la cadena paralela «Contratos de Desarrollo Joja» (ADR-0021),
    /// persistido en <see cref="Players.PlayerRecord.JojaContracts"/> dentro de <see cref="World.ServerWorldState"/>.
    /// </summary>
    public sealed class JojaContractRecord
    {
        /// <summary>Contratos completados por este jugador (entrega única por paso y jugador).</summary>
        public HashSet<string> CompletedSteps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Contador individual por contrato (incrementa al completar cada encargo).</summary>
        public Dictionary<string, int> StepCompletionCounters { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Recibos de entrega idempotente de recompensas ya acreditadas.</summary>
        public HashSet<string> ClaimedRewardReceipts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Indica si el jugador ya reclamó la recompensa corporativa final al completar 6/6 contratos.</summary>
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
            ClaimedRewardReceipts ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Entrega pendiente de recompensas de un contrato Joja (para clientes remotos con recibo en <c>modData</c>).
    /// </summary>
    public sealed class PendingJojaContractDelivery
    {
        public string ReceiptId { get; set; } = string.Empty;
        public long PlayerId { get; set; }
        public string StepId { get; set; } = string.Empty;
        public List<JojaContractReward> Items { get; set; } = new();
        public int Gold { get; set; }
        public bool IsGrandReward { get; set; }
    }
}
