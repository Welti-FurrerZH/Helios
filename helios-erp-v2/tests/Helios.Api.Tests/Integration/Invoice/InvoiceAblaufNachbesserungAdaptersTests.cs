using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Shared.Application.Errors;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Adapter Rechnung → Auftrag und Rückmeldung für die Nachbesserung des Pakets A-ablauf: letzte Änderung
/// der Positionen und Schonfrist der verrechneten Funktionen (offen 2), Funktionen an anderen Rechnungen
/// (offen 5). Übersetzen und bündeln, ohne Fachregel.
/// </summary>
public sealed class InvoiceAblaufNachbesserungAdaptersTests : IDisposable
{
    private static readonly Guid TaskA = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7203");
    private static readonly Guid Invoice = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7204");
    private static readonly Guid Packer = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7205");
    private static readonly Guid Driver = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7206");
    private static readonly Guid PackerItem = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7207");
    private static readonly DateTimeOffset Cutoff = new(2026, 11, 26, 8, 50, 0, TimeSpan.Zero);

    private readonly InvoiceAdapterTestServices _services = new();

    private IInvoiceOrderGateway Gateway => _services.Get<IInvoiceOrderGateway>();

    private IInvoiceFeedbackSource Feedback => _services.Get<IInvoiceFeedbackSource>();

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task Offen2_Positionen_einer_Rechnung_tragen_ihre_letzte_Aenderung()
    {
        var position = Guid.NewGuid();
        _services.Answer<ListInvoicePositions, IReadOnlyList<InvoicePositionLinkDto>>(_ => [new InvoicePositionLinkDto(position, TaskA, 35, Cutoff)]);

        var links = await Gateway.ListInvoicePositionsAsync(Invoice, CancellationToken.None);

        links.Value.Should().Equal(new InvoicePositionLink(position, 35, Cutoff));
        links.Value[0].IsUnchangedSince(Cutoff).Should().BeFalse();
        links.Value[0].IsUnchangedSince(Cutoff.AddSeconds(1)).Should().BeTrue();
    }

    [Fact]
    public async Task Offen2_Verrechnete_Funktionen_mit_Schonfrist()
    {
        _services.Answer<ListInvoicedReportedFunctions, IReadOnlyList<ReportedFunctionRef>>(_ => [new ReportedFunctionRef(TaskA, Packer)]);

        var functions = await Feedback.ListInvoicedFunctionsAsync(Invoice, Cutoff, CancellationToken.None);

        functions.Value.Should().Equal(new FeedbackFunction(TaskA, Packer));
        _services.Sent<ListInvoicedReportedFunctions>().Should().ContainSingle().Which.ModifiedBefore.Should().Be(Cutoff);
    }

    [Fact]
    public async Task Offen5_Funktionen_an_anderen_Rechnungen_mit_Artikel_ueber_200_Etappen_in_Paketen()
    {
        _services.Answer<ListTakenReportedFunctions, IReadOnlyList<ReportedFunctionRef>>(query =>
            query.TaskIds.Contains(TaskA) ? [new ReportedFunctionRef(TaskA, Packer), new ReportedFunctionRef(TaskA, Driver), new ReportedFunctionRef(TaskA, null)] : []);
        _services.Answer<ListServiceItemsByFunctions, IReadOnlyList<FunctionServiceItemDto>>(_ => [new FunctionServiceItemDto(Packer, PackerItem, false)]);

        var items = await Feedback.ListTakenFunctionItemsAsync([TaskA, .. InvoiceAdapterTestServices.Ids(200)], Invoice, CancellationToken.None);

        items.Should().Equal(new FeedbackFunctionItem(TaskA, Packer, PackerItem));
        var queries = _services.Sent<ListTakenReportedFunctions>();
        queries.Select(query => query.TaskIds.Count).Should().Equal(200, 1);
        queries.Should().OnlyContain(query => query.ExceptInvoiceId == Invoice);
    }

    [Fact]
    public async Task Offen5_Ein_Fehler_der_Abfrage_bricht_ab()
    {
        _services.Fails<ListTakenReportedFunctions, IReadOnlyList<ReportedFunctionRef>>(new UnauthorizedError());

        var read = () => Feedback.ListTakenFunctionItemsAsync([TaskA], Invoice, CancellationToken.None);

        await read.Should().ThrowAsync<InvalidOperationException>();
    }
}
