#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Katalog der 16 Auswertungen (Entwurf 2.10, 4.9, 8.4).</summary>
public sealed class WmsReportCatalogTests
{
    [Fact]
    public void Sechzehn_Auswertungen_L01_bis_L16_mit_Mappe_aus_XS_Lager()
    {
        var all = WmsReportCatalog.All;

        all.Select(definition => definition.Code).Should().Equal(Enumerable.Range(1, 16).Select(number => $"L{number:D2}"));
        all.Select(definition => (int)definition.Kind).Should().Equal(Enumerable.Range(1, 16));
        all.Should().OnlyContain(definition => definition.LegacyWorkbook.StartsWith("XS_Lager\\", StringComparison.Ordinal) && definition.LegacyWorkbook.EndsWith(".xlsx", StringComparison.Ordinal));
        all.Should().OnlyContain(definition => definition.Filters.Contains(WmsReportFilterField.Client) && definition.Columns.Count > 0);
        all.SelectMany(definition => definition.Columns.Select(column => (definition.Code, column.Key))).Should().OnlyHaveUniqueItems();
        all.Where(definition => definition.HasDynamicColumns).Select(definition => definition.Code).Should().Equal("L01");
    }

    [Fact]
    public void Kein_Spaltenkopf_heisst_nur_Paletten_und_die_Schluessel_nennen_die_Zaehlweise()
    {
        var columns = WmsReportCatalog.All.SelectMany(definition => definition.Columns).ToList();

        columns.Should().NotContain(column => column.Header.Trim() == "Paletten");
        columns.Select(column => column.Key).Should().NotContain(["pallets", "occupiedBins"]);
        WmsReportCatalog.Get(WmsReportKind.PalletsTotal).Columns.Single().Should().Be(new WmsReportColumnDto("serialPallets", "Paletten (Seriennummern)", WmsReportValueKind.Integer, 24));
        WmsReportCatalog.Get(WmsReportKind.PalletsByLocationAtDate).Columns.Select(column => column.Key).Should().Equal("locationCount", "serialPallets", "itemCount");
        WmsReportCatalog.Get(WmsReportKind.PalletsAtDate).Columns.Single().Header.Should().Be("Paletten (Lagerjournal)");
        WmsReportCatalog.JournalPalletsNote.Should().Contain("Paletten (Seriennummern)");
    }

    [Fact]
    public void Schreibfehler_der_Mappen_sind_berichtigt()
    {
        var headers = WmsReportCatalog.All.SelectMany(definition => definition.Columns).Select(column => column.Header).ToList();

        headers.Should().NotContain(["Sierien-Nr", "Artikle-Nr", "Mandant", "ID"]);
        WmsReportCatalog.Get(WmsReportKind.SerialStatus).Columns.Select(column => column.Header).Should().Contain("Serien-Nr");
        WmsReportCatalog.Get(WmsReportKind.BinInformation).Columns.Select(column => column.Header).Should().Contain(["Artikel-Nr", "Lagerkunde"]);
        WmsReportCatalog.Get(WmsReportKind.Turnover).Columns.Last().Kind.Should().Be(WmsReportValueKind.Percent);
    }

    [Fact]
    public void Registrierung_traegt_alle_16_Auswertungen_einmal_ein()
    {
        var services = new ServiceCollection();

        services.AddWmsDeskReports();
        services.AddWmsDeskReports();

        services.Where(descriptor => descriptor.ServiceType == typeof(IWmsReport)).Should().HaveCount(16);
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(WmsReportSettings));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsReportStore));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsReportCommandTimeout)
            && descriptor.ImplementationType == typeof(WmsReportCommandTimeout)
            && descriptor.Lifetime == ServiceLifetime.Scoped);
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(WmsReportSettingsStartupCheck));
        WmsReportSettings.Default.MaxExportRows.Should().Be(100_000);
        WmsReportSettings.Default.ExportCommandTimeoutSeconds.Should().Be(600);
    }

    [Fact]
    public async Task Einstellungen_aus_Desk_Reports_der_Konfiguration_des_Hosts()
    {
        // Entwurf 3.4: Helios:Warehouse:Wms:Desk:Reports wirkt; der Host trägt nur seine IConfiguration ein.
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration(("MaxExportRows", " 5000 "), ("PageSize", "50"), ("ExportCommandTimeoutSeconds", "1200")));
        services.AddWmsDeskReports();
        await using var provider = services.BuildServiceProvider();

        await provider.GetServices<IHostedService>().OfType<WmsReportSettingsStartupCheck>().Single().StartAsync(CancellationToken.None);
        var settings = provider.GetRequiredService<WmsReportSettings>();

        settings.MaxExportRows.Should().Be(5_000);
        settings.PageSize.Should().Be(50);
        settings.ExportCommandTimeoutSeconds.Should().Be(1_200);
        WmsReportSettingsReader.Read(null).Should().Be(WmsReportSettings.Default);
        WmsReportSettingsReader.Read(Configuration()).Should().Be(WmsReportSettings.Default, "ohne Abschnitt gelten die Vorgaben");
    }

    [Theory]
    [InlineData("MaxExportRows", "0")]
    [InlineData("MaxExportRows", "1000001")]
    [InlineData("PageSize", "1001")]
    [InlineData("PageSize", "viele")]
    [InlineData("ExportCommandTimeoutSeconds", "29")]
    [InlineData("ExportCommandTimeoutSeconds", "3601")]
    public async Task Unzulaessiger_Wert_verhindert_den_Start_und_nennt_den_Schluessel(string key, string value)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration((key, value)));
        services.AddWmsDeskReports();
        await using var provider = services.BuildServiceProvider();
        var check = provider.GetServices<IHostedService>().OfType<WmsReportSettingsStartupCheck>().Single();

        var start = () => check.StartAsync(CancellationToken.None);

        var message = (await start.Should().ThrowAsync<InvalidOperationException>()).Which.Message;
        message.Should().Contain(WmsReportSettings.SectionName + ":" + key);
        message.Should().NotContain("viele", "die Meldung nennt den Schlüssel, nie den Wert");
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(entry => new KeyValuePair<string, string?>(WmsReportSettings.SectionName + ":" + entry.Key, entry.Value)))
            .Build();
}
#endif
