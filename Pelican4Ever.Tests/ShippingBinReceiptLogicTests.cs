using System.Collections.Generic;
using Pelican4Ever.Core.Admin;
using Xunit;

namespace Pelican4Ever.Tests;

public class ShippingBinReceiptLogicTests
{
    private static ShippingBinReceiptLine Line(string id, string name, int stack, int unitPrice, int quality = 0) =>
        new() { QualifiedItemId = id, DisplayName = name, Stack = stack, UnitPrice = unitPrice, Quality = quality };

    [Fact]
    public void BuildReceipt_AggregatesStacksAndTotals()
    {
        ShippingBinReceipt? receipt = ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusPaid, new[]
        {
            Line("(O)267", "Flounder", 1, 100),
            Line("(O)152", "Seaweed", 4, 20),
            Line("(O)152", "Seaweed", 2, 20),
            Line("(O)152", "Seaweed", 1, 25, quality: 1),
            Line("(O)388", "Wood", 0, 2),
        });

        Assert.NotNull(receipt);
        Assert.Equal(7, receipt!.PlayerId);
        Assert.Equal(49, receipt.GameDay);
        Assert.Equal(3, receipt.Lines.Count);
        Assert.Equal(100 + 6 * 20 + 25, receipt.TotalGold);
        Assert.False(receipt.Delivered);
    }

    [Fact]
    public void BuildReceipt_EmptyBinHasNoReceipt()
    {
        Assert.Null(ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusPaid,
            new List<ShippingBinReceiptLine>()));
    }

    [Fact]
    public void Upsert_PaidReceiptIsNeverDowngradedToLost()
    {
        var store = new ShippingBinReceiptStore();
        ShippingBinReceipt paid = ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusPaid,
            new[] { Line("(O)267", "Flounder", 1, 100) })!;
        ShippingBinReceipt lost = ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusLost,
            new[] { Line("(O)267", "Flounder", 1, 100) })!;

        Assert.True(ShippingBinReceiptLogic.Upsert(store, paid));
        // La copia de cajones de ese día descartada al recargar no es una pérdida si ya hubo cobro (#86).
        Assert.False(ShippingBinReceiptLogic.Upsert(store, lost));
        Assert.Single(store.Receipts);
        Assert.Equal(ShippingBinReceipt.StatusPaid, store.Receipts[0].Status);
    }

    [Fact]
    public void Upsert_LostReceiptIsReplacedByPaidOne()
    {
        var store = new ShippingBinReceiptStore();
        Assert.True(ShippingBinReceiptLogic.Upsert(store,
            ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusLost,
                new[] { Line("(O)267", "Flounder", 1, 100) })!));
        Assert.True(ShippingBinReceiptLogic.Upsert(store,
            ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusPaid,
                new[] { Line("(O)267", "Flounder", 1, 100) })!));
        Assert.Single(store.Receipts);
        Assert.Equal(ShippingBinReceipt.StatusPaid, store.Receipts[0].Status);
    }

    [Fact]
    public void PendingFor_OnlyUndeliveredOfThatPlayerOldestFirst()
    {
        var store = new ShippingBinReceiptStore();
        ShippingBinReceiptLogic.Upsert(store, ShippingBinReceiptLogic.BuildReceipt(7, 50,
            ShippingBinReceipt.StatusPaid, new[] { Line("(O)267", "Flounder", 1, 100) })!);
        ShippingBinReceiptLogic.Upsert(store, ShippingBinReceiptLogic.BuildReceipt(7, 49,
            ShippingBinReceipt.StatusLost, new[] { Line("(O)152", "Seaweed", 6, 20) })!);
        ShippingBinReceiptLogic.Upsert(store, ShippingBinReceiptLogic.BuildReceipt(8, 49,
            ShippingBinReceipt.StatusPaid, new[] { Line("(O)152", "Seaweed", 1, 20) })!);
        store.Receipts[0].Delivered = true;

        IReadOnlyList<ShippingBinReceipt> pending = ShippingBinReceiptLogic.PendingFor(store, 7);
        Assert.Single(pending);
        Assert.Equal(49, pending[0].GameDay);
        Assert.Equal(ShippingBinReceipt.StatusLost, pending[0].Status);
    }

    [Fact]
    public void Prune_KeepsUndeliveredForever()
    {
        var store = new ShippingBinReceiptStore();
        ShippingBinReceiptLogic.Upsert(store, ShippingBinReceiptLogic.BuildReceipt(7, 10,
            ShippingBinReceipt.StatusPaid, new[] { Line("(O)267", "Flounder", 1, 100) })!);
        ShippingBinReceiptLogic.Upsert(store, ShippingBinReceiptLogic.BuildReceipt(7, 11,
            ShippingBinReceipt.StatusPaid, new[] { Line("(O)267", "Flounder", 1, 100) })!);
        store.Receipts[0].Delivered = true;

        Assert.Equal(1, ShippingBinReceiptLogic.Prune(store, currentGameDay: 100));
        Assert.Single(store.Receipts);
        Assert.Equal(11, store.Receipts[0].GameDay);
    }

    [Fact]
    public void Format_PaidAndLostUseTheirTemplates()
    {
        ShippingBinReceipt paid = ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusPaid,
            new[] { Line("(O)267", "Flounder", 1, 100), Line("(O)152", "Seaweed", 6, 20) })!;
        string text = ShippingBinReceiptLogic.Format(paid,
            "día {{day}}: {{lines}}. Total {{total}}g",
            "perdido día {{day}}: {{lines}}. Total {{total}}g",
            "{{item}} x{{count}}: {{gold}}g",
            "+{{count}} más");
        Assert.Equal("día 49: Seaweed x6: 120g; Flounder x1: 100g. Total 220g", text);

        ShippingBinReceipt lost = ShippingBinReceiptLogic.BuildReceipt(7, 49, ShippingBinReceipt.StatusLost,
            new[] { Line("(O)267", "Flounder", 1, 100) })!;
        Assert.StartsWith("perdido día 49:", ShippingBinReceiptLogic.Format(lost,
            "día {{day}}: {{lines}}. Total {{total}}g",
            "perdido día {{day}}: {{lines}}. Total {{total}}g",
            "{{item}} x{{count}}: {{gold}}g",
            "+{{count}} más"));
    }
}
