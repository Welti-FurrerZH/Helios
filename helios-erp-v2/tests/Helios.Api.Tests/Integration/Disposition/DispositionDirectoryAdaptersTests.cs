using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Disposition;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Employee.Application.Agencies;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Application.Board;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Disposition;

/// <summary>
/// Adapter Disposition → Mitarbeiter, Artikel, Kunde, Adresse, Dossier, Systemverwaltung
/// (<c>Integration/Disposition/</c>) und das Lesen der Einstellungen.
/// </summary>
public sealed class DispositionDirectoryAdaptersTests : IDisposable
{
    private static readonly Guid Zurich = Guid.Parse("d1b00000-0000-4000-8000-0000000000b1");
    private static readonly Guid Basel = Guid.Parse("d1b00000-0000-4000-8000-0000000000b2");
    private static readonly Guid Function = Guid.Parse("d1b00000-0000-4000-8000-000000000001");
    private static readonly Guid Agency = Guid.Parse("d1b00000-0000-4000-8000-0000000000a1");
    private static readonly Guid User = Guid.Parse("d1b00000-0000-4000-8000-000000000071");
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly DispositionAdapterTestServices _services;

    public DispositionDirectoryAdaptersTests()
    {
        _services = DispositionAdapterTestServices.Create(_sender);
    }

    private IDispositionResourceDirectory Resources => _services.Get<IDispositionResourceDirectory>();

    private IDispositionItemFunctions Items => _services.Get<IDispositionItemFunctions>();

    private IDispositionNames Names => _services.Get<IDispositionNames>();

    public void Dispose() => _services.Dispose();

    private IEnumerable<object?> SentRequests() => _sender.ReceivedCalls().Select(call => call.GetArguments()[0]);

    private void Returns<TQuery, TItem>(params TItem[] items)
        where TQuery : class, IRequest<Result<IReadOnlyList<TItem>>> =>
        _sender.Send(Arg.Any<TQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Ok<IReadOnlyList<TItem>>(items));

    private void Fails<TQuery, TItem>(IError error)
        where TQuery : class, IRequest<Result<IReadOnlyList<TItem>>> =>
        _sender.Send(Arg.Any<TQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<TItem>>(error));

    // ---- IDispositionResourceDirectory ------------------------------------

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Resources.IsAvailable.Should().BeTrue();
        Resources.GetType().Name.Should().Be("DispositionResourceDirectoryAdapter");
        Items.IsAvailable.Should().BeTrue();
        Items.GetType().Name.Should().Be("DispositionItemFunctionsAdapter");
        Names.IsAvailable.Should().BeTrue();
        Names.GetType().Name.Should().Be("DispositionNamesAdapter");
    }

    [Fact]
    public async Task ListStaff_fragt_die_Zulieferung_der_Tafel_mit_jedem_Bereich_einmal()
    {
        var member = new BoardStaffDto(Guid.NewGuid(), "Muster Anna", 1204, Zurich, 1, Function, 7, 21, "079 000 00 01", true);
        Returns<ListBoardStaff, BoardStaffDto>(member);

        var result = await Resources.ListStaffAsync([Zurich, Basel, Zurich], CancellationToken.None);

        result.Should().Equal(new DispoStaff(member.Id, "Muster Anna", 1204, Zurich, 1, Function, 7, 21, "079 000 00 01", true));
        SentRequests().Should().ContainSingle().Which.Should().BeOfType<ListBoardStaff>().Which.DepartmentIds.Should().Equal(Zurich, Basel);
    }

    [Fact]
    public async Task ListVehicles_liefert_auch_nicht_aktive_und_nur_die_der_genannten_Bereiche()
    {
        var truck = new VehicleOptionDto(Guid.NewGuid(), 12, "Möbelwagen", "12 Möbelwagen", "ZH 1", Function, Zurich, Guid.NewGuid(), null, [], 40m, IsActive: false);
        var van = new VehicleOptionDto(Guid.NewGuid(), 7, "Lieferwagen", "7 Lieferwagen", "BS 2", null, Basel, null, null, [], null, IsActive: true);
        var spare = new VehicleOptionDto(Guid.NewGuid(), 3, "Reserve", "3 Reserve", string.Empty, null, null, null, null, [], null, IsActive: true);
        Returns<ListVehicleOptions, VehicleOptionDto>(truck, van, spare);

        var zurich = await Resources.ListVehiclesAsync([Zurich], CancellationToken.None);
        var all = await Resources.ListVehiclesAsync([], CancellationToken.None);

        zurich.Should().Equal(new DispoVehicle(truck.Id, 12, "12 Möbelwagen", Zurich, Function, truck.DriverEmployeeId, false));
        all.Select(vehicle => vehicle.Id).Should().Equal(truck.Id, van.Id, spare.Id);
        SentRequests().Should().AllBeEquivalentTo(new ListVehicleOptions(IncludeInactive: true));
    }

    [Fact]
    public async Task ListAgencyResources_verbindet_Agentur_Ressourcen_mit_ihren_Zeitraeumen()
    {
        var man = new AgencyEmployeeOptionDto(Guid.NewGuid(), 17, "Hilfe Hans", Agency, "Temp AG", Function, 2, IsInternal: false, IsActive: true, Zurich, null);
        var idle = new AgencyEmployeeOptionDto(Guid.NewGuid(), 18, "Ohne Zeitraum", null, "frei", null, null, IsInternal: true, IsActive: false, Zurich, null);
        var truck = new AgencyVehicleOptionDto(Guid.NewGuid(), 5, "Miet-LKW", "5 Miet-LKW", Agency, "Temp AG", Function, null, IsInternal: false, IsActive: true, Zurich, null);
        Returns<ListAgencyEmployeeOptions, AgencyEmployeeOptionDto>(man, idle);
        Returns<ListAgencyVehicleOptions, AgencyVehicleOptionDto>(truck);
        Returns<ListAgencyEmployeePeriodsInRange, AgencyEmployeePeriodDto>(
            new AgencyEmployeePeriodDto(Guid.NewGuid(), man.Id, Monday.AddDays(3), Monday.AddDays(4), 1),
            new AgencyEmployeePeriodDto(Guid.NewGuid(), man.Id, Monday.AddDays(-2), Monday, 1),
            new AgencyEmployeePeriodDto(Guid.NewGuid(), Guid.NewGuid(), Monday, Monday, 1));
        Returns<ListAgencyVehiclePeriodsInRange, AgencyVehiclePeriodDto>(
            new AgencyVehiclePeriodDto(Guid.NewGuid(), truck.Id, Monday, Monday.AddDays(6), 1));

        var result = await Resources.ListAgencyResourcesAsync(Zurich, Monday, Monday.AddDays(6), CancellationToken.None);

        result.Should().HaveCount(3);
        result[0].Should().BeEquivalentTo(new DispoAgencyResource(
            DispoResourceKinds.AgencyEmployee, man.Id, 17, "Hilfe Hans", Agency, "Temp AG", Function, false, true, Zurich,
            [new DispoPeriod(Monday.AddDays(-2), Monday), new DispoPeriod(Monday.AddDays(3), Monday.AddDays(4))]),
            options => options.WithStrictOrdering());
        result[1].Periods.Should().BeEmpty();
        result[1].IsActive.Should().BeFalse();
        result[2].Should().BeEquivalentTo(new DispoAgencyResource(
            DispoResourceKinds.AgencyVehicle, truck.Id, 5, "5 Miet-LKW", Agency, "Temp AG", Function, false, true, Zurich,
            [new DispoPeriod(Monday, Monday.AddDays(6))]));
        SentRequests().Should().Contain(new ListAgencyEmployeeOptions(DepartmentId: Zurich, IncludeInactive: true))
            .And.Contain(new ListAgencyVehicleOptions(DepartmentId: Zurich, IncludeInactive: true))
            .And.Contain(new ListAgencyEmployeePeriodsInRange(Monday, Monday.AddDays(6)))
            .And.Contain(new ListAgencyVehiclePeriodsInRange(Monday, Monday.AddDays(6)));
    }

    [Fact]
    public async Task ListAbsences_liest_die_Abfragen_der_Tafel_und_fuehrt_die_Art_der_Absenz_mit()
    {
        var staff = Guid.NewGuid();
        var vehicle = Guid.NewGuid();
        Returns<ListBoardStaffLeaves, BoardStaffLeaveDto>(
            new BoardStaffLeaveDto(staff, Monday, null, null, 9),
            new BoardStaffLeaveDto(staff, Monday.AddDays(1), new TimeOnly(8, 0), new TimeOnly(12, 0), null));
        Returns<ListBoardVehicleLeaves, BoardVehicleLeaveDto>(new BoardVehicleLeaveDto(vehicle, Monday, null, null, 2));

        var result = await Resources.ListAbsencesAsync(Monday, Monday.AddDays(6), CancellationToken.None);

        result.Should().Equal(
            new DispoAbsence(DispoResourceKinds.Employee, staff, Monday, null, null, 9),
            new DispoAbsence(DispoResourceKinds.Employee, staff, Monday.AddDays(1), new TimeOnly(8, 0), new TimeOnly(12, 0), null),
            new DispoAbsence(DispoResourceKinds.Vehicle, vehicle, Monday, null, null, 2));
        var requests = SentRequests().ToList();
        requests.OfType<ListBoardStaffLeaves>().Should().ContainSingle().Which.Should().Match<ListBoardStaffLeaves>(
            query => query.From == Monday && query.To == Monday.AddDays(6) && query.DepartmentIds.Count == 0);
        requests.OfType<ListBoardVehicleLeaves>().Should().ContainSingle().Which.Should().Match<ListBoardVehicleLeaves>(
            query => query.From == Monday && query.To == Monday.AddDays(6) && query.DepartmentIds.Count == 0);
    }

    [Fact]
    public async Task Funktionen_Agenturen_und_Kontakt_werden_Feld_fuer_Feld_uebertragen()
    {
        Returns<ListResourceFunctionOptions, ResourceFunctionOptionDto>(new ResourceFunctionOptionDto(Function, "Chauffeur", 1, 2, 10, IsForVehicles: false, IsActive: false, null));
        Returns<ListAgencyOptions, AgencyOptionDto>(new AgencyOptionDto(Agency, "Temp AG", Zurich, IsActive: false, "06:30", CanReceiveOrders: true, 12));
        var contact = new AgencyContactDto(Agency, "Temp AG", "Frau Beispiel", ["Temp AG", "Bahnhofstrasse 1", "8001 Zürich"], Guid.NewGuid(), "044 000 00 00", "044 000 00 01", ["dispo@temp.example"], "Guten Tag", "06:30", true, Zurich);
        _sender.Send(new GetAgencyContact(Agency), Arg.Any<CancellationToken>()).Returns(Result.Ok(contact));

        var functions = await Resources.ListFunctionsAsync(CancellationToken.None);
        var agencies = await Resources.ListAgenciesAsync(Zurich, CancellationToken.None);
        var found = await Resources.GetAgencyContactAsync(Agency, CancellationToken.None);

        functions.Should().Equal(new DispoFunction(Function, "Chauffeur", 1, 2, 10, false, false));
        agencies.Should().Equal(new DispoAgency(Agency, "Temp AG", Zurich, false, "06:30", true));
        found.Should().BeEquivalentTo(contact);
        SentRequests().Should().Contain(new ListResourceFunctionOptions(IncludeInactive: true))
            .And.Contain(new ListAgencyOptions(Zurich, IncludeInactive: true));
    }

    [Fact]
    public async Task Scheitert_eine_Abfrage_der_Ressourcen_bleibt_die_Liste_leer()
    {
        var error = new UnauthorizedError();
        Fails<ListBoardStaff, BoardStaffDto>(error);
        Fails<ListVehicleOptions, VehicleOptionDto>(error);
        Fails<ListAgencyEmployeeOptions, AgencyEmployeeOptionDto>(error);
        Fails<ListAgencyVehicleOptions, AgencyVehicleOptionDto>(error);
        Fails<ListBoardStaffLeaves, BoardStaffLeaveDto>(error);
        Fails<ListBoardVehicleLeaves, BoardVehicleLeaveDto>(error);
        Fails<ListResourceFunctionOptions, ResourceFunctionOptionDto>(error);
        Fails<ListAgencyOptions, AgencyOptionDto>(error);
        _sender.Send(Arg.Any<GetAgencyContact>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<AgencyContactDto>(new NotFoundError("Agentur", Agency)));

        (await Resources.ListStaffAsync([Zurich], CancellationToken.None)).Should().BeEmpty();
        (await Resources.ListVehiclesAsync([Zurich], CancellationToken.None)).Should().BeEmpty();
        (await Resources.ListAgencyResourcesAsync(Zurich, Monday, Monday, CancellationToken.None)).Should().BeEmpty();
        (await Resources.ListAbsencesAsync(Monday, Monday, CancellationToken.None)).Should().BeEmpty();
        (await Resources.ListFunctionsAsync(CancellationToken.None)).Should().BeEmpty();
        (await Resources.ListAgenciesAsync(null, CancellationToken.None)).Should().BeEmpty();
        (await Resources.GetAgencyContactAsync(Agency, CancellationToken.None)).Should().BeNull();
    }

    // ---- IDispositionItemFunctions -----------------------------------------

    [Fact]
    public async Task Artikelfunktionen_kommen_gebuendelt_in_Paketen_zu_200()
    {
        var ids = Enumerable.Range(0, 230).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListItemFunctionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<ItemFunctionsDto>>(
                call.Arg<ListItemFunctionsByIds>().Ids.Select(id => new ItemFunctionsDto(id, Function, null)).ToList()));

        var result = await Items.GetAsync([.. ids, ids[1]], CancellationToken.None);
        _sender.ClearReceivedCalls();
        var none = await Items.GetAsync([], CancellationToken.None);

        result.Should().Equal(ids.Select(id => new DispoItemFunctions(id, Function, null)));
        none.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Scheitert_die_Abfrage_der_Artikel_bleibt_der_Bedarf_ohne_sie()
    {
        Fails<ListItemFunctionsByIds, ItemFunctionsDto>(new UnauthorizedError());

        (await Items.GetAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
    }

    // ---- IDispositionNames --------------------------------------------------

    [Fact]
    public async Task Kunden_Adressen_und_Dossiers_kommen_gebuendelt_und_in_Paketen()
    {
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();
        var address = Guid.NewGuid();
        _sender.Send(Arg.Any<ListCustomerOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<CustomerOptionDto>>(
                call.Arg<ListCustomerOptionsByIds>().Ids.Select(id => Customer(id, "Muster AG", 2, address)).ToList()));
        Returns<ListAddressOptionsByIds, AddressOptionDto>(Address(address, "Muster AG", "Zürich"));
        Returns<GetDossierSummaries, DossierSummaryDto>(
            Dossier(ids[0], 2026_0001, isActive: true, isDeleted: false),
            Dossier(ids[1], null, isActive: false, isDeleted: false),
            Dossier(ids[2], 2026_0003, isActive: true, isDeleted: true));

        var customers = await Names.GetCustomersAsync(ids, CancellationToken.None);
        var addresses = await Names.GetAddressesAsync([address, address], CancellationToken.None);
        var dossiers = await Names.GetDossiersAsync([ids[0], ids[1], ids[2]], CancellationToken.None);

        customers.Should().Equal(ids.Select(id => new DispoCustomer(id, "Muster AG", 2, address)));
        SentRequests().OfType<ListCustomerOptionsByIds>().Select(query => query.Ids.Count).Should().Equal(200, 1);
        addresses.Should().Equal(new DispoAddress(address, "Muster AG", "Zürich"));
        SentRequests().OfType<ListAddressOptionsByIds>().Should().ContainSingle().Which.Ids.Should().Equal(address);
        dossiers.Should().Equal(
            new DispoDossier(ids[0], 2026_0001, true),
            new DispoDossier(ids[1], null, false),
            new DispoDossier(ids[2], 2026_0003, false));
    }

    [Fact]
    public async Task Der_Benutzer_kommt_mit_Bereich_und_Kontakt()
    {
        _sender.Send(new GetUserOption(User), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new UserOptionDto(User, "Dora Dispo", "dora", "DD", IsLocked: false, Zurich, LegacyId: null)));
        Returns<ListUserContactsByIds, UserContactDto>(
            new UserContactDto(User, "Dora Dispo", "Dora", "Dispo", "Disponentin", "044 000 00 10", string.Empty, "dora@example.test", IsDeleted: false));

        var user = await Names.GetUserAsync(User, CancellationToken.None);

        user.Should().Be(new DispoUser(User, "Dora Dispo", Zurich, "044 000 00 10", "dora@example.test"));
        SentRequests().OfType<ListUserContactsByIds>().Should().ContainSingle().Which.Ids.Should().Equal(User);
    }

    [Fact]
    public async Task Ohne_Kontaktangaben_bleiben_Telefon_und_Mail_leer_und_ein_unbekannter_Benutzer_ist_null()
    {
        var unknown = Guid.NewGuid();
        _sender.Send(new GetUserOption(User), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new UserOptionDto(User, "Dora Dispo", "dora", "DD", IsLocked: false, DepartmentId: null, LegacyId: null)));
        _sender.Send(new GetUserOption(unknown), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<UserOptionDto>(new NotFoundError("Benutzer", unknown)));
        Fails<ListUserContactsByIds, UserContactDto>(new UnauthorizedError());

        (await Names.GetUserAsync(User, CancellationToken.None)).Should().Be(new DispoUser(User, "Dora Dispo", null, string.Empty, string.Empty));
        (await Names.GetUserAsync(unknown, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Die_Bereiche_kommen_mit_Nummer_altem_Schluessel_Dispositionskennzeichen_und_Loeschmarke()
    {
        Returns<ListDepartmentOptions, DepartmentOption>(
            new DepartmentOption(Zurich, 4, 3, "ZH", "Zürich", IsSchedulingDepartment: true, IsDeleted: false, [], []),
            new DepartmentOption(Basel, null, 58, "BS", "Basel", IsSchedulingDepartment: false, IsDeleted: true, [], []));

        var departments = await Names.GetDepartmentsAsync(CancellationToken.None);

        departments.Should().Equal(
            new DispoDepartment(Zurich, 3, "Zürich", true, LegacyId: 4),
            new DispoDepartment(Basel, 58, "Basel", false, IsDeleted: true));
        SentRequests().Should().ContainSingle().Which.Should().Be(new ListDepartmentOptions(IncludeDeleted: true));
    }

    [Fact]
    public async Task Scheitert_eine_Abfrage_der_Namen_bleiben_sie_leer()
    {
        var error = new UnauthorizedError();
        Fails<ListCustomerOptionsByIds, CustomerOptionDto>(error);
        Fails<ListAddressOptionsByIds, AddressOptionDto>(error);
        Fails<GetDossierSummaries, DossierSummaryDto>(error);
        Fails<ListDepartmentOptions, DepartmentOption>(error);

        (await Names.GetCustomersAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await Names.GetAddressesAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await Names.GetDossiersAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await Names.GetDepartmentsAsync(CancellationToken.None)).Should().BeEmpty();
    }

    // ---- Einstellungen ------------------------------------------------------

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben()
    {
        var options = DispositionConfiguration.Read(IntegrationTestServices.Configuration());

        options.Should().BeEquivalentTo(new DispositionOptions());
    }

    [Fact]
    public void Die_Einstellungen_werden_aus_Helios_Disposition_gelesen()
    {
        var options = DispositionConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Disposition:PartnerDepartments:0:0", "4"),
            ("Helios:Disposition:PartnerDepartments:0:1", "58"),
            ("Helios:Disposition:PartnerDepartments:1:0", "7"),
            ("Helios:Disposition:PartnerDepartments:1:1", "9"),
            ("Helios:Disposition:ConflictPolicy", "block"),
            ("Helios:Disposition:DefaultStartTime", "06:30"),
            ("Helios:Disposition:DefaultStopTime", "19:00"),
            ("Helios:Disposition:UntimedLimit", "250")));

        options.PartnerDepartments.Should().Equal(new DispositionDepartmentPair(4, 58), new DispositionDepartmentPair(7, 9));
        options.ConflictPolicy.Should().Be(DispositionConflictPolicy.Block);
        options.DefaultStartTime.Should().Be(new TimeOnly(6, 30));
        options.DefaultStopTime.Should().Be(new TimeOnly(19, 0));
        options.UntimedLimit.Should().Be(250);
        options.PartnerKeysOf(58).Should().Equal(4);
    }

    [Theory]
    [InlineData("Helios:Disposition:ConflictPolicy", "Ignore")]
    [InlineData("Helios:Disposition:DefaultStartTime", "sieben")]
    [InlineData("Helios:Disposition:DefaultStartTime", "19:00")]
    [InlineData("Helios:Disposition:UntimedLimit", "0")]
    [InlineData("Helios:Disposition:UntimedLimit", "viele")]
    [InlineData("Helios:Disposition:PartnerDepartments:0:0", "4")]
    [InlineData("Helios:Disposition:PartnerDepartments:0", "4-58")]
    public void Eine_ungueltige_Einstellung_bricht_den_Start_ab(string key, string value)
    {
        var read = () => DispositionConfiguration.Read(IntegrationTestServices.Configuration((key, value)));

        read.Should().Throw<InvalidOperationException>().WithMessage("Helios:Disposition*");
    }

    [Fact]
    public void Ein_Paar_aus_zweimal_demselben_Bereich_ist_ungueltig()
    {
        var read = () => DispositionConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Disposition:PartnerDepartments:0:0", "4"),
            ("Helios:Disposition:PartnerDepartments:0:1", "4")));

        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Der_Kurzname_der_Ports_folgt_dem_Vertrag()
    {
        IntegrationErrors.Unavailable(UnavailableDispositionOrderGateway.PortName).Metadata[BusinessRuleError.RuleMetadataKey]
            .Should().Be("integration.disposition_order_gateway.unavailable");
    }

    private static CustomerOptionDto Customer(Guid id, string name, int priority, Guid? addressId) =>
        (CustomerOptionDto)Sample(typeof(CustomerOptionDto), new Dictionary<string, object?>
        {
            ["Id"] = id, ["Name"] = name, ["Priority"] = priority, ["AddressId"] = addressId,
        });

    private static AddressOptionDto Address(Guid id, string displayName, string city) =>
        (AddressOptionDto)Sample(typeof(AddressOptionDto), new Dictionary<string, object?>
        {
            ["Id"] = id, ["DisplayName"] = displayName, ["City"] = city,
        });

    private static DossierSummaryDto Dossier(Guid id, long? number, bool isActive, bool isDeleted) =>
        (DossierSummaryDto)Sample(typeof(DossierSummaryDto), new Dictionary<string, object?>
        {
            ["Id"] = id, ["Number"] = number, ["IsActive"] = isActive, ["IsDeleted"] = isDeleted,
        });

    /// <summary>
    /// Baut einen Datensatz eines fremden Moduls über seinen Hauptkonstruktor: die genannten Werte,
    /// für alles andere eine harmlose Vorgabe. So bricht der Test nicht, wenn ein Modul seiner
    /// Auswahlzeile ein Feld anfügt, das die Disposition nicht liest.
    /// </summary>
    private static object Sample(Type type, Dictionary<string, object?> values)
    {
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var arguments = constructor.GetParameters()
            .Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : Default(parameter.ParameterType))
            .ToArray();
        return constructor.Invoke(arguments);
    }

    private static object? Default(Type type)
    {
        if (type == typeof(string))
        {
            return string.Empty;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        }

        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        return type.GetConstructors().Any(candidate => candidate.GetParameters().Length == 0)
            ? Activator.CreateInstance(type)
            : null;
    }
}
