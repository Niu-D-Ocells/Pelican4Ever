using Pelican4Ever.Core.Server;
using Xunit;

namespace Pelican4Ever.Tests;

/// <summary>Ningún menú retiene el cambio de día de un host desatendido (TASK-2712).</summary>
public class RolloverStallBreakerTests
{
    private const int DelayMs = 5_000;

    private static RolloverStallObservation Menu(
        long nowMs, int id = 1, bool eligible = true, bool saving = false, bool levelUp = false,
        bool shipping = false, bool accepts = false)
        => new()
        {
            Eligible = eligible,
            IsSaving = saving,
            MenuInstanceId = id,
            IsInformationalLevelUp = levelUp,
            IsShippingMenu = shipping,
            ShippingAcceptsInput = accepts,
            MonotonicNowMs = nowMs
        };

    [Fact]
    public void InformationalLevelUp_IsClosedAfterShortDelay()
    {
        var breaker = new RolloverStallBreaker();
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(0, levelUp: true), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(4_999, levelUp: true), DelayMs));
        Assert.Equal(RolloverStallAction.ExitMenu, breaker.Observe(Menu(5_000, levelUp: true), DelayMs));

        // La siguiente subida de nivel es otro menú, con su propio plazo.
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(5_016, id: 2, levelUp: true), DelayMs));
        Assert.Equal(RolloverStallAction.ExitMenu, breaker.Observe(Menu(10_016, id: 2, levelUp: true), DelayMs));
    }

    [Fact]
    public void UnknownMenu_IsClosedAfterOneMinute_AndRetried()
    {
        var breaker = new RolloverStallBreaker();
        breaker.Observe(Menu(0), DelayMs);
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(59_999), DelayMs));
        Assert.Equal(RolloverStallAction.ExitMenu, breaker.Observe(Menu(60_000), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(60_016), DelayMs));
        Assert.Equal(RolloverStallAction.ExitMenu, breaker.Observe(Menu(120_000), DelayMs));
    }

    [Fact]
    public void ShippingMenu_IsConfirmedAgainOnlyWhileItAcceptsInput()
    {
        var breaker = new RolloverStallBreaker();
        breaker.Observe(Menu(0, shipping: true), DelayMs);
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(200_000, shipping: true), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(259_999, shipping: true, accepts: true), DelayMs));
        Assert.Equal(RolloverStallAction.ConfirmShipping, breaker.Observe(Menu(260_000, shipping: true, accepts: true), DelayMs));
    }

    [Fact]
    public void SavingOrIneligibleHost_IsNeverTouched()
    {
        var breaker = new RolloverStallBreaker();
        breaker.Observe(Menu(0, saving: true), DelayMs);
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(600_000, saving: true), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(600_016, eligible: false), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(900_000, eligible: false), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(900_016, id: 0), DelayMs));

        // Tras un guardado, el plazo empieza de cero.
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(900_032), DelayMs));
        Assert.Equal(RolloverStallAction.None, breaker.Observe(Menu(960_031), DelayMs));
        Assert.Equal(RolloverStallAction.ExitMenu, breaker.Observe(Menu(960_032), DelayMs));
    }
}
