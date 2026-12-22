using System.Collections.Generic;

namespace Pelican4Ever.Models
{
    public static class MuseumMessages
    {
        public const string RequestSync = "MuseumRequestSync";
        public const string SyncState = "MuseumSyncState";
        public const string DonateRequest = "MuseumDonateRequest";
        public const string ConsumeItem = "MuseumConsumeItem";
        public const string DonateAck = "MuseumDonateAck";
        public const string DonateResult = "MuseumDonateResult";
        public const string RecordPlaced = "MuseumRecordPlaced";
    }

    public sealed class MuseumSyncPayload
    {
        public List<string> PersonalDonations { get; set; } = new();
    }

    public sealed class MuseumDonateRequestPayload
    {
        public string ItemId { get; set; } = string.Empty;
    }

    public sealed class MuseumConsumePayload
    {
        public string ReceiptId { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
    }

    public sealed class MuseumDonateAckPayload
    {
        public string ReceiptId { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string MessageKey { get; set; } = string.Empty;
    }

    public sealed class MuseumDonateResultPayload
    {
        public bool Success { get; set; }
        public string ItemId { get; set; } = string.Empty;
        public string MessageKey { get; set; } = string.Empty;
        public bool UnlockedRustyKey { get; set; }
        public bool CompletedAll { get; set; }
    }
}
