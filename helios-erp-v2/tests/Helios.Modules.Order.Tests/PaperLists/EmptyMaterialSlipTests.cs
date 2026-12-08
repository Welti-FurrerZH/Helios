using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Maske «Materialschein (leer) drucken», die Angaben für die Oberfläche und die Registrierung
/// (Entwurf Materialschein MS-11, 5, 8.3; F-Ms-02, F-Ms-03).
/// </summary>
public sealed class EmptyMaterialSlipTests : PaperListTestBase
{
    private static readonly string[] Rights = [PaperListPermissions.EmptyMaterialSlipsView];

    private PrintEmptyMaterialSlipsHandler Handler(OrderTestUser? user = null) => new(Builder, Merger, Catalog, Users, user ?? User(Rights));

    private static List<string> Errors(int copies) =>
        new PrintEmptyMaterialSlipsValidator().Validate(new PrintEmptyMaterialSlips(copies)).Errors.Select(error => error.ErrorMessage).ToList();

    private void SeedCatalog()
    {
        Catalog.Items.Add(new EmptySlipItem(Guid.NewGuid(), "V-100", "Kartonschachtel", PriceLineKind.Sales));
        Catalog.Items.Add(new EmptySlipItem(Guid.NewGuid(), "M-200", "Kleiderbox", PriceLineKind.Rent));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    [InlineData(-3, false)]
    public void Die_Anzahl_Kopien_liegt_zwischen_1_und_50(int copies, bool allowed)
    {
        if (allowed)
        {
            Errors(copies).Should().BeEmpty();
        }
        else
        {
            Errors(copies).Should().Equal("Die Anzahl Kopien liegt zwischen 1 und 50.");
        }
    }

    [Fact]
    public async Task Ein_Exemplar_ist_das_Papier_selbst_mit_den_Artikeln_des_Katalogs()
    {
        SeedCatalog();

        var result = await Handler().Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[leer]");
        result.Value.FileName.Should().Be("Materialschein-leer.pdf");
        result.Value.PageCount.Should().Be(1);
        result.Value.Warnings.Should().BeEmpty();
        Merger.Calls.Should().BeEmpty();
        Catalog.LastLanguage.Should().Be("de");
        Builder.BlankItems.Should().BeEquivalentTo(
            Catalog.Items.Select(item => new { item.ItemId, item.Number, item.Name, item.Kind }),
            options => options.WithStrictOrdering());
    }

    /// <summary>
    /// Berichtigt F-Ms-03: Im Original wirkt «Anzahl Kopien» nicht (der Druckbaustein wertet
    /// <c>NumberOfCopies</c> nicht aus, <c>B/clsOrder.cs:1044</c>).
    /// </summary>
    [Fact]
    public async Task Mehrere_Kopien_sind_dasselbe_Exemplar_n_mal_in_einem_PDF()
    {
        SeedCatalog();

        var result = await Handler().Handle(new PrintEmptyMaterialSlips(3), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        FakePaperBuilder.Text(result.Value.Content).Should().Be("[leer][leer][leer]");
        result.Value.PageCount.Should().Be(3);
        result.Value.FileName.Should().Be("Materialschein-leer.pdf");
        Builder.BlankCalls.Should().Be(1, "das Exemplar entsteht einmal");
        var call = Merger.Calls.Should().ContainSingle().Subject;
        call.Pdfs.Should().HaveCount(3);
        call.Pdfs.Should().OnlyContain(pdf => ReferenceEquals(pdf, call.Pdfs[0]), "dasselbe Array zählt für den Merger nur einmal");
        call.Title.Should().Be("Materialschein (leer)");
    }

    /// <summary>Berichtigt F-Ms-02: Im Original stammen die Kopftexte fest vom Bereich mit Schlüssel 4 (303).</summary>
    [Fact]
    public async Task Der_Briefkopf_folgt_dem_Bereich_des_Benutzers()
    {
        Users.Departments[Anna] = Bern;

        await Handler().Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);

        Builder.BlankDepartmentId.Should().Be(Bern);
    }

    [Fact]
    public async Task Ohne_Bereich_oder_ohne_Systemverwaltung_gilt_das_Layout_der_Firma()
    {
        await Handler().Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);
        Builder.BlankDepartmentId.Should().BeNull();

        Users.Departments[Anna] = Bern;
        Users.IsAvailable = false;
        await Handler().Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);
        Builder.BlankDepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Artikelstamm_entsteht_der_Schein_mit_Hinweis()
    {
        var handler = new PrintEmptyMaterialSlipsHandler(Builder, Merger, new UnavailableEmptySlipItemCatalog(), new UnavailablePaperListUsers(), User(Rights));

        var result = await handler.Handle(new PrintEmptyMaterialSlips(2), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        Builder.BlankItems.Should().BeEmpty();
        result.Value.Warnings[0].Should().Be("Der Artikelstamm ist nicht angeschlossen; der Schein entsteht ohne Materialliste.");
        result.Value.PageCount.Should().Be(2);
    }

    [Fact]
    public async Task Scheitert_der_Katalog_entsteht_kein_Schein()
    {
        Catalog.Failure = new UnauthorizedError();

        var result = await Handler().Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        Builder.BlankCalls.Should().Be(0);
    }

    [Fact]
    public async Task Scheitert_das_Aneinanderhaengen_meldet_es_die_Regel_nicht_druckbar()
    {
        Merger.FailWith = "Zu viele Dateien.";

        var result = await Handler().Handle(new PrintEmptyMaterialSlips(2), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Das PDF lässt sich nicht erstellen: Zu viele Dateien.");
        RuleOf(result).Should().Be(OrderPaperBuilder.NotPrintableRule);
    }

    [Fact]
    public async Task R01_Der_leere_Schein_verlangt_sein_eigenes_Recht()
    {
        var result = await Handler(User(PaperListPermissions.DeliveryNotesView, PaperListPermissions.DeliveryNotesEdit, PaperListPermissions.MaterialSlipsView))
            .Handle(new PrintEmptyMaterialSlips(1), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.emptymaterialslips.view");
        Builder.BlankCalls.Should().Be(0);
    }

    // ---- Angaben für die Oberfläche -----------------------------------------------------------

    private GetPaperListCapabilitiesHandler Capabilities(OrderTestUser user) => new(Users, Dossiers, Catalog, user);

    [Fact]
    public async Task Capabilities_Sachbearbeiter_sieht_nur_Bereitstellen()
    {
        var result = await Capabilities(Clerk()).Handle(new GetPaperListCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new PaperListCapabilitiesDto(
            CanMarkReady: true,
            CanSetLocation: false,
            OwnDepartmentId: null,
            IsDepartmentFixed: false,
            Dossiers: true,
            EmptySlipItems: true));
    }

    /// <summary>R-02, R-03: Die Ansicht Standort verlangt beide Rechte; wer sie hat, wählt die Ansicht.</summary>
    [Fact]
    public async Task Capabilities_Disponent_hat_beide_Ansichten_und_einen_festen_Bereich()
    {
        Users.Departments[Anna] = Zurich;

        var result = await Capabilities(Dispatcher()).Handle(new GetPaperListCapabilities(), CancellationToken.None);

        result.Value.CanMarkReady.Should().BeTrue();
        result.Value.CanSetLocation.Should().BeTrue();
        result.Value.OwnDepartmentId.Should().Be(Zurich);
        result.Value.IsDepartmentFixed.Should().BeTrue("L-12: kein Administrator und eigener Bereich bekannt");
    }

    [Fact]
    public async Task Capabilities_Recht_der_Tafel_allein_oeffnet_die_Ansicht_Standort_nicht()
    {
        var result = await Capabilities(User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.SetLocation))
            .Handle(new GetPaperListCapabilities(), CancellationToken.None);

        result.Value.CanMarkReady.Should().BeFalse();
        result.Value.CanSetLocation.Should().BeFalse();
    }

    [Fact]
    public async Task Capabilities_Administrator_kennt_seinen_Bereich_ist_aber_nicht_festgelegt()
    {
        Users.Departments[Anna] = Zurich;

        var result = await Capabilities(Administrator(PaperListPermissions.OrderSlipsView)).Handle(new GetPaperListCapabilities(), CancellationToken.None);

        result.Value.OwnDepartmentId.Should().Be(Zurich);
        result.Value.IsDepartmentFixed.Should().BeFalse();
    }

    [Fact]
    public async Task Capabilities_melden_fehlende_Anschluesse()
    {
        Dossiers.IsAvailable = false;
        Catalog.IsAvailable = false;
        Users.IsAvailable = false;
        Users.Departments[Anna] = Zurich;

        var result = await Capabilities(User(PaperListPermissions.EmptyMaterialSlipsView)).Handle(new GetPaperListCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new PaperListCapabilitiesDto(false, false, null, false, false, false));
    }

    [Fact]
    public async Task Capabilities_verlangen_eine_Anmeldung_und_ein_Recht_einer_der_vier_Masken()
    {
        var anonymous = await Capabilities(OrderTestUser.Anonymous()).Handle(new GetPaperListCapabilities(), CancellationToken.None);
        var stranger = await Capabilities(User("order.orders.view", PaperListPermissions.SetLocation)).Handle(new GetPaperListCapabilities(), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        stranger.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        Users.Calls.Should().Be(0);
    }

    // ---- Registrierung und Ersatz-Umsetzungen -------------------------------------------------

    [Fact]
    public void AddOrderPaperLists_traegt_die_Ersatz_Umsetzungen_ein_und_ueberschreibt_nichts()
    {
        var services = new ServiceCollection().AddOrderPaperLists();

        services.Should().HaveCount(2);
        services.Single(descriptor => descriptor.ServiceType == typeof(IEmptySlipItemCatalog)).ImplementationType.Should().Be<UnavailableEmptySlipItemCatalog>();
        services.Single(descriptor => descriptor.ServiceType == typeof(IPaperListUsers)).ImplementationType.Should().Be<UnavailablePaperListUsers>();
        services.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped);

        var replaced = new ServiceCollection();
        replaced.AddScoped<IPaperListUsers, FakePaperListUsers>();
        replaced.AddOrderPaperLists();
        replaced.Single(descriptor => descriptor.ServiceType == typeof(IPaperListUsers)).ImplementationType.Should().Be<FakePaperListUsers>();
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzungen_melden_nicht_verfuegbar_und_liefern_nichts()
    {
        var catalog = new UnavailableEmptySlipItemCatalog();
        var users = new UnavailablePaperListUsers();

        catalog.IsAvailable.Should().BeFalse();
        users.IsAvailable.Should().BeFalse();
        var items = await catalog.ListAsync("de", CancellationToken.None);
        items.IsSuccess.Should().BeTrue();
        items.Value.Should().BeEmpty();
        (await users.GetDepartmentIdAsync(Anna, CancellationToken.None)).Should().BeNull();
    }
}
