using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Tests.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Customer.Tests.Customers;

/// <summary>
/// «Preisliste» des Kunden als Verweis auf die Maske «Artikelpreise»; daneben der Schlüssel des
/// Altsystems, aus dem die Datenübernahme den Verweis nachträgt.
/// </summary>
public sealed class CustomerPriceListTests
{
    private const int LegacyList = 12;

    private static readonly Guid Address = Guid.NewGuid();
    private static readonly Guid OtherAddress = Guid.NewGuid();
    private static readonly Guid List = Guid.NewGuid();
    private static readonly Guid OtherList = Guid.NewGuid();

    private readonly InMemoryCustomerEntryRepository _repository = new();
    private readonly InMemoryCustomerGroupRepository _groups = new();

    private static CustomerEntry NewCustomer(CustomerData? data = null) =>
        CustomerEntry.Create(CustomerEntryId.New(), 1042, data ?? new CustomerData(), legacyId: 99);

    /// <summary>Ein Kunde, wie die Datenübernahme ihn anlegt: nur mit dem Schlüssel des Altsystems.</summary>
    private static CustomerEntry Imported() => NewCustomer(new CustomerData { PriceListLegacyId = LegacyList });

    private async Task<CustomerEntry> SeedAsync(CustomerEntry customer)
    {
        customer.AssignAddress(Address, "Muster AG", 815);
        await _repository.AddAsync(customer);
        return customer;
    }

    private static CustomerInput Input(Guid? addressId = null) =>
        new() { AddressId = addressId, AddressName = "Muster AG", AddressNumber = 815 };

    // ---- Domäne ----------------------------------------------------------

    [Fact]
    public void Ein_neuer_Kunde_hat_keine_Preisliste()
    {
        var customer = NewCustomer();

        customer.PriceListId.Should().BeNull();
        customer.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Die_Uebernahme_legt_den_Kunden_nur_mit_dem_alten_Schluessel_an()
    {
        var customer = Imported();

        customer.PriceListId.Should().BeNull();
        customer.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void Change_setzt_die_Preisliste_und_ToData_gibt_sie_zurueck()
    {
        var customer = NewCustomer();

        customer.Change(customer.ToData() with { PriceListId = List });

        customer.PriceListId.Should().Be(List);
        customer.ToData().PriceListId.Should().Be(List);
    }

    [Fact]
    public void Change_lehnt_eine_leere_Id_als_Preisliste_ab()
    {
        var act = () => NewCustomer(new CustomerData { PriceListId = Guid.Empty });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.price_list_empty");
    }

    [Fact]
    public void Waehlt_ein_Benutzer_eine_Preisliste_entfaellt_der_alte_Schluessel()
    {
        var customer = Imported();

        // Die Maske gibt den gelesenen Schlüssel unverändert zurück.
        customer.Change(customer.ToData() with { PriceListId = List });

        customer.PriceListId.Should().Be(List);
        customer.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Aendert_oder_leert_ein_Benutzer_die_nachgetragene_Preisliste_entfaellt_der_alte_Schluessel()
    {
        var changed = Imported();
        changed.AdoptLegacyPriceList(List);
        var cleared = Imported();
        cleared.AdoptLegacyPriceList(List);

        changed.Change(changed.ToData() with { PriceListId = OtherList });
        cleared.Change(cleared.ToData() with { PriceListId = null });

        changed.PriceListId.Should().Be(OtherList);
        changed.PriceListLegacyId.Should().BeNull();
        cleared.PriceListId.Should().BeNull();
        cleared.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Eine_Aenderung_an_anderen_Feldern_laesst_Preisliste_und_alten_Schluessel_stehen()
    {
        var pending = Imported();
        var adopted = Imported();
        adopted.AdoptLegacyPriceList(List);

        pending.Change(pending.ToData() with { Priority = 3 });
        adopted.Change(adopted.ToData() with { Priority = 3 });

        pending.PriceListId.Should().BeNull();
        pending.PriceListLegacyId.Should().Be(LegacyList);
        adopted.PriceListId.Should().Be(List);
        adopted.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void Eine_Aenderung_laesst_sich_mit_dem_Stand_aus_ToData_zuruecknehmen()
    {
        var customer = Imported();
        var before = customer.ToData();

        customer.Change(before with { PriceListId = List });
        customer.Change(before);

        customer.PriceListId.Should().BeNull();
        customer.PriceListLegacyId.Should().Be(LegacyList);
    }

    // ---- Nachtragen durch die Datenübernahme ---------------------------------

    [Fact]
    public void AdoptLegacyPriceList_traegt_die_Preisliste_ein_und_behaelt_den_alten_Schluessel()
    {
        var customer = Imported();

        var adopted = customer.AdoptLegacyPriceList(List);

        adopted.Should().BeTrue();
        customer.PriceListId.Should().Be(List);
        customer.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void AdoptLegacyPriceList_ist_wiederholbar_und_ueberschreibt_nichts()
    {
        var customer = Imported();
        customer.AdoptLegacyPriceList(List);

        var again = customer.AdoptLegacyPriceList(OtherList);

        again.Should().BeFalse();
        customer.PriceListId.Should().Be(List);
    }

    [Fact]
    public void AdoptLegacyPriceList_ohne_alten_Schluessel_oder_ohne_Preisliste_aendert_nichts()
    {
        var withoutLegacy = NewCustomer();
        var withLegacy = Imported();

        withoutLegacy.AdoptLegacyPriceList(List).Should().BeFalse();
        withLegacy.AdoptLegacyPriceList(null).Should().BeFalse();
        withLegacy.AdoptLegacyPriceList(Guid.Empty).Should().BeFalse();

        withoutLegacy.PriceListId.Should().BeNull();
        withLegacy.PriceListId.Should().BeNull();
        withLegacy.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void AdoptLegacyPriceList_laesst_die_Entscheidung_eines_Benutzers_in_Ruhe()
    {
        // Der Benutzer hat die nachgetragene Preisliste geleert: Der alte Schlüssel ist weg.
        var customer = Imported();
        customer.AdoptLegacyPriceList(List);
        customer.Change(customer.ToData() with { PriceListId = null });

        var adopted = customer.AdoptLegacyPriceList(List);

        adopted.Should().BeFalse();
        customer.PriceListId.Should().BeNull();
    }

    // ---- Befehle und Abfragen ----------------------------------------------

    [Fact]
    public async Task Create_uebernimmt_die_Preisliste()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(Address) with { PriceListId = List }), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.PriceListId.Should().Be(List);
    }

    [Fact]
    public async Task Update_mit_neuer_Preisliste_leert_den_alten_Schluessel()
    {
        var customer = await SeedAsync(Imported());
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input() with { PriceListId = List, PriceListLegacyId = LegacyList }),
            default);

        result.IsSuccess.Should().BeTrue();
        customer.PriceListId.Should().Be(List);
        customer.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Update_ohne_Aenderung_der_Preisliste_behaelt_den_alten_Schluessel()
    {
        var customer = await SeedAsync(Imported());
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input() with { Priority = 4, PriceListLegacyId = LegacyList }),
            default);

        result.IsSuccess.Should().BeTrue();
        customer.Priority.Should().Be(4);
        customer.PriceListId.Should().BeNull();
        customer.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public async Task Ein_abgelehntes_Update_laesst_Preisliste_und_alten_Schluessel_wie_sie_waren()
    {
        var customer = await SeedAsync(Imported());
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        // Die Kundenadresse lässt sich nicht ersetzen: Der zweite Schritt scheitert, der erste wird zurückgenommen.
        var result = await handler.Handle(
            new UpdateCustomer(
                customer.Id.Value,
                customer.Version,
                Input(OtherAddress) with { PriceListId = List, PriceListLegacyId = LegacyList }),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        customer.PriceListId.Should().BeNull();
        customer.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void Validator_lehnt_eine_leere_Id_als_Preisliste_ab()
    {
        var validator = new CustomerInputValidator();

        validator.TestValidate(Input(Address) with { PriceListId = Guid.Empty }).ShouldHaveValidationErrorFor(input => input.PriceListId);
        validator.TestValidate(Input(Address) with { PriceListId = List }).ShouldNotHaveValidationErrorFor(input => input.PriceListId);
        validator.TestValidate(Input(Address)).ShouldNotHaveValidationErrorFor(input => input.PriceListId);
    }

    [Fact]
    public async Task Maske_und_Auswahl_liefern_Preisliste_und_alten_Schluessel()
    {
        var customer = Imported();
        customer.AdoptLegacyPriceList(List);
        await SeedAsync(customer);

        var forMask = await new GetCustomerHandler(_repository, CustomerTestUser.Reader()).Handle(new GetCustomer(customer.Id.Value), default);
        var forOthers = await new GetCustomerOptionHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new GetCustomerOption(customer.Id.Value), default);

        forMask.IsSuccess.Should().BeTrue();
        forMask.Value.PriceListId.Should().Be(List);
        forMask.Value.PriceListLegacyId.Should().Be(LegacyList);
        forOthers.IsSuccess.Should().BeTrue();
        forOthers.Value.PriceListId.Should().Be(List);
        forOthers.Value.PriceListLegacyId.Should().Be(LegacyList);
    }
}
