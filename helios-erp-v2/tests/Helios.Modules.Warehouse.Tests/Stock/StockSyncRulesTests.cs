using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Stock;

/// <summary>
/// Versuchszähler der Nachmeldung an den Auftrag (Nachzug zu Lager-Welle W3): Regeln
/// <see cref="StockSyncRules"/> und Stand an der Bewegung.
/// </summary>
public sealed class StockSyncRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 15)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(4, 120)]
    [InlineData(7, 960)]
    [InlineData(8, 1440)]
    [InlineData(9, 1440)]
    [InlineData(1000, 1440)]
    public void Der_Abstand_verdoppelt_sich_ab_15_Minuten_bis_hoechstens_24_Stunden(int attempts, int minutes)
    {
        StockSyncRules.DelayAfter(attempts).Should().Be(TimeSpan.FromMinutes(minutes));
    }

    [Fact]
    public void Faellig_ist_eine_Bewegung_ohne_Fehlschlag_sofort_und_sonst_nach_dem_Abstand()
    {
        StockSyncRules.IsDue(0, null, Now).Should().BeTrue();
        StockSyncRules.IsDue(0, Now, Now).Should().BeTrue("ohne Fehlschlag zählt kein Zeitpunkt");
        StockSyncRules.IsDue(1, Now.AddMinutes(-14), Now).Should().BeFalse();
        StockSyncRules.IsDue(1, Now.AddMinutes(-15), Now).Should().BeTrue();
        StockSyncRules.IsDue(2, Now.AddMinutes(-29), Now).Should().BeFalse();
        StockSyncRules.IsDue(2, Now.AddMinutes(-30), Now).Should().BeTrue();
        StockSyncRules.IsDue(3, null, Now).Should().BeTrue("ohne Zeitpunkt lässt sich kein Abstand messen");
        StockSyncRules.DueBefore(3, Now).Should().Be(Now.AddHours(-1));
    }

    [Fact]
    public void Nach_der_festen_Zahl_Versuche_bleibt_die_Bewegung_stehen()
    {
        StockSyncRules.MaxAttempts.Should().Be(10);
        StockSyncRules.IsStalled(StockSyncRules.MaxAttempts - 1).Should().BeFalse();
        StockSyncRules.IsStalled(StockSyncRules.MaxAttempts).Should().BeTrue();
        StockSyncRules.IsDue(StockSyncRules.MaxAttempts, Now.AddYears(-1), Now).Should().BeFalse("stehen geblieben ist nie fällig");
        StockSyncRules.IsDue(StockSyncRules.MaxAttempts - 1, Now.AddDays(-1), Now).Should().BeTrue();
    }

    [Fact]
    public void Ein_Fehlschlag_zaehlt_hoch_und_haelt_den_Zeitpunkt_fest()
    {
        var movement = Movement(needsOrderSync: true);
        movement.SyncAttempts.Should().Be(0);
        movement.LastSyncAttemptAt.Should().BeNull();

        movement.RecordSyncFailure(Now);
        movement.RecordSyncFailure(Now.AddMinutes(15));

        movement.SyncAttempts.Should().Be(2);
        movement.LastSyncAttemptAt.Should().Be(Now.AddMinutes(15));
        movement.OrderSync.Should().Be(SyncState.Pending);
    }

    [Fact]
    public void Der_Zaehler_steigt_nicht_ueber_die_feste_Zahl_der_Zeitpunkt_folgt_weiter()
    {
        var movement = Movement(needsOrderSync: true);
        for (var attempt = 0; attempt < StockSyncRules.MaxAttempts + 3; attempt++)
        {
            movement.RecordSyncFailure(Now.AddHours(attempt));
        }

        movement.SyncAttempts.Should().Be(StockSyncRules.MaxAttempts);
        movement.LastSyncAttemptAt.Should().Be(Now.AddHours(StockSyncRules.MaxAttempts + 2));
        StockSyncRules.IsStalled(movement.SyncAttempts).Should().BeTrue();

        // Von Hand gelingt die Meldung auch danach noch.
        movement.MarkOrderSync(SyncState.Done);
        movement.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public void Ein_Fehlschlag_gilt_nur_fuer_eine_offene_Nachmeldung()
    {
        var none = Movement(needsOrderSync: false);
        var done = Movement(needsOrderSync: true);
        done.MarkOrderSync(SyncState.Done);

        foreach (var movement in new[] { none, done })
        {
            var record = () => movement.RecordSyncFailure(Now);
            record.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementSyncNotPending);
            movement.SyncAttempts.Should().Be(0);
            movement.LastSyncAttemptAt.Should().BeNull();
        }
    }

    [Fact]
    public void Der_Grund_eines_Fehlschlags_steht_als_kurzer_Code_an_der_Bewegung()
    {
        var movement = Movement(needsOrderSync: true);

        movement.RecordSyncFailure(Now, "order.warehouse.price_missing");
        movement.SyncNote.Should().Be("order.warehouse.price_missing");

        // Ohne bekannten Grund bleibt der bisherige stehen; der Zähler steigt trotzdem.
        movement.RecordSyncFailure(Now.AddMinutes(15));
        movement.RecordSyncFailure(Now.AddMinutes(45), "  ");
        movement.SyncAttempts.Should().Be(3);
        movement.SyncNote.Should().Be("order.warehouse.price_missing");

        movement.RecordSyncFailure(Now.AddHours(2), "integration.item_catalog.unavailable");
        movement.SyncNote.Should().Be("integration.item_catalog.unavailable");

        // Mit dem Erfolg verschwindet der Grund, mit der Ablehnung ersetzt ihn die Regel.
        var rejected = Movement(needsOrderSync: true);
        rejected.RecordSyncFailure(Now, "unexpected.InvalidOperationException");
        rejected.MarkOrderSync(SyncState.Rejected, "order.warehouse.position_closed");
        rejected.SyncNote.Should().Be("order.warehouse.position_closed");
        movement.MarkOrderSync(SyncState.Done);
        movement.SyncNote.Should().BeEmpty();
    }

    [Fact]
    public void Ein_Verdacht_haelt_den_Grund_fest_ohne_zu_zaehlen()
    {
        var movement = Movement(needsOrderSync: true);
        movement.RecordSyncFailure(Now, "integration.item_catalog.unavailable");

        movement.NoteSyncSuspicion(StockSyncRules.UnexpectedReason("TimeoutException"));

        movement.SyncAttempts.Should().Be(1);
        movement.LastSyncAttemptAt.Should().Be(Now);
        movement.SyncNote.Should().Be("unexpected.TimeoutException");
        StockSyncRules.IsUnexpected(movement.SyncNote).Should().BeTrue();

        var done = Movement(needsOrderSync: true);
        done.MarkOrderSync(SyncState.Done);
        var note = () => done.NoteSyncSuspicion("unexpected.TimeoutException");
        note.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementSyncNotPending);
        done.SyncNote.Should().BeEmpty();
    }

    [Theory]
    [InlineData("order.warehouse.price_missing", "order.warehouse.price_missing")]
    [InlineData("helios.validation.failed", "helios.validation.failed")]
    [InlineData("Kunde Muster AG, Zürich: gesperrt!", "KundeMusterAGZrich:gesperrt")]
    [InlineData("Dictionary`2", "Dictionary2")]
    [InlineData("a\r\nb\tc <script>", "abcscript")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Der_Grund_besteht_nur_aus_Buchstaben_Ziffern_und_Trennzeichen(string? raw, string expected)
    {
        StockSyncRules.ReasonCode(raw).Should().Be(expected);
    }

    [Fact]
    public void Der_Grund_ist_begrenzt_und_ein_unerwarteter_traegt_den_Vorsatz()
    {
        StockSyncRules.ReasonCode(new string('a', 500)).Should().HaveLength(StockSyncRules.ReasonMaxLength);
        StockSyncRules.ReasonMaxLength.Should().BeLessThanOrEqualTo(WarehouseValues.SyncNoteMaxLength);

        StockSyncRules.UnexpectedReason("InvalidOperationException").Should().Be("unexpected.InvalidOperationException");
        StockSyncRules.UnexpectedReason("helios.technical.unexpected").Should().Be("unexpected.helios.technical.unexpected");
        StockSyncRules.UnexpectedReason(null).Should().Be("unexpected.error");
        StockSyncRules.UnexpectedReason(new string('x', 500)).Should().HaveLength(StockSyncRules.ReasonMaxLength).And.StartWith(StockSyncRules.UnexpectedPrefix);

        StockSyncRules.IsUnexpected("unexpected.TimeoutException").Should().BeTrue();
        StockSyncRules.IsUnexpected("order.warehouse.price_missing").Should().BeFalse();
        StockSyncRules.IsUnexpected("order.unexpected.rule").Should().BeFalse("nur als Vorsatz");
        StockSyncRules.IsUnexpected(string.Empty).Should().BeFalse();
        StockSyncRules.IsUnexpected(null).Should().BeFalse();
    }

    private static StockMovement Movement(bool needsOrderSync) =>
        StockMovement.Record(
            StockMovementId.New(),
            new StockMovementDraft(
                Guid.NewGuid(),
                1,
                StockMovementKind.Outbound,
                Guid.NewGuid(),
                1m,
                StorageLocationId.New(),
                "Lager 1/EG/R1/F1",
                null,
                string.Empty,
                new DateOnly(2026, 12, 8),
                null,
                null,
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                false,
                StockMovementOrigin.Mask,
                null,
                "Test",
                needsOrderSync),
            Now);
}
