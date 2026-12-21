using System.Collections.Generic;
using Pelican4Ever.Core.Quests;

namespace Pelican4Ever.Models
{
    public static class JunimoEchoMessages
    {
        public const string RequestSync = "JunimoEchoRequestSync";
        public const string SyncState = "JunimoEchoSyncState";
        public const string ClaimRequest = "JunimoEchoClaimRequest";
        public const string ClaimResult = "JunimoEchoClaimResult";
        public const string DeliverReward = "JunimoEchoDeliverReward";
        public const string ConsumeOffering = "JunimoEchoConsumeOffering";
        public const string ClaimAck = "JunimoEchoClaimAck";
    }

    public sealed class JunimoEchoAckPayload
    {
        public string ReceiptId { get; set; } = string.Empty;
        public string StepId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string MessageKey { get; set; } = string.Empty;
    }

    public sealed class JunimoEchoClaimPayload
    {
        public string StepId { get; set; } = string.Empty;
        public bool IsGrandReward { get; set; }
    }

    public sealed class JunimoEchoSyncPayload
    {
        public JunimoEchoRecord Record { get; set; } = new();
        public List<string> CompletedRooms { get; set; } = new();
    }

    public sealed class JunimoEchoResultPayload
    {
        public bool Success { get; set; }
        public string StepId { get; set; } = string.Empty;
        public string MessageKey { get; set; } = string.Empty;
    }
}
