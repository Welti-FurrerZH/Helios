using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Integration.Rental;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Business;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>
/// Nachzug K2 (Paket WAK): Kontakt und Kostenstelle eines Lagerauftrags stehen im Kopf des Auftrags wie im Original
/// (<c>usp_WMS_ORDE_SaveOrder.sql:405-410, :745-749</c>: <c>strContacPerson1</c>, <c>strContacTel1</c>,
/// <c>strContactMobile</c>, <c>strContactEMail</c>, Kostenstelle in <c>strContactFax</c>); ohne Angabe bleiben sie. Die Notiz
/// bleibt mit <c>null</c>, die Kontaktperson der Kundenadresse mit <c>KeepCustomerContact</c>. Erfundene Werte.
/// </summary>
public sealed class OrderWmsContactTests : OrderHandlerTestBase
{
    private static readonly Guid Anna = Guid.Parse("0a0a0000-0000-4000-8000-00000000a021");
    private static readonly Guid Branch = Guid.Parse("0b0b0000-0000-4000-8000-000000000014");
    private static readonly Guid Contact = Guid.Parse("0c0c0000-0000-4000-8000-0000000000c1");

    private readonly IReferenceOrderSync _sync = Substitute.For<IReferenceOrderSync>();

    private MemoryOrderWmsStore? _store;

    private MemoryOrderWmsStore Store => _store ??= new(Orders, Tasks, Positions, Addresses);

    private RentalItemCatalog Catalog { get; } = new();

    private RentalPriceSource Prices { get; } = new();

    private OrderRecalculator NewRecalculator() => new(Orders, Tasks, Positions, Totals, Rates, Pricing, Clock);

    private CreateWarehouseOrderHandler CreateHandler() =>
        new(Orders, Tasks, Positions, Addresses, Store, Numbers, Dossiers, Customers, Departments, Rates, Catalog, Prices, NewRecalculator(), OrderTestUser.SignedInOnly());

    private UpdateWarehouseOrderHandler UpdateHandler() =>
        new(Orders, Tasks, Positions, Addresses, Dossiers, Customers, Catalog, Prices, NewRecalculator(), _sync, OrderTestUser.SignedInOnly());

    private static WarehouseOrderInput WithContact(WarehouseOrderInput input, string costCenter = "KST 4711") =>
        input with
        {
            ContactPerson = "  Muster Max ",
            ContactPhone = "044 000 00 00",
            ContactMobile = "079 000 00 00",
            ContactEmail = "max@example.test",
            CostCenter = costCenter,
        };

    private async Task<OrderEntry> CreateAsync(WarehouseOrderInput input)
    {
        var customer = Customers.Add(addressId: Guid.NewGuid(), priceListId: Guid.NewGuid());
        var dossier = Dossiers.Add(customer.Id, Zurich, Branch, responsibles: new BusinessResponsibles(Anna, null, null));
        var result = await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), dossier.Id, input), default);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        return Orders.All.Single(order => order.Id.Value == result.Value.OrderId);
    }

    [Fact]
    public async Task Anlegen_schreibt_Kontakt_und_Kostenstelle_in_den_Kopf()
    {
        var order = await CreateAsync(WithContact(WmsOrderSample.Order()));

        order.Contact1.Should().Be("Muster Max", "getrimmt");
        order.Phone1.Should().Be("044 000 00 00");
        order.Mobile.Should().Be("079 000 00 00");
        order.Email.Should().Be("max@example.test");
        order.InternalCostCenter.Should().Be("KST 4711");
    }

    [Fact]
    public async Task Ohne_Kontaktangaben_bleiben_die_Felder_leer_wie_bisher()
    {
        var order = await CreateAsync(WmsOrderSample.Order());

        (order.Contact1, order.Phone1, order.Mobile, order.Email, order.InternalCostCenter)
            .Should().Be((string.Empty, string.Empty, string.Empty, string.Empty, string.Empty));
    }

    [Fact]
    public async Task Eine_lange_Kostenstelle_des_Portals_wird_auf_die_Laenge_des_Auftrags_gekuerzt()
    {
        var longCostCenter = "KST " + new string('9', 120);

        var order = await CreateAsync(WithContact(WmsOrderSample.Order(), longCostCenter));

        order.InternalCostCenter.Should().Be(longCostCenter[..OrderEntry.PhoneMaxLength], "das Portal erlaubt 200 Zeichen, der Auftrag 50");
    }

    /// <summary>
    /// Abgleich N2K: Das Portal nimmt die Referenz mit 200 Zeichen an (<c>PortalOrderCommands.cs</c>), der Auftrag führt 100
    /// (ERP <c>tblOrder.strCustomerOrderNo1 varchar(100)</c>). Statt der Regel «customer_reference_too_long» wird sie beim
    /// Anlegen und Ändern gekürzt wie die Kostenstelle; die Portaldaten behalten sie ganz.
    /// </summary>
    [Fact]
    public async Task Eine_lange_Referenz_des_Portals_wird_auf_die_Laenge_des_Auftrags_gekuerzt()
    {
        var longReference = " PO-" + new string('7', 180);

        var order = await CreateAsync(WmsOrderSample.Order() with { CustomerReference = longReference });

        order.CustomerReference.Should().Be(longReference.Trim()[..OrderEntry.CustomerReferenceMaxLength]);

        var result = await UpdateHandler().Handle(
            new UpdateWarehouseOrder(order.Id.Value, WmsOrderSample.Order(title: "Geändert") with { CustomerReference = "PO-" + new string('8', 150), Notes = null }),
            default);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        order.CustomerReference.Should().Be(("PO-" + new string('8', 150))[..OrderEntry.CustomerReferenceMaxLength]);
    }

    [Fact]
    public async Task Aendern_ohne_Angaben_laesst_Kontakt_Kostenstelle_und_Notiz_stehen()
    {
        var order = await CreateAsync(WithContact(WmsOrderSample.Order() with { CustomerContactId = Contact }));
        var unchanged = WmsOrderSample.Order(title: "Geändert") with { Notes = null, KeepCustomerContact = true };

        var result = await UpdateHandler().Handle(new UpdateWarehouseOrder(order.Id.Value, unchanged), default);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        order.Title.Should().Be("Geändert");
        order.Contact1.Should().Be("Muster Max");
        order.InternalCostCenter.Should().Be("KST 4711");
        order.InternalNotes.Should().Be("Bitte vorher anrufen", "Notes = null lässt die interne Notiz stehen");
        order.CustomerContactId.Should().Be(Contact, "das Portal lässt die Kontaktperson der Kundenadresse stehen (intAddrDID)");
    }

    [Fact]
    public async Task Aendern_mit_Angaben_ersetzt_Kontakt_Kostenstelle_und_Notiz()
    {
        var order = await CreateAsync(WithContact(WmsOrderSample.Order() with { CustomerContactId = Contact }));
        var changed = WmsOrderSample.Order() with
        {
            Notes = "Hintereingang",
            ContactPerson = "Beispiel Bea",
            ContactPhone = string.Empty,
            ContactMobile = "078 111 11 11",
            ContactEmail = "bea@example.test",
            CostCenter = "KST 0815",
        };

        var result = await UpdateHandler().Handle(new UpdateWarehouseOrder(order.Id.Value, changed), default);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        (order.Contact1, order.Phone1, order.Mobile, order.Email, order.InternalCostCenter)
            .Should().Be(("Beispiel Bea", string.Empty, "078 111 11 11", "bea@example.test", "KST 0815"));
        order.InternalNotes.Should().Be("Hintereingang");
        order.CustomerContactId.Should().BeNull("ohne KeepCustomerContact gilt die Angabe der Anfrage (wie bisher)");
    }

    [Theory]
    [InlineData(null, "bisher", "bisher")]
    [InlineData("", "bisher", "")]
    [InlineData("  neu  ", "bisher", "neu")]
    [InlineData("abcdef", null, "abcd")]
    [InlineData("abc   def", null, "abc")]
    public void Kontaktfeld_null_bleibt_sonst_getrimmt_und_gekuerzt(string? value, string? current, string expected)
    {
        OrderWmsSupport.Fit(value, current, 4).Should().Be(expected);
    }
}
