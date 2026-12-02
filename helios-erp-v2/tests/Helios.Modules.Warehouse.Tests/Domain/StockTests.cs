using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Bestand (Entwurf «Lager» 3.2, R-L22, R-L23).</summary>
public sealed class StockBalanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Mehr_als_den_Bestand_auslagern_wird_abgelehnt_nicht_gekuerzt_F_L02()
    {
        var balance = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 5m, Now);

        var remove = () => balance.Remove(7m);
        var exception = remove.Should().Throw<BusinessRuleViolationException>().Which;
        exception.Rule.Should().Be(WarehouseRuleNames.StockInsufficient);
        exception.Message.Should().Contain("nur 5");
        balance.Quantity.Should().Be(5m, "im Original wurde die Überbuchung still auf den Bestand gekürzt");
    }

    [Fact]
    public void Leer_erst_bei_null_nicht_schon_unter_eins_F_L05()
    {
        var balance = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 1.5m, Now);

        balance.Remove(1m);
        balance.Quantity.Should().Be(0.5m);
        balance.IsEmpty.Should().BeFalse("im Original galt ein Bestand unter 1 als leer");

        balance.Remove(0.5m);
        balance.IsEmpty.Should().BeTrue();
    }

    public static TheoryData<decimal> InvalidQuantities => new() { 0m, -1m, 0.005m };

    [Theory]
    [MemberData(nameof(InvalidQuantities))]
    public void Menge_ist_groesser_null_mit_zwei_Nachkommastellen(decimal quantity)
    {
        var open = () => StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), quantity, Now);
        open.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.StockQuantityInvalid);
    }

    [Fact]
    public void Einlagern_erhoeht_und_haelt_Bestand_seit()
    {
        var balance = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 2m, Now, legacyDetailId: 44);
        balance.Add(3.25m);

        balance.Quantity.Should().Be(5.25m);
        balance.StoredSince.Should().Be(Now);
        balance.LegacyDetailId.Should().Be(44);
    }
}

/// <summary>Lagerbewegung (Entwurf «Lager» 3.3, 3.6; Gesamtplan G-W11).</summary>
public sealed class StockMovementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 30, 0, TimeSpan.FromHours(1));
    private static readonly DateOnly Day = new(2026, 12, 2);

    private static StockMovementDraft Draft(
        StockMovementKind kind,
        StorageLocationId? from,
        StorageLocationId? to,
        decimal quantity = 2m,
        StockMovementOrigin origin = StockMovementOrigin.Mask,
        string text = "Artikel einlagern: 02.12.2026 09:30:00, Anna",
        bool needsOrderSync = false) =>
        new(
            Guid.NewGuid(),
            1,
            kind,
            Guid.NewGuid(),
            quantity,
            from,
            from is null ? "" : "Lager Nord/EG/R1/F1",
            to,
            to is null ? "" : "Lager Nord/EG/R1/F1/C-1",
            Day,
            Guid.NewGuid(),
            null,
            null,
            null,
            null,
            false,
            origin,
            null,
            text,
            needsOrderSync);

    [Fact]
    public void Ort_und_Pfad_auch_fuer_Container_F_L16()
    {
        var container = StorageLocationId.New();
        var movement = StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Inbound, null, container), Now);

        movement.ToLocationId.Should().Be(container, "im Original standen Buchungen auf Container ohne Ort im Journal");
        movement.ToPath.Should().Be("Lager Nord/EG/R1/F1/C-1");
        movement.FromPath.Should().BeEmpty();
        movement.BookedAt.Should().Be(Now);
        movement.OrderSync.Should().Be(SyncState.None);
    }

    [Fact]
    public void Orte_passen_zur_Art()
    {
        var a = StorageLocationId.New();
        var b = StorageLocationId.New();

        StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Transfer, a, b), Now).Kind.Should().Be(StockMovementKind.Transfer);

        foreach (var draft in new[]
        {
            Draft(StockMovementKind.Inbound, a, b),
            Draft(StockMovementKind.Outbound, null, b),
            Draft(StockMovementKind.Transfer, a, a),
            Draft(StockMovementKind.Transfer, a, null),
        })
        {
            var record = () => StockMovement.Record(StockMovementId.New(), draft, Now);
            record.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementLocationInvalid);
        }
    }

    [Fact]
    public void Negative_Menge_nur_aus_der_Uebernahme_G_W11()
    {
        var bin = StorageLocationId.New();
        var record = () => StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Inbound, null, bin, quantity: -1m), Now);
        record.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementQuantityInvalid);

        var imported = StockMovement.Record(
            StockMovementId.New(),
            Draft(StockMovementKind.Inbound, null, null, quantity: -1m, origin: StockMovementOrigin.Migration, text: ""),
            Now,
            legacyId: 9001,
            bookedByName: "M. Muster");
        imported.Quantity.Should().Be(-1m);
        imported.LegacyId.Should().Be(9001);
        imported.BookedByName.Should().Be("M. Muster");
    }

    [Fact]
    public void Menge_0_nur_aus_der_Uebernahme_eine_solche_Zeile_bricht_sie_nicht_ab()
    {
        var bin = StorageLocationId.New();
        var record = () => StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Inbound, null, bin, quantity: 0m), Now);
        record.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementQuantityInvalid);

        var imported = StockMovement.Record(
            StockMovementId.New(),
            Draft(StockMovementKind.Outbound, bin, null, quantity: 0m, origin: StockMovementOrigin.Migration, text: ""),
            Now,
            legacyId: 9002);
        imported.Quantity.Should().Be(0m, "das Journal des Originals wird ohne Lücke übernommen");
        imported.LegacyId.Should().Be(9002);

        var tooFine = () => StockMovement.Record(
            StockMovementId.New(),
            Draft(StockMovementKind.Inbound, null, bin, quantity: 0.005m, origin: StockMovementOrigin.Migration, text: ""),
            Now);
        tooFine.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementQuantityInvalid);
    }

    [Fact]
    public void Beschreibung_ist_Pflicht()
    {
        var record = () => StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Inbound, null, StorageLocationId.New(), text: "  "), Now);
        record.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementTextInvalid);
    }

    [Fact]
    public void Nachmeldung_nur_aus_offen_3_6()
    {
        var movement = StockMovement.Record(
            StockMovementId.New(),
            Draft(StockMovementKind.Outbound, StorageLocationId.New(), null, needsOrderSync: true),
            Now);
        movement.OrderSync.Should().Be(SyncState.Pending);

        movement.MarkOrderSync(SyncState.Rejected, "order.position.invoiced");
        movement.OrderSync.Should().Be(SyncState.Rejected);
        movement.SyncNote.Should().Be("order.position.invoiced");

        var again = () => movement.MarkOrderSync(SyncState.Done);
        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.MovementSyncNotPending);

        var withoutOrder = StockMovement.Record(StockMovementId.New(), Draft(StockMovementKind.Inbound, null, StorageLocationId.New()), Now);
        var mark = () => withoutOrder.MarkOrderSync(SyncState.Done);
        mark.Should().Throw<BusinessRuleViolationException>();
    }
}
