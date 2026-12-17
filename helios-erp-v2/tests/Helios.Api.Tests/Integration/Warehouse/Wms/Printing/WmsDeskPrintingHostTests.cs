using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse.Wms.Printing;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Application.Integration.WmsPrint;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Printing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Printing;

/// <summary>
/// Paket OD im Host: Einstellungen <c>Helios:Warehouse:Wms:Desk</c>, Adapter P-WD1 zum Auftrag, Registrierung jedes
/// Handlers mit den zwei Zeilen des Koordinators und Seitenzahlen mit dem echten Satz. Werte erfunden.
/// </summary>
public sealed class WmsDeskPrintingHostTests
{
    private static readonly Guid OrderId = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");
    private static readonly Guid TaskId = Guid.Parse("0193a5c0-0000-7000-8000-00000000e002");

    // ---- Einstellungen ------------------------------------------------------------------------

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben_gesetzte_Werte_werden_gelesen()
    {
        WmsDeskConfiguration.Read(IntegrationTestServices.Configuration()).Should().Be(WmsDeskSettings.Default);

        var settings = WmsDeskConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Warehouse:Wms:Desk:Labels:Serial:WidthMm", "62"),
            ("Helios:Warehouse:Wms:Desk:Labels:Serial:HeightMm", "50.5"),
            ("Helios:Warehouse:Wms:Desk:Labels:Bin:WidthMm", "150"),
            ("Helios:Warehouse:Wms:Desk:Labels:MaxPerPrint", "500"),
            ("Helios:Warehouse:Wms:Desk:DeliveryNote:StoreAtTaskByDefault", "false")));

        settings.Should().Be(new WmsDeskSettings(new WmsLabelSize(62, 50.5), new WmsLabelSize(150, 65), 500, false));
    }

    [Theory]
    [InlineData("Labels:Serial:WidthMm", "20", "Labels:Serial:WidthMm muss zwischen 50 und 420 mm liegen")]
    [InlineData("Labels:Bin:HeightMm", "breit", "Labels:Bin:HeightMm muss eine gültige Zahl")]
    [InlineData("Labels:MaxPerPrint", "0", "Labels:MaxPerPrint muss zwischen 1 und 10000 liegen")]
    [InlineData("DeliveryNote:StoreAtTaskByDefault", "vielleicht", "DeliveryNote:StoreAtTaskByDefault muss")]
    public void Ungueltige_Werte_brechen_den_Start_mit_Meldung_ab(string key, string value, string message)
    {
        var read = () => WmsDeskConfiguration.Read(IntegrationTestServices.Configuration(($"Helios:Warehouse:Wms:Desk:{key}", value)));

        read.Should().Throw<InvalidOperationException>().WithMessage($"Helios:Warehouse:Wms:Desk:{message}*");
    }

    // ---- Adapter P-WD1 ------------------------------------------------------------------------

    [Fact]
    public async Task Adapter_reicht_die_Abfrage_des_Auftrags_durch_und_bildet_die_Felder_ab()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<GetWmsTaskPaperFacts>(query => query.OrderId == OrderId && query.TaskId == TaskId), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new WmsTaskPaperFactsDto(
                OrderId, 30000001, "Ausstellung", 20261201001, Guid.Empty, Guid.Empty, "it", "Muster Anna", "Beispiel Hans", "044 111 11 11",
                "Kontakt Eva", "044 000 00 00", TaskId, 2, "Abholung", new DateOnly(2026, 12, 18), null, new TimeOnly(6, 30), null,
                "", true, "", "Vorsicht", [new WmsPaperAddressDto(1, "8000", "Zürich", "Lagerstrasse 1")])));
        using var provider = Adapter(sender);
        using var scope = provider.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IWmsTaskPaperSource>();

        var result = await source.GetAsync(OrderId, TaskId, CancellationToken.None);

        source.IsAvailable.Should().BeTrue();
        source.GetType().Name.Should().Be("WmsTaskPaperSourceAdapter");
        result.Value.Should().BeEquivalentTo(new { OrderNumber = 30000001, TaskNumber = 2, CustomerLanguage = "it", IsShownInScheduling = true });
        result.Value.Addresses.Should().Equal(new WmsPaperAddress(1, "8000", "Zürich", "Lagerstrasse 1"));
        provider.GetRequiredService<WmsDeskSettings>().Should().Be(WmsDeskSettings.Default);
    }

    [Fact]
    public async Task Adapter_gibt_Fehler_des_Auftrags_unveraendert_weiter()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<GetWmsTaskPaperFacts>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<WmsTaskPaperFactsDto>(new NotFoundError("Etappe", TaskId)));
        using var provider = Adapter(sender);
        using var scope = provider.CreateScope();

        var result = await scope.ServiceProvider.GetRequiredService<IWmsTaskPaperSource>().GetAsync(OrderId, TaskId, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Registrierung ------------------------------------------------------------------------

    [Fact]
    public void Mit_den_Zeilen_des_Koordinators_baut_der_Container_jeden_Handler_des_WMS_Drucks()
    {
        var services = HostServices.Create();
        services.AddWmsDeskPrinting();
        services.AddWarehouseWmsDeskIntegration(IntegrationTestServices.Configuration());
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        var handlers = typeof(PrintWmsDeliveryNoteHandler).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Namespace == typeof(PrintWmsDeliveryNoteHandler).Namespace)
            .Append(typeof(GetWmsTaskPaperFactsHandler))
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
                .Select(contract => (Handler: type, Contract: contract)))
            .ToList();
        var failures = new List<string>();
        foreach (var (handler, contract) in handlers)
        {
            try
            {
                var instance = scope.ServiceProvider.GetService(contract);
                if (instance?.GetType() != handler)
                {
                    failures.Add($"{handler.Name}: {instance?.GetType().Name ?? "nicht eingetragen"}");
                }
            }
            catch (InvalidOperationException exception)
            {
                failures.Add($"{handler.Name}: {exception.Message}");
            }
        }

        handlers.Should().HaveCount(6, "Lieferschein, drei Etikettenarten, Fähigkeiten, Angebot des Auftrags");
        failures.Should().BeEmpty();
        scope.ServiceProvider.GetRequiredService<IWmsTaskPaperSource>().GetType().Name.Should().Be("WmsTaskPaperSourceAdapter");
        scope.ServiceProvider.GetRequiredService<IWmsOrderConfirmationDocument>().Should().BeOfType<WmsOrderConfirmationDocument>();
    }

    // ---- Satz mit dem echten Renderer ---------------------------------------------------------

    [Fact]
    public async Task Ein_Etikett_je_Seite_im_Format_der_Einstellungen()
    {
        using var provider = Renderer(out var renderer);
        var serials = Enumerable.Range(1, 3).Select(index => new WmsSerialLabel($"00000017-0000000{index}", "ART-1", "Tisch Eiche hell", "GM")).ToList();
        var bins = new[] { new WmsBinLabel("WF-00-01-01", "00"), new WmsBinLabel("WF-01-01-02", "01") };

        var serialPdf = await renderer.RenderAsync(WmsLabelFactory.SerialLabels(serials, WmsDeskSettings.Default.SerialLabel));
        var binPdf = await renderer.RenderAsync(WmsLabelFactory.BinLabels(bins, WmsDeskSettings.Default.BinLabel));

        serialPdf.PageCount.Should().Be(3);
        binPdf.PageCount.Should().Be(2);
        serialPdf.Content.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Infoblatt_und_Lieferschein_lassen_sich_setzen()
    {
        using var provider = Renderer(out var renderer);
        var sheets = new[]
        {
            new WmsInfoSheet("ART-1", "Galerie Muster", "Tisch", 120m, 80m, 75m, "Rot", "Holz", null),
            new WmsInfoSheet("ART-2", "Galerie Muster", "Stuhl", null, null, null, "", "", null),
        };
        var paper = new WmsDeliveryNotePaper(
            new WmsTaskPaperFacts(
                OrderId, 30000001, "Ausstellung", 20261201001, Guid.NewGuid(), null, "de", "Muster Anna", "Beispiel Hans", "044 111 11 11",
                "Kontakt Eva", "044 000 00 00", TaskId, 1, "Anlieferung", new DateOnly(2026, 12, 18), null, new TimeOnly(6, 30), null,
                "", false, "<p>Hinterer <strong>Eingang</strong></p>", "Vorsicht Glas", [new WmsPaperAddress(1, "8000", "Zürich", "Lagerstrasse 1")]),
            new WmsClientPaperFacts(Guid.NewGuid(), 17, "Galerie Muster", null, "", ""),
            [.. Enumerable.Range(1, 60).Select(index => new WmsDeliveryNoteLine($"A-{index}", "Bild gerahmt", index, 1, "L", "Saal", 0, false, IsClientItem: true))],
            "de");

        var sheetPdf = await renderer.RenderAsync(WmsLabelFactory.InfoSheets(sheets, null));
        var notePdf = await renderer.RenderAsync(WmsDeliveryNoteFactory.Build(paper, WmsDeliveryNoteVariant.DeliveryNote, null, new DateOnly(2026, 12, 16)));

        sheetPdf.PageCount.Should().Be(2);
        notePdf.PageCount.Should().BeGreaterThan(1, "60 Zeilen laufen über die erste Seite");
    }

    [Fact]
    public async Task Viele_Etiketten_mit_dem_echten_Satz_in_Teilen_gesetzt_und_zusammengefuegt()
    {
        using var provider = Renderer(out var renderer);
        var merger = provider.GetRequiredService<IPdfMerger>();
        var clientId = Guid.NewGuid();
        var ids = Enumerable.Range(0, 450).Select(_ => Guid.NewGuid()).ToList();
        var lookup = Substitute.For<IWmsScanLookup>();
        lookup.FindManyAsync(default!, default).ReturnsForAnyArgs(call => (IReadOnlyList<WmsCodeInfo>)[.. call.Arg<IReadOnlyCollection<Guid>>()
            .Select(id => new WmsCodeInfo(id, "SN", Guid.NewGuid(), "ART-1", "Tisch", clientId, true, SerialState.Captured, null, "", null))]);
        var clients = Substitute.For<IWmsClientDirectory>();
        clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)new HashSet<Guid> { clientId });
        var serials = Substitute.For<IWmsSerialReader>();
        serials.ListLabelsAsync(default!, default).ReturnsForAnyArgs(
            [.. ids.Select((id, index) => new WmsSerialLabelDto(id, $"00000017-{index:D8}", new string('A', 38), new string('x', 50), "GM", false))]);
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.HasPermission(WmsPrintPermissions.ItemsView).Returns(true);
        var handler = new PrintWmsSerialLabelsHandler(lookup, clients, serials, renderer, merger, WmsDeskSettings.Default, user);

        var result = await handler.Handle(new PrintWmsSerialLabels(ids, false), CancellationToken.None);
        var bins = await renderer.RenderAsync(WmsLabelFactory.BinLabels(
            [.. Enumerable.Range(0, 450).Select(index => new WmsBinLabel($"WF-01-01-{index:D3}", "01"))], WmsDeskSettings.Default.BinLabel));

        result.Errors.Should().BeEmpty();
        result.Value.PageCount.Should().Be(450);
        bins.PageCount.Should().Be(450, "eine volle Teilgrösse der Lagerplatz-Etiketten bleibt unter 2'000 Bausteinen");
    }

    private static ServiceProvider Adapter(ISender sender)
    {
        var services = IntegrationTestServices.WithSender(sender);
        services.AddWarehouseWmsDeskIntegration(IntegrationTestServices.Configuration());
        return IntegrationTestServices.Build(services);
    }

    private static ServiceProvider Renderer(out IPdfRenderer renderer)
    {
        var services = new ServiceCollection();
        services.AddHeliosPrinting();
        var provider = services.BuildServiceProvider();
        renderer = provider.GetRequiredService<IPdfRenderer>();
        return provider;
    }
}
