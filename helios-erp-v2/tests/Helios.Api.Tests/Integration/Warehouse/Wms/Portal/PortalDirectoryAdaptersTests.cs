using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse.Wms.Portal;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Adapter der Portal-Ports für Typwerte, Mitarbeitende und Länder (Entwurf «Kundenportal» 8.3, Ports P-WP1 bis P-WP3).
/// </summary>
/// <remarks>
/// Bis der Koordinator <c>AddWarehouseWmsPortalIntegration</c> in <c>WmsIntegrationRegistration.cs</c> einträgt, ruft der
/// Test die Registrierung selbst auf (<c>Replace</c>; danach ändert das nichts mehr).
/// </remarks>
public sealed class PortalDirectoryAdaptersTests : IDisposable
{
    private static readonly Guid FirstId = Guid.Parse("0190a000-0000-7000-8000-0000000003a1");
    private static readonly Guid SecondId = Guid.Parse("0190a000-0000-7000-8000-0000000003a2");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public PortalDirectoryAdaptersTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        services.AddWarehouseWmsPortalIntegration();
        services.AddWarehouseWmsPortalIntegration();
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static UserContactDto Contact(Guid id, string email, bool deleted = false) =>
        new(id, "Muster Anna", "Anna", "Muster", "Disposition", "044 000 00 00", string.Empty, email, deleted);

    private static CountryOptionDto Country(string iso, string name, bool deleted = false) =>
        new(FirstId, 41, iso, iso + "X", iso, 756, "+41", name, deleted, []);

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Port<IPortalTypeDirectory>().IsAvailable.Should().BeTrue();
        Port<IPortalStaffDirectory>().IsAvailable.Should().BeTrue();
        Port<IPortalCountryDirectory>().IsAvailable.Should().BeTrue();
        Port<IPortalTypeDirectory>().GetType().Name.Should().Be("PortalTypeDirectoryAdapter");
    }

    [Fact]
    public async Task Typwerte_nach_Nummer_ohne_geloeschte_in_der_Sprache()
    {
        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>(
            [
                new TypeValueItem(FirstId, 1, "Palette", "PAL", IsDeleted: false),
                new TypeValueItem(SecondId, 2, "Alt", "ALT", IsDeleted: true),
            ])));

        var values = await Port<IPortalTypeDirectory>().ListAsync(1610, " FR ", CancellationToken.None);

        values.Should().Equal(new PortalTypeValue(1, "Palette", "PAL"));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListTypeValues(1610, "fr", TypeValueOrder.Number));
    }

    [Fact]
    public async Task Unbekannte_Sprache_fragt_ohne_Sprache_also_Deutsch()
    {
        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>([])));

        await Port<IPortalTypeDirectory>().ListAsync(1610, "xx", CancellationToken.None);

        _sender.ReceivedCalls().Single().GetArguments()[0].Should().Be(new ListTypeValues(1610, null, TypeValueOrder.Number));
    }

    [Fact]
    public async Task Fehlende_Gruppe_ergibt_eine_leere_Liste_andere_Fehler_werfen()
    {
        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<TypeValueItem>>(new NotFoundError("Typgruppe", 1610))));

        (await Port<IPortalTypeDirectory>().ListAsync(1610, "de", CancellationToken.None)).Should().BeEmpty();

        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<TypeValueItem>>(new BusinessRuleError("x", "kaputt"))));

        var act = () => Port<IPortalTypeDirectory>().ListAsync(1610, "de", CancellationToken.None);
        await act.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task Mitarbeitende_in_Bloecken_ohne_geloeschte_mit_getrimmter_E_Mail()
    {
        var ids = Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var query = call.Arg<ListUserContactsByIds>();
                return Task.FromResult(Result.Ok<IReadOnlyList<UserContactDto>>(
                    query.Ids.Select((id, index) => Contact(id, " dispo@example.test ", deleted: index == 0)).ToList()));
            });

        var contacts = await Port<IPortalStaffDirectory>().GetContactsAsync(ids, CancellationToken.None);

        _sender.ReceivedCalls().Should().HaveCount(2, "höchstens 200 Ids je Abfrage");
        contacts.Should().HaveCount(248);
        contacts.Should().OnlyContain(contact => contact.Email == "dispo@example.test");
    }

    [Fact]
    public async Task Ohne_Anmeldung_gehen_die_Mails_ohne_Kopie()
    {
        _sender.Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<UserContactDto>>(new UnauthorizedError())));

        var contacts = await Port<IPortalStaffDirectory>().GetContactsAsync([FirstId], CancellationToken.None);

        contacts.Should().BeEmpty();
    }

    [Fact]
    public async Task Laender_ohne_geloeschte_in_der_Sprache()
    {
        _sender.Send(Arg.Any<ListCountryOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CountryOptionDto>>([Country("CH", "Suisse"), Country("YU", "Yougoslavie", deleted: true)])));

        var countries = await Port<IPortalCountryDirectory>().ListAsync("fr", CancellationToken.None);

        countries.Should().Equal(new PortalCountry(FirstId, 41, "CH", "Suisse"));
        _sender.ReceivedCalls().Single().GetArguments()[0].Should().Be(new ListCountryOptions("fr"));
    }
}
