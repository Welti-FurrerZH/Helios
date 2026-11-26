using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Modules.Customer.Tests.Groups;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Customer.Tests.Customers;

public sealed class CustomerHandlerTests
{
    private static readonly Guid Address = Guid.NewGuid();
    private static readonly Guid OtherAddress = Guid.NewGuid();

    private readonly InMemoryCustomerEntryRepository _repository = new();
    private readonly InMemoryCustomerGroupRepository _groups = new();

    private async Task<CustomerEntry> SeedAsync(
        string name,
        int number,
        Guid? addressId = null,
        int addressNumber = 0,
        CustomerData? data = null,
        int? legacyId = null)
    {
        var customer = CustomerEntry.Create(CustomerEntryId.New(), number, data ?? new CustomerData(), legacyId);
        if (addressId is { } id)
        {
            customer.AssignAddress(id, name, addressNumber);
        }

        await _repository.AddAsync(customer);
        return customer;
    }

    private async Task<CustomerGroup> SeedGroupAsync(string name)
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), name, 0, null, null);
        await _groups.AddAsync(group);
        return group;
    }

    private static CustomerInput Input(Guid? addressId, string? addressName = "Muster AG", int addressNumber = 815) =>
        new() { AddressId = addressId, AddressName = addressName, AddressNumber = addressNumber };

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Reader());

        var result = await handler.Handle(new CreateCustomer(Input(Address)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Kunden_mit_naechster_Nummer_an_und_gibt_seine_Id_zurueck()
    {
        await SeedAsync("Alt AG", 1041, Address);
        var group = await SeedGroupAsync("Privatkunden");
        var currency = Guid.NewGuid();
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new CreateCustomer(Input(OtherAddress, " Muster  AG ", 815) with
            {
                GroupId = group.Id.Value,
                CurrencyId = currency,
                Priority = 2,
                DiscountPercent = 7.5m,
                LicenseTypeNumbers = [4, 1],
            }),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().HaveCount(2).And.Subject.Single(customer => customer.Id.Value == result.Value);
        created.Number.Should().Be(1042, "die Nummer ist eins mehr als die höchste");
        created.AddressId.Should().Be(OtherAddress);
        created.Name.Should().Be("Muster AG");
        created.AddressNumber.Should().Be(815);
        created.GroupId.Should().Be(group.Id);
        created.CurrencyId.Should().Be(currency);
        created.Priority.Should().Be(2);
        created.DiscountPercent.Should().Be(7.5m);
        created.LicenseTypeNumbers.Should().Equal(1, 4);
        created.IsActive.Should().BeTrue();
        created.AccountProposalNumber.Should().Be(CustomerEntry.DefaultAccountProposal);
        created.WarehouseInvoicingPeriod.Should().Be(CustomerEntry.DefaultInvoicingPeriod);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_vergibt_die_Nummer_eines_geloeschten_Kunden_nicht_neu()
    {
        var deleted = await SeedAsync("Alt AG", 2000, Address);
        _repository.Remove(deleted);
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(OtherAddress)), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.Number.Should().Be(2001);
    }

    [Fact]
    public async Task Create_ohne_Kundenadresse_wird_abgelehnt()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(null)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_Kundengruppe_ab()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(Address) with { GroupId = Guid.NewGuid() }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(Address) with { DiscountPercent = 101m }), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("customer.customer.discount_out_of_range");
        _repository.All.Should().BeEmpty();
    }

    // ---- Prüfung der Eingabe ---------------------------------------------

    [Fact]
    public void Validator_verlangt_beim_Anlegen_eine_Kundenadresse()
    {
        var result = new CreateCustomerValidator().TestValidate(new CreateCustomer(Input(null)));

        result.ShouldHaveValidationErrorFor("Data.AddressId");
    }

    [Fact]
    public void Validator_verlangt_beim_Aendern_keine_Kundenadresse()
    {
        var result = new UpdateCustomerValidator().TestValidate(new UpdateCustomer(Guid.NewGuid(), 0, Input(null, null, 0)));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_lehnt_ungueltige_Angaben_ab()
    {
        var input = Input(Address) with
        {
            GroupId = Guid.Empty,
            Priority = -1,
            DiscountPercent = 100.5m,
            PriceListLegacyId = 0,
            LicenseTypeNumbers = [0],
            Remarks = new string('x', CustomerEntry.RemarksMaxLength + 1),
        };

        var result = new UpdateCustomerValidator().TestValidate(new UpdateCustomer(Guid.NewGuid(), 0, input));

        result.ShouldHaveValidationErrorFor("Data.GroupId");
        result.ShouldHaveValidationErrorFor("Data.Priority");
        result.ShouldHaveValidationErrorFor("Data.DiscountPercent");
        result.ShouldHaveValidationErrorFor("Data.PriceListLegacyId");
        result.ShouldHaveValidationErrorFor("Data.LicenseTypeNumbers");
        result.ShouldHaveValidationErrorFor("Data.Remarks");
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var customer = await SeedAsync("Muster AG", 1, Address, 815);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Reader());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { Priority = 9 }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        customer.Priority.Should().Be(0);
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Kunden_und_laesst_Nummer_und_Adresse_stehen()
    {
        var customer = await SeedAsync("Muster AG", 1042, Address, 815);
        var department = Guid.NewGuid();
        var delivery = Guid.NewGuid();
        var pickup = Guid.NewGuid();

        // «Aktiv» ändert nur ein Administrator.
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Administrator());

        var result = await handler.Handle(
            new UpdateCustomer(
                customer.Id.Value,
                customer.Version,
                Input(null, null, 0) with
                {
                    DeliveryAddressId = delivery,
                    PickupAddressId = pickup,
                    Priority = 5,
                    TypeNumber = 3,
                    AccountProposalNumber = CustomerEntry.AccountProposalByDepartment,
                    DepartmentId = department,
                    PaymentTermNumber = 30,
                    IsActive = false,
                    InactiveFrom = new DateOnly(2026, 12, 31),
                    IsBlocked = true,
                    Remarks = "Nur gegen Vorauszahlung",
                }),
            default);

        result.IsSuccess.Should().BeTrue();
        customer.Number.Should().Be(1042);
        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster AG", "ohne Angabe bleibt die Kopie des Namens stehen");
        customer.AddressNumber.Should().Be(815);
        customer.DeliveryAddressId.Should().Be(delivery);
        customer.PickupAddressId.Should().Be(pickup);
        customer.Priority.Should().Be(5);
        customer.TypeNumber.Should().Be(3);
        customer.AccountProposalNumber.Should().Be(20);
        customer.DepartmentId.Should().Be(department);
        customer.PaymentTermNumber.Should().Be(30);
        customer.IsActive.Should().BeFalse();
        customer.InactiveFrom.Should().Be(new DateOnly(2026, 12, 31));
        customer.IsBlocked.Should().BeTrue();
        customer.Remarks.Should().Be("Nur gegen Vorauszahlung");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_erneuert_die_Kopie_des_Namens_bei_derselben_Adresse()
    {
        var customer = await SeedAsync("Muster AG", 1, Address, 815);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(Address, "Muster Holding AG", 816)), default);

        result.IsSuccess.Should().BeTrue();
        customer.Name.Should().Be("Muster Holding AG");
        customer.AddressNumber.Should().Be(816);
    }

    [Fact]
    public async Task Update_ordnet_einem_Kunden_ohne_Adresse_eine_zu()
    {
        var customer = await SeedAsync(string.Empty, 1, legacyId: 55);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(Address, "Muster AG", 815)), default);

        result.IsSuccess.Should().BeTrue();
        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster AG");
    }

    [Fact]
    public async Task Update_lehnt_eine_andere_Kundenadresse_ab_und_aendert_nichts()
    {
        var customer = await SeedAsync("Muster AG", 1, Address, 815);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(OtherAddress, "Andere AG", 900) with { Priority = 8 }), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("customer.customer.address_fixed");
        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster AG");
        customer.Priority.Should().Be(0, "nach einem Fehler bleibt der Kunde unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version + 1, Input(null, null, 0) with { Priority = 9 }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        customer.Priority.Should().Be(0);
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_eines_unbekannten_Kunden_meldet_nicht_gefunden()
    {
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new UpdateCustomer(Guid.NewGuid(), 0, Input(null, null, 0)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_lehnt_neu_gewaehlte_unbekannte_Gruppe_ab()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { GroupId = Guid.NewGuid() }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        customer.GroupId.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_laesst_den_Verweis_auf_eine_geloeschte_Gruppe_stehen()
    {
        // Die Gruppe des Kunden gibt es nicht mehr; andere Felder lassen sich trotzdem speichern.
        var goneGroup = CustomerGroupId.New();
        var customer = await SeedAsync("Muster AG", 1, Address, data: new CustomerData { GroupId = goneGroup });
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { GroupId = goneGroup.Value, Priority = 3 }), default);

        result.IsSuccess.Should().BeTrue();
        customer.GroupId.Should().Be(goneGroup);
        customer.Priority.Should().Be(3);
    }

    // ---- Liefer- und Abholadresse -----------------------------------------

    [Fact]
    public async Task Create_uebernimmt_Liefer_und_Abholadresse()
    {
        var delivery = Guid.NewGuid();
        var pickup = Guid.NewGuid();
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new CreateCustomer(Input(Address) with { DeliveryAddressId = delivery, PickupAddressId = pickup }), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.DeliveryAddressId.Should().Be(delivery);
        created.PickupAddressId.Should().Be(pickup);
    }

    [Fact]
    public async Task Update_entfernt_Liefer_und_Abholadresse_wenn_die_Eingabe_sie_nicht_nennt()
    {
        var customer = await SeedAsync(
            "Muster AG", 1, Address, data: new CustomerData { DeliveryAddressId = Guid.NewGuid(), PickupAddressId = Guid.NewGuid() });
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0)), default);

        result.IsSuccess.Should().BeTrue();
        customer.DeliveryAddressId.Should().BeNull();
        customer.PickupAddressId.Should().BeNull();
    }

    [Fact]
    public void Validator_lehnt_leere_Ids_fuer_Liefer_und_Abholadresse_ab()
    {
        var input = Input(Address) with { DeliveryAddressId = Guid.Empty, PickupAddressId = Guid.Empty };

        var result = new UpdateCustomerValidator().TestValidate(new UpdateCustomer(Guid.NewGuid(), 0, input));

        result.ShouldHaveValidationErrorFor("Data.DeliveryAddressId");
        result.ShouldHaveValidationErrorFor("Data.PickupAddressId");
    }

    [Fact]
    public async Task Get_und_Option_liefern_Liefer_und_Abholadresse()
    {
        var delivery = Guid.NewGuid();
        var pickup = Guid.NewGuid();
        var customer = await SeedAsync(
            "Muster AG", 1, Address, data: new CustomerData { DeliveryAddressId = delivery, PickupAddressId = pickup });

        var detail = await new GetCustomerHandler(_repository, CustomerTestUser.Reader())
            .Handle(new GetCustomer(customer.Id.Value), default);
        var option = await new GetCustomerOptionHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new GetCustomerOption(customer.Id.Value), default);
        var options = await new SearchCustomerOptionsHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new SearchCustomerOptions(), default);

        detail.Value.DeliveryAddressId.Should().Be(delivery);
        detail.Value.PickupAddressId.Should().Be(pickup);
        option.Value.DeliveryAddressId.Should().Be(delivery);
        option.Value.PickupAddressId.Should().Be(pickup);
        options.Value.Items.Should().ContainSingle().Which.DeliveryAddressId.Should().Be(delivery);
    }

    // ---- «Aktiv» nur für Administratoren ----------------------------------

    [Fact]
    public async Task Create_ohne_Administrator_gilt_die_Vorgabe_fuer_Aktiv()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(new CreateCustomer(Input(Address) with { IsActive = false }), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.IsActive.Should().BeTrue("ohne Administrator gilt die Vorgabe");
    }

    [Fact]
    public async Task Create_als_Administrator_uebernimmt_Aktiv_aus_der_Eingabe()
    {
        var handler = new CreateCustomerHandler(_repository, _groups, CustomerTestUser.Administrator());

        var result = await handler.Handle(new CreateCustomer(Input(Address) with { IsActive = false }), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.IsActive.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_ohne_Administrator_lehnt_eine_Aenderung_von_Aktiv_ab_und_aendert_nichts(bool wasActive)
    {
        var customer = await SeedAsync("Muster AG", 1, Address, data: new CustomerData { IsActive = wasActive });
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { IsActive = !wasActive, Priority = 4 }),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(CustomerRules.ActiveOnlyByAdministratorMessage);
        customer.IsActive.Should().Be(wasActive);
        customer.Priority.Should().Be(0);
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Administrator_aendert_andere_Felder_eines_inaktiven_Kunden()
    {
        var customer = await SeedAsync("Muster AG", 1, Address, data: new CustomerData { IsActive = false });
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Editor());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { IsActive = false, Priority = 4 }),
            default);

        result.IsSuccess.Should().BeTrue();
        customer.IsActive.Should().BeFalse();
        customer.Priority.Should().Be(4);
    }

    [Fact]
    public async Task Update_als_Administrator_aendert_Aktiv()
    {
        var customer = await SeedAsync("Muster AG", 1, Address, data: new CustomerData { IsActive = false });
        var handler = new UpdateCustomerHandler(_repository, _groups, CustomerTestUser.Administrator());

        var result = await handler.Handle(
            new UpdateCustomer(customer.Id.Value, customer.Version, Input(null, null, 0) with { IsActive = true }), default);

        result.IsSuccess.Should().BeTrue();
        customer.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Das_Kennzeichen_Administrator_traegt_den_Text_der_Systemverwaltung()
    {
        CustomerPermissions.Administrator.Should().Be("system.administrator");
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);
        var handler = new DeleteCustomerHandler(
            _repository, new CustomerTestUser(CustomerPermissions.View, CustomerPermissions.Edit));

        var result = await handler.Handle(new DeleteCustomer(customer.Id.Value, customer.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_den_Kunden()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);
        var handler = new DeleteCustomerHandler(_repository, CustomerTestUser.Editor());

        var result = await handler.Handle(new DeleteCustomer(customer.Id.Value, customer.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(customer);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_Konflikt()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);
        var handler = new DeleteCustomerHandler(_repository, CustomerTestUser.Editor());

        var result = await handler.Handle(new DeleteCustomer(customer.Id.Value, customer.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_eines_unbekannten_Kunden_meldet_nicht_gefunden()
    {
        var handler = new DeleteCustomerHandler(_repository, CustomerTestUser.Editor());

        var result = await handler.Handle(new DeleteCustomer(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Liste und Einzelabruf -------------------------------------------

    [Fact]
    public async Task List_ohne_Leserecht_wird_abgelehnt()
    {
        var handler = new ListCustomersHandler(_repository, CustomerTestUser.SignedInOnly());

        var result = await handler.Handle(new ListCustomers(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sucht_sortiert_und_blaettert()
    {
        await SeedAsync("Zürcher Transporte", 3, Address);
        await SeedAsync("Muster AG", 2, Address);
        await SeedAsync("Muster AG", 1, Address);
        await SeedAsync("Andere GmbH", 4, Address);
        var handler = new ListCustomersHandler(_repository, CustomerTestUser.Reader());

        var first = await handler.Handle(new ListCustomers { PageSize = 2 }, default);
        var second = await handler.Handle(new ListCustomers { PageSize = 2, Page = 2 }, default);
        var search = await handler.Handle(new ListCustomers { Search = "muster" }, default);
        var byNumber = await handler.Handle(new ListCustomers { Search = "4" }, default);

        first.Value.TotalCount.Should().Be(4);
        first.Value.TotalPages.Should().Be(2);
        first.Value.Items.Select(item => item.Number).Should().Equal(4, 1);
        second.Value.Items.Select(item => item.Number).Should().Equal(2, 3);
        search.Value.Items.Select(item => item.Number).Should().Equal(1, 2);
        byNumber.Value.Items.Should().ContainSingle().Which.Name.Should().Be("Andere GmbH");
    }

    [Fact]
    public async Task List_gibt_die_Einschraenkungen_weiter()
    {
        var group = Guid.NewGuid();
        var department = Guid.NewGuid();
        var handler = new ListCustomersHandler(_repository, CustomerTestUser.Reader());

        await handler.Handle(
            new ListCustomers { GroupId = group, TypeNumber = 2, DepartmentId = department, IsActive = true, IsBlocked = false },
            default);

        var criteria = _repository.LastCriteria!;
        criteria.GroupId.Should().Be(CustomerGroupId.From(group));
        criteria.TypeNumber.Should().Be(2);
        criteria.DepartmentId.Should().Be(department);
        criteria.IsActive.Should().BeTrue();
        criteria.IsBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task Get_liefert_den_Kunden_mit_Versionsmarke()
    {
        var customer = await SeedAsync("Muster AG", 1042, Address, 815, new CustomerData { Priority = 2, LicenseTypeNumbers = [3] });
        var handler = new GetCustomerHandler(_repository, CustomerTestUser.Reader());

        var result = await handler.Handle(new GetCustomer(customer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(customer.Id.Value);
        result.Value.Number.Should().Be(1042);
        result.Value.Name.Should().Be("Muster AG");
        result.Value.AddressId.Should().Be(Address);
        result.Value.AddressNumber.Should().Be(815);
        result.Value.Priority.Should().Be(2);
        result.Value.LicenseTypeNumbers.Should().Equal(3);
        result.Value.Version.Should().Be(customer.Version);
    }

    [Fact]
    public async Task Get_ohne_Leserecht_und_fuer_Unbekannte()
    {
        var customer = await SeedAsync("Muster AG", 1, Address);

        var forbidden = await new GetCustomerHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new GetCustomer(customer.Id.Value), default);
        var missing = await new GetCustomerHandler(_repository, CustomerTestUser.Reader())
            .Handle(new GetCustomer(Guid.NewGuid()), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Auswahl für andere Masken ---------------------------------------

    [Fact]
    public async Task Options_verlangen_eine_Anmeldung_aber_kein_Recht_auf_die_Maske()
    {
        await SeedAsync("Muster AG", 1, Address);

        var anonymous = await new SearchCustomerOptionsHandler(_repository, CustomerTestUser.Anonymous())
            .Handle(new SearchCustomerOptions(), default);
        var signedIn = await new SearchCustomerOptionsHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new SearchCustomerOptions(), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Options_liefern_ohne_Angabe_nur_aktive_und_nicht_gesperrte_Kunden()
    {
        await SeedAsync("Aktiv AG", 1, Address);
        await SeedAsync("Inaktiv AG", 2, Address, data: new CustomerData { IsActive = false });
        await SeedAsync("Gesperrt AG", 3, Address, data: new CustomerData { IsBlocked = true });
        var handler = new SearchCustomerOptionsHandler(_repository, CustomerTestUser.SignedInOnly());

        var standard = await handler.Handle(new SearchCustomerOptions(), default);
        var all = await handler.Handle(new SearchCustomerOptions { IncludeInactive = true, IncludeBlocked = true }, default);

        standard.Value.Items.Select(item => item.Name).Should().Equal("Aktiv AG");
        all.Value.Items.Select(item => item.Name).Should().Equal("Aktiv AG", "Gesperrt AG", "Inaktiv AG");
    }

    [Fact]
    public async Task Options_suchen_blaettern_und_begrenzen_die_Seitengroesse()
    {
        for (var number = 1; number <= 5; number++)
        {
            await SeedAsync($"Kunde {number}", number, Address, legacyId: 100 + number);
        }

        await SeedAsync("Andere Adresse", 9, OtherAddress);
        var handler = new SearchCustomerOptionsHandler(_repository, CustomerTestUser.SignedInOnly());

        var page = await handler.Handle(new SearchCustomerOptions { Search = "kunde", Page = 2, PageSize = 2 }, default);
        var large = await handler.Handle(new SearchCustomerOptions { PageSize = 5000 }, default);
        var ofAddress = await handler.Handle(new SearchCustomerOptions { AddressId = OtherAddress }, default);

        page.Value.TotalCount.Should().Be(5);
        page.Value.Items.Select(item => item.Number).Should().Equal(3, 4);
        page.Value.Items[0].LegacyId.Should().Be(103);
        large.Value.PageSize.Should().Be(SearchCustomerOptions.MaxPageSize);
        ofAddress.Value.Items.Should().ContainSingle().Which.Number.Should().Be(9);
    }

    [Fact]
    public async Task Option_liefert_auch_einen_geloeschten_Kunden()
    {
        var customer = await SeedAsync("Muster AG", 1042, Address, 815, new CustomerData { PaymentTermNumber = 30, DiscountPercent = 5m });
        _repository.Remove(customer);
        var handler = new GetCustomerOptionHandler(_repository, CustomerTestUser.SignedInOnly());

        var result = await handler.Handle(new GetCustomerOption(customer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(1042);
        result.Value.Name.Should().Be("Muster AG");
        result.Value.AddressId.Should().Be(Address);
        result.Value.PaymentTermNumber.Should().Be(30);
        result.Value.DiscountPercent.Should().Be(5m);
    }

    [Fact]
    public async Task Option_verlangt_eine_Anmeldung_und_meldet_Unbekannte()
    {
        var anonymous = await new GetCustomerOptionHandler(_repository, CustomerTestUser.Anonymous())
            .Handle(new GetCustomerOption(Guid.NewGuid()), default);
        var missing = await new GetCustomerOptionHandler(_repository, CustomerTestUser.SignedInOnly())
            .Handle(new GetCustomerOption(Guid.NewGuid()), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Löschsperre der Kundengruppe ------------------------------------

    [Fact]
    public async Task AnyInGroup_erkennt_Kunden_einer_Gruppe()
    {
        var group = await SeedGroupAsync("Privatkunden");
        await SeedAsync("Muster AG", 1, Address, data: new CustomerData { GroupId = group.Id });

        (await _repository.AnyInGroupAsync(group.Id)).Should().BeTrue();
        (await _repository.AnyInGroupAsync(CustomerGroupId.New())).Should().BeFalse();
    }
}
