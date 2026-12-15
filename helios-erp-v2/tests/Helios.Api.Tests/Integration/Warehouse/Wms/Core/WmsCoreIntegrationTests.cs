using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse;
using Helios.Api.Integration.Warehouse.Wms;
using Helios.Api.Integration.Warehouse.Wms.Core;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Core;

/// <summary>
/// Kern des WMS im Host (Paket WK): der Katalog-Dekorator vor dem Artikel-Adapter (Entwurf «WMS-Kern» 6.2, E-1) und
/// das Lesen der Einstellungen <c>Helios:Warehouse:Wms</c> (8.2). Alles über Ports aus dem Container.
/// </summary>
public sealed class WmsCoreIntegrationTests
{
    private const string Section = "Helios:Warehouse:Wms";

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly IWmsItemReader _reader = Substitute.For<IWmsItemReader>();

    private ServiceProvider Provider(bool withReader)
    {
        var configuration = IntegrationTestServices.Configuration();
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosWarehouseIntegration(configuration);
        services.AddWarehouseWmsIntegration(configuration);
        services.AddWarehouseWmsIntegration(configuration);
        if (withReader)
        {
            services.AddScoped(_ => _reader);
        }

        return IntegrationTestServices.Build(services);
    }

    private void ErpItems()
    {
        _sender.Send<Result<IReadOnlyList<ItemOptionDto>>>(Arg.Any<ListItemOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var query = call.Arg<ListItemOptionsByIds>();
                IReadOnlyList<ItemOptionDto> items = [.. query.Ids.Select(id => ErpItem(id))];
                return Task.FromResult(Result.Ok(items));
            });
    }

    private static ItemOptionDto ErpItem(Guid id)
    {
        var constructor = typeof(ItemOptionDto).GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var values = new Dictionary<string, object?>
        {
            ["Id"] = id, ["Number"] = "3100", ["Name"] = "Umzugskarton", ["GroupTypeNumber"] = 3, ["IsWarehouseRent"] = true, ["IsActive"] = true,
        };
        var arguments = constructor.GetParameters()
            .Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : Default(parameter.ParameterType))
            .ToArray();
        return (ItemOptionDto)constructor.Invoke(arguments);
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

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    private List<ListItemOptionsByIds> SentQueries() =>
        [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<ListItemOptionsByIds>()];

    [Fact]
    public async Task Kundenartikel_vom_Leser_der_Rest_vom_Artikel_Modul_Reihenfolge_bleibt()
    {
        var wms = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var erp = Guid.NewGuid();
        var group = Guid.NewGuid();
        _reader.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsItemSummary>>(
            [
                new WmsItemSummary(wms, Guid.NewGuid(), "A-100", "Bürostuhl", true, group, null, 2, IsWarehouseBox: true),
                new WmsItemSummary(deleted, Guid.NewGuid(), "A-200", "Tisch", false, IsDeleted: true),
            ]));
        ErpItems();
        using var provider = Provider(withReader: true);
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IWarehouseItemCatalog>();

        var items = await catalog.GetManyAsync([erp, wms, Guid.Empty, deleted, wms], "fr", CancellationToken.None);

        catalog.IsAvailable.Should().BeTrue();
        items.Select(item => item.Id).Should().Equal(erp, wms, deleted);
        items[1].Should().Be(new WarehouseItem(wms, "A-100", "Bürostuhl", 2, false, group, null, true, false, true, true));
        items[2].IsActive.Should().BeFalse("gelöschte Kundenartikel erscheinen in alten Belegen, sind aber nicht wählbar");
        items[0].IsWarehouseRent.Should().BeTrue();
        SentQueries().Should().ContainSingle().Which.Ids.Should().Equal(erp);
        await _reader.Received(1).GetManyAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { erp, wms, deleted })), "fr", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Leser_in_Abschnitten_zu_500()
    {
        var ids = Enumerable.Range(0, 1001).Select(_ => Guid.NewGuid()).ToList();
        _reader.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WmsItemSummary>>(
                [.. call.Arg<IReadOnlyCollection<Guid>>().Select(id => new WmsItemSummary(id, Guid.NewGuid(), "N", "Name", false))]));
        using var provider = Provider(withReader: true);
        using var scope = provider.CreateScope();

        var items = await scope.ServiceProvider.GetRequiredService<IWarehouseItemCatalog>().GetManyAsync(ids, "de", CancellationToken.None);

        items.Should().HaveCount(1001);
        _reader.ReceivedCalls().Select(call => ((IReadOnlyCollection<Guid>)call.GetArguments()[0]!).Count).Should().Equal(500, 500, 1);
        SentQueries().Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Leser_bleibt_der_Artikel_Adapter()
    {
        ErpItems();
        using var provider = Provider(withReader: false);
        using var scope = provider.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IWarehouseItemCatalog>();

        var items = await catalog.GetManyAsync([Guid.NewGuid()], "de", CancellationToken.None);

        catalog.GetType().Name.Should().Be("WarehouseItemCatalogAdapter");
        items.Should().ContainSingle();
    }

    [Fact]
    public void Einstellungen_mit_Vorgaben()
    {
        using var provider = Provider(withReader: false);

        var settings = provider.GetRequiredService<WmsSettings>();

        settings.HistoryEnabled.Should().BeTrue();
        settings.HistoryTime.Should().Be("23:00");
        settings.SyncIntervalMinutes.Should().Be(15);
        settings.UnboundedOrderGroups.Should().Equal("IET");
        settings.OpenRelocationWarnDays.Should().Be(2);
        settings.MaxPictureBytes.Should().Be(10_485_760);
        settings.FileStore.Should().Be("Database");
        settings.MonthDossierName.Should().Be("Lager Monatsdossier {0} {1}");
        settings.JournalPalletsRelocationAtBothBins.Should().BeFalse();
    }

    [Fact]
    public void Einstellungen_aus_der_Konfiguration_die_Liste_ersetzt_die_Vorgabe()
    {
        var settings = WmsConfiguration.Read(IntegrationTestServices.Configuration(
            ($"{Section}:HistoryEnabled", "false"),
            ($"{Section}:HistoryTime", " 22:30 "),
            ($"{Section}:SyncIntervalMinutes", "5"),
            ($"{Section}:UnboundedOrderGroups:0", "MUS"),
            ($"{Section}:UnboundedOrderGroups:1", " mus "),
            ($"{Section}:UnboundedOrderGroups:2", " "),
            ($"{Section}:OpenRelocationWarnDays", "0"),
            ($"{Section}:FileStore", "database"),
            ($"{Section}:JournalPalletsRelocationAtBothBins", "true")));

        settings.HistoryEnabled.Should().BeFalse();
        settings.HistoryTime.Should().Be("22:30");
        settings.SyncIntervalMinutes.Should().Be(5);
        settings.UnboundedOrderGroups.Should().Equal("MUS");
        settings.OpenRelocationWarnDays.Should().Be(0);
        settings.FileStore.Should().Be("Database");
        settings.JournalPalletsRelocationAtBothBins.Should().BeTrue();
        settings.UnboundedOrderGroupSet().Should().Contain("mus");
    }

    [Fact]
    public void Appsettings_json_rechnet_Umlagerungen_im_Lagerjournal_an_beiden_Faechern_C097()
    {
        // Nur appsettings.json: die Datei der Entwicklungsumgebung trägt lokale Zugangsdaten. Rot, bis der Koordinator
        // den Abschnitt Helios:Warehouse:Wms beim Zusammenführen von W5 einträgt (Entwurf «WMS-Kern» 8.2).
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var section = configuration.GetSection(Section);
        section.Exists().Should().BeTrue("der Abschnitt des WMS gehört in appsettings.json");
        section.GetValue<bool?>(nameof(WmsSettings.JournalPalletsRelocationAtBothBins))
            .Should().BeTrue("Entscheid C-097 vom 15.12.2026: ein umgelagertes Stück zählt nur am neuen Fach");

        var settings = WmsConfiguration.Read(configuration);
        settings.JournalPalletsRelocationAtBothBins.Should().BeTrue();
        WmsSettings.Default.JournalPalletsRelocationAtBothBins.Should().BeFalse("die Vorgabe im Code bleibt wie im Original");
    }

    [Theory]
    [InlineData("HistoryTime", "24:00")]
    [InlineData("HistoryTime", "23")]
    [InlineData("SyncIntervalMinutes", "0")]
    [InlineData("SyncIntervalMinutes", "1441")]
    [InlineData("OpenRelocationWarnDays", "-1")]
    [InlineData("MaxPictureBytes", "0")]
    [InlineData("MaxPictureBytes", "52428801")]
    [InlineData("FileStore", "Disk")]
    [InlineData("MonthDossierName", "Lager {0}")]
    [InlineData("MonthDossierName", "Lager {0} {1} {2}")]
    public void Ungueltige_Einstellungen_halten_den_Start_an(string key, string value)
    {
        var act = () => WmsConfiguration.Read(IntegrationTestServices.Configuration(($"{Section}:{key}", value)));

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{key}*");
    }
}
