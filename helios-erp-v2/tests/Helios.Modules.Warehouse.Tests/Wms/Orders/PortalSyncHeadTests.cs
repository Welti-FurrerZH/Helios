using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Paket WAK (Nachzug W6b, «Kopfänderungen»): Speichert die Maske «Auftrag» einen geänderten Kopf, führt der Befehl
/// <see cref="SyncWmsPortalOrderHead"/> die Portaldaten nach (Titel, Datum, Referenz, Kontakt, Kostenstelle). Ausführung,
/// Beschreibung, Adressen, Bemerkungen und Status bleiben. Erfundene Werte.
/// </summary>
public sealed class PortalSyncHeadTests
{
    private static readonly WmsPortalOrderHead Head = new(
        "Leihgabe Beispiel", new DateOnly(2026, 12, 18), "PO-9", "Beispiel Bea", "044 111 11 11", "078 111 11 11", "bea@example.test", "KST 0815");

    private static (PortalIntakeTestKit Kit, WmsOrderPortalData Data) WithPortalData(string costCenter = "KST 4711")
    {
        var kit = new PortalIntakeTestKit();
        var data = WmsOrderPortalData.Create(
            Guid.NewGuid(), WmsOrderTestKit.OrderId, WmsOrderTestKit.TaskId, WmsClientId.From(WmsOrderTestKit.ClientId), 2_612_345, 1,
            WmsPortalOrderMapping.Header(PortalIntakeTestKit.Input(status: WmsPortalOrderStatuses.Reservation, costCenter: costCenter), WmsPortalOrderStatuses.Reservation));
        kit.PortalData.Add(data);
        return (kit, data);
    }

    private static SyncWmsPortalOrderHeadHandler Handler(PortalIntakeTestKit kit, bool signedIn = true) =>
        new(kit.PortalData, signedIn ? new WmsOrderTestUser(Guid.NewGuid()) : Substitute.For<ICurrentUser>());

    [Fact]
    public async Task Kopf_des_Auftrags_fuehrt_die_Portaldaten_nach_der_Rest_bleibt()
    {
        var (kit, data) = WithPortalData();
        var description = data.Description;
        var addresses = data.AddressesJson;

        var result = await Handler(kit).Handle(new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        (data.Title, data.OrderDate, data.CustomerReference).Should().Be(("Leihgabe Beispiel", new DateOnly(2026, 12, 18), "PO-9"));
        (data.ContactPerson, data.ContactPhone, data.ContactMobile, data.ContactEmail, data.CostCenter)
            .Should().Be(("Beispiel Bea", "044 111 11 11", "078 111 11 11", "bea@example.test", "KST 0815"));
        data.Remarks.Should().Be("Bitte klingeln\nHintereingang", "die Bemerkungen führt nur das Portal");
        data.RequestedStatus.Should().Be(WmsPortalOrderStatuses.Reservation, "der gewünschte Status bleibt");
        data.Description.Should().Be(description);
        data.AddressesJson.Should().Be(addresses);
        data.ExecutionDate.Should().Be(new DateOnly(2026, 12, 21));
    }

    [Fact]
    public async Task Auftrag_ohne_Portaldaten_bleibt_ohne_Fehler_unberuehrt()
    {
        var (kit, data) = WithPortalData();

        var result = await Handler(kit).Handle(new SyncWmsPortalOrderHead(Guid.NewGuid(), Head), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.PortalData.Rows.Should().ContainSingle();
        data.ContactPerson.Should().Be("Muster Max");
    }

    [Fact]
    public async Task Werte_des_Auftrags_werden_auf_die_Spalten_der_Portaldaten_gekuerzt()
    {
        var (kit, data) = WithPortalData();
        var longContact = new string('M', 255);
        var longTitle = new string('T', 500);

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head with { Title = longTitle, ContactPerson = "  " + longContact, CustomerReference = " PO-9 " }),
            CancellationToken.None);

        data.ContactPerson.Should().HaveLength(WmsPortalOrderLimits.ShortTextMaxLength);
        data.Title.Should().HaveLength(WmsValues.NameMaxLength);
        data.CustomerReference.Should().Be("PO-9");
    }

    /// <summary>
    /// Nachprüfung WAK Punkt 4: Das Portal führt die Kostenstelle mit bis 200 Zeichen, der Auftrag mit 50. Ändert die Maske
    /// nur den Titel, bleibt die lange Kostenstelle der Portaldaten.
    /// </summary>
    [Fact]
    public async Task Unveraendertes_Feld_behaelt_den_laengeren_Wert_des_Portals()
    {
        var longCostCenter = "KST " + new string('7', 150);
        var (kit, data) = WithPortalData(longCostCenter);
        var inOrder = Head with { CostCenter = longCostCenter[..50], ContactPerson = "Muster Max" };

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, inOrder with { Title = "Neuer Titel" }, inOrder),
            CancellationToken.None);

        data.Title.Should().Be("Neuer Titel");
        data.CostCenter.Should().Be(longCostCenter);
        data.ContactPerson.Should().Be("Muster Max");
    }

    [Fact]
    public async Task In_der_Maske_geaendertes_Feld_gilt_auch_wenn_es_kuerzer_ist()
    {
        var (kit, data) = WithPortalData("KST 4711 Nord");
        var previous = Head with { CostCenter = "KST 4711 Nord" };

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, previous with { CostCenter = "KST 4711" }, previous),
            CancellationToken.None);

        data.CostCenter.Should().Be("KST 4711", "in der Maske bewusst gekürzt");
    }

    /// <summary>
    /// Abgleich N2K: Ein übernommener Auftrag (Paket WUP, mit <c>--create-missing</c> angelegt) führt Kontakt und Kostenstelle
    /// leer, die Portaldaten tragen sie aus dem alten WMS. Ändert die Maske nur den Titel, bleiben sie im Portal.
    /// </summary>
    [Fact]
    public async Task Unveraendertes_im_Auftrag_leeres_Feld_laesst_den_Wert_des_Portals()
    {
        var (kit, data) = WithPortalData("KST 4711");
        var inOrder = Head with { ContactPerson = string.Empty, ContactPhone = " ", ContactMobile = string.Empty, ContactEmail = string.Empty, CostCenter = string.Empty };

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, inOrder with { Title = "Neuer Titel" }, inOrder),
            CancellationToken.None);

        data.Title.Should().Be("Neuer Titel");
        (data.ContactPerson, data.ContactPhone, data.ContactMobile, data.ContactEmail, data.CostCenter)
            .Should().Be(("Muster Max", "044 000 00 00", "079 000 00 00", "max@example.test", "KST 4711"));
    }

    [Fact]
    public async Task In_der_Maske_geleertes_Feld_leert_auch_das_Portal()
    {
        var (kit, data) = WithPortalData("KST 4711");
        var previous = Head with { CostCenter = "KST 4711" };

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, previous with { CostCenter = string.Empty }, previous),
            CancellationToken.None);

        data.CostCenter.Should().BeEmpty("in der Maske bewusst geleert");
    }

    [Fact]
    public async Task Unveraendertes_aber_abweichendes_Feld_gleicht_der_Auftrag_aus()
    {
        var (kit, data) = WithPortalData();

        await Handler(kit).Handle(
            new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head with { Title = "Neuer Titel" }, Head),
            CancellationToken.None);

        data.ContactPerson.Should().Be("Beispiel Bea", "die Portaldaten wichen ab (z. B. nach einem gescheiterten Speichern)");
        data.CostCenter.Should().Be("KST 0815");
    }

    [Fact]
    public async Task Ohne_Anmeldung_nichts()
    {
        var (kit, data) = WithPortalData();

        var result = await Handler(kit, signedIn: false).Handle(new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        data.ContactPerson.Should().Be("Muster Max");
    }

    [Fact]
    public void Pruefung_verlangt_Auftrag_Kopf_und_Datum()
    {
        var validator = new SyncWmsPortalOrderHeadValidator();

        validator.Validate(new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head)).IsValid.Should().BeTrue();
        validator.Validate(new SyncWmsPortalOrderHead(Guid.Empty, Head)).IsValid.Should().BeFalse();
        validator.Validate(new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, null!)).IsValid.Should().BeFalse();
        validator.Validate(new SyncWmsPortalOrderHead(WmsOrderTestKit.OrderId, Head with { OrderDate = default })).IsValid.Should().BeFalse();
    }
}
