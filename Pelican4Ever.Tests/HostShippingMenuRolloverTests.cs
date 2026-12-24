using Pelican4Ever.Core.Server;
using Xunit;

namespace Pelican4Ever.Tests;

/// <summary>
/// Incidencias del 18 y del 24-dic-2026 (TASK-2709): el resumen de envíos quedó abierto durante el rollover porque
/// el fundido nativo que hay debajo ocultaba al guardia que el menú ya admitía entrada. Estas pruebas recorren la
/// cadena rastreador → decisión, que es donde estaba el fallo.
/// </summary>
public class HostShippingMenuRolloverTests
{
    private const int DelayMs = 5_000;
    private const int LeaseTimeoutMs = 20_000;

    private static HostEpisodeObservation Shipping(
        long nowMs,
        bool acceptsInput = true,
        bool fading = true,
        bool saving = false,
        bool relay = false,
        bool unauthorizedLease = false)
        => new()
        {
            Active = true,
            Source = HostEpisodeSource.MenuOnly,
            EventTypeName = "ShippingMenu",
            MenuInstanceId = 7,
            MenuKind = HostBlockingMenuKind.ShippingMenu,
            PhaseKey = "M:ShippingMenu:7:-1",
            WaitingForInput = acceptsInput,
            ShippingMenuAcceptsInput = acceptsInput,
            IsFading = fading,
            IsSaving = saving,
            OwnedByRelay = relay,
            HasActiveRenderLease = unauthorizedLease,
            IsRolloverBusy = true,
            Capability = HostAffectedCapability.Rollover,
            MonotonicNowMs = nowMs
        };

    /// <summary>Un tick del guardia: observa y, solo si el rastreador declara vencido el intento, decide.</summary>
    private static HostEventGuardActionKind Tick(
        HostEpisodeTracker tracker,
        HostEpisodeObservation observation,
        bool authorizedLease = false,
        bool peers = false,
        HostEventDisposition? disposition = null)
    {
        int delayMs = HostEventGuardLogic.ResolveAttemptDelayMs(
            DelayMs, observation.MenuKind, authorizedLease, LeaseTimeoutMs);
        HostEpisodeDiagnostic diagnostic = tracker.Observe(observation, delayMs);
        if (!diagnostic.AttemptDue)
            return HostEventGuardActionKind.None;

        var input = new HostEventGuardInput
        {
            IsMainPlayer = true,
            IsWorldReady = true,
            IsUnattendedHost = true,
            AutoResolveEnabled = true,
            AgentHostEnabled = true,
            IsRolloverBusy = true,
            IsAdvancingDay = true,
            HasConnectedPeers = peers,
            HasActiveRenderLease = authorizedLease,
            ActiveMenuKind = observation.MenuKind,
            CanShippingMenuReceiveInput = observation.ShippingMenuAcceptsInput,
            StuckTicks = (int)(diagnostic.ProgressAgeMs * 60 / 1000),
            DelayTicks = delayMs * 60 / 1000,
            HardEventTimeoutTicks = LeaseTimeoutMs * 60 / 1000,
            RenderLeaseVanillaEventTimeoutTicks = LeaseTimeoutMs * 60 / 1000
        };
        HostEventGuardDecision decision = disposition is { } d
            ? HostEventGuardLogic.DecideWithDisposition(input, d)
            : HostEventGuardLogic.Decide(input);
        if (decision.Action == HostEventGuardActionKind.None)
            tracker.MarkProtected();
        else
            tracker.MarkAttemptIssued();
        return decision.Action;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ShippingMenuUnderNativeFade_IsConfirmedExactlyOnce_TASK2709(bool peers, bool headless)
    {
        HostEventDisposition? disposition = headless ? HostEventDisposition.ConfirmShipping : null;
        var tracker = new HostEpisodeTracker();

        // Durante la animación de entrada el menú no admite pulsaciones.
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(0, acceptsInput: false), peers: peers, disposition: disposition));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(3_500), peers: peers, disposition: disposition));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(8_499), peers: peers, disposition: disposition));

        Assert.Equal(HostEventGuardActionKind.ConfirmShippingMenu, Tick(tracker, Shipping(8_500), peers: peers, disposition: disposition));

        // Ya confirmado: ni se repite mientras el menú sigue igual ni durante el cierre y el guardado.
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(20_000), peers: peers, disposition: disposition));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(21_000, acceptsInput: false), peers: peers, disposition: disposition));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(60_000, acceptsInput: false), peers: peers, disposition: disposition));
    }

    [Fact]
    public void ShippingMenuAcceptingInput_IsInputWaitDespiteFade_TASK2709()
    {
        var tracker = new HostEpisodeTracker();
        tracker.Observe(Shipping(0), DelayMs);
        HostEpisodeDiagnostic diagnostic = tracker.Observe(Shipping(DelayMs), DelayMs);

        Assert.Equal(HostEpisodeWaitKind.InputWait, diagnostic.WaitKind);
        Assert.True(diagnostic.AttemptDue);
        Assert.False(diagnostic.Escalated);
    }

    [Fact]
    public void ShippingMenuNotAcceptingInput_StaysInFadeAndEscalatesAfterLongDeadline_TASK2709()
    {
        var tracker = new HostEpisodeTracker();
        tracker.Observe(Shipping(0, acceptsInput: false), DelayMs);

        HostEpisodeDiagnostic before = tracker.Observe(
            Shipping(HostEpisodeTracker.DefaultFadeEscalationMs - 1, acceptsInput: false), DelayMs);
        Assert.Equal(HostEpisodeWaitKind.Fade, before.WaitKind);
        Assert.Equal(HostEpisodeStatus.Waiting, before.Status);
        Assert.False(before.Escalated);

        HostEpisodeDiagnostic after = tracker.Observe(
            Shipping(HostEpisodeTracker.DefaultFadeEscalationMs, acceptsInput: false), DelayMs);
        Assert.True(after.Escalated);
        Assert.False(after.AttemptDue);
        Assert.Equal(HostEpisodeStatus.Diagnosed, after.Status);
    }

    [Theory]
    [InlineData(true, false, HostEpisodeWaitKind.Fade)]
    [InlineData(false, true, HostEpisodeWaitKind.Animation)]
    public void StalledFadeOrAnimationWithoutMenu_EscalatesWithoutActing_TASK2709(
        bool fading, bool animating, HostEpisodeWaitKind expected)
    {
        HostEpisodeObservation Stalled(long nowMs) => new()
        {
            Active = true,
            Source = HostEpisodeSource.CurrentEvent,
            EventTypeName = "Event",
            EventId = "1",
            PhaseKey = "E:1",
            IsFading = fading,
            IsAnimating = animating,
            MonotonicNowMs = nowMs
        };
        var tracker = new HostEpisodeTracker();
        tracker.Observe(Stalled(0), DelayMs, fadeEscalationMs: 60_000);
        Assert.False(tracker.Observe(Stalled(59_999), DelayMs, fadeEscalationMs: 60_000).Escalated);

        HostEpisodeDiagnostic diagnostic = tracker.Observe(Stalled(60_000), DelayMs, fadeEscalationMs: 60_000);
        Assert.Equal(expected, diagnostic.WaitKind);
        Assert.True(diagnostic.Escalated);
        Assert.False(diagnostic.AttemptDue);
    }

    [Fact]
    public void SavingRelayAndUnauthorizedLease_KeepPrecedenceOverShippingInput_TASK2709()
    {
        Assert.Equal(HostEpisodeWaitKind.Saving, new HostEpisodeTracker().Observe(Shipping(0, saving: true), DelayMs).WaitKind);
        Assert.Equal(HostEpisodeWaitKind.ExternalOwner, new HostEpisodeTracker().Observe(Shipping(0, relay: true), DelayMs).WaitKind);
        Assert.Equal(HostEpisodeWaitKind.RenderLease, new HostEpisodeTracker().Observe(Shipping(0, unauthorizedLease: true), DelayMs).WaitKind);
    }

    [Fact]
    public void AuthorizedRenderLease_WaitsLongDeadlineInsteadOfGivingUp_TASK2709()
    {
        var tracker = new HostEpisodeTracker();
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(0), authorizedLease: true));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(DelayMs), authorizedLease: true));
        Assert.Equal(HostEventGuardActionKind.ConfirmShippingMenu, Tick(tracker, Shipping(LeaseTimeoutMs), authorizedLease: true));

        // Si el préstamo termina antes, vuelve a regir el plazo corto.
        tracker = new HostEpisodeTracker();
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(0), authorizedLease: true));
        Assert.Equal(HostEventGuardActionKind.None, Tick(tracker, Shipping(6_000), authorizedLease: true));
        Assert.Equal(HostEventGuardActionKind.ConfirmShippingMenu, Tick(tracker, Shipping(6_100)));
    }
}
