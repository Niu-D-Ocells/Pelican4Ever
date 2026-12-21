using System.Collections.Generic;
using Pelican4Ever.Core.Quests;

namespace Pelican4Ever.Models
{
    public static class JojaContractMessages
    {
        public const string RequestSync = "JojaContractRequestSync";
        public const string SyncState = "JojaContractSyncState";
        public const string ClaimRequest = "JojaContractClaimRequest";
        public const string ClaimResult = "JojaContractClaimResult";
        public const string DeliverReward = "JojaContractDeliverReward";
        public const string ConsumeOffering = "JojaContractConsumeOffering";
        public const string ClaimAck = "JojaContractClaimAck";
    }

    public sealed class JojaContractAckPayload
    {
        public string ReceiptId { get; set; } = string.Empty;
        public string StepId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string MessageKey { get; set; } = string.Empty;
    }

    public sealed class JojaContractClaimPayload
    {
        public string StepId { get; set; } = string.Empty;
        public bool IsGrandReward { get; set; }
    }

    public sealed class JojaContractSyncPayload
    {
        public JojaContractRecord Record { get; set; } = new();
        public List<string> CompletedProjects { get; set; } = new();
    }

    public sealed class JojaContractResultPayload
    {
        public bool Success { get; set; }
        public string StepId { get; set; } = string.Empty;
        public string MessageKey { get; set; } = string.Empty;
    }
}
