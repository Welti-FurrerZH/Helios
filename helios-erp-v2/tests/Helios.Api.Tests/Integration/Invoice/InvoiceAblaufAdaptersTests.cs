using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Adapter Rechnung → Auftrag und Rückmeldung nach den Berichtigungen des Ablaufs (Paket A-ablauf):
/// Ist-Zeilen je Etappe und Funktion (betraege B1), Nachmeldung überspringt gelöschte Positionen (B6),
/// Storno-Freigabe (B4), Stand der Positionen einer Rechnung (B2), Schonfrist (B7), Versionskonflikt
/// als Fehler (B5) und Dossier der Etappen und Positionen. Übersetzen und bündeln, ohne Fachregel.
/// </summary>
public sealed class InvoiceAblaufAdaptersTests : IDisposable
{
    private static readonly Guid TaskA = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7103");
    private static readonly Guid Invoice = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7104");
    private static readonly Guid Packer = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7105");
    private static readonly Guid PackerItem = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7107");
    private static readonly Guid Dossier = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7101");

    private readonly InvoiceAdapterTestServices _services = new();

    private IInvoiceOrderGateway Gateway => _services.Get<IInvoiceOrderGateway>();

    private IInvoiceFeedbackSource Feedback => _services.Get<IInvoiceFeedbackSource>();

    public void Dispose() => _services.Dispose();

    // ---- Rückmeldung (P-R9) ------------------------------------------------------------------

    [Fact]
    public async Task Betraege_B1_Zeilen_und_Funktionen_einer_Rechnung_lesen_auch_ihre_eigenen_Ist_Zeilen()
    {
        _services.Answer<ListReportedHours, IReadOnlyList<ReportedHoursDto>>(_ => [new ReportedHoursDto(TaskA, Packer, 1, 3, 24m, 0m)]);
        _services.Answer<ListServiceItemsByFunctions, IReadOnlyList<FunctionServiceItemDto>>(_ => [new FunctionServiceItemDto(Packer, PackerItem, false)]);

        var lines = await Feedback.GetServiceLinesAsync([TaskA], Invoice, CancellationToken.None);
        var items = await Feedback.ListFunctionItemsAsync([TaskA], Invoice, CancellationToken.None);

        lines.Should().Equal(new FeedbackLine(TaskA, PackerItem, 8m, 3m, FeedbackLineKind.Service));
        items.Should().Equal(new FeedbackFunctionItem(TaskA, Packer, PackerItem));
        _services.Sent<ListReportedHours>().Should().OnlyContain(query => query.ForInvoiceId == Invoice, "die schon besetzten Ist-Zeilen erscheinen beim erneuten Laden");
    }

    [Fact]
    public async Task Betraege_B1_Verrechnen_und_Freigeben_je_Etappe_und_Funktion_ueber_200_in_Paketen()
    {
        _services.Outcome<MarkReportedHoursInvoiced>(_ => Result.Ok());
        _services.Outcome<ResetReportedHoursInvoiced>(_ => Result.Ok());
        var functions = Enumerable.Range(0, 201).Select(_ => new FeedbackFunction(Guid.NewGuid(), Guid.NewGuid())).ToList();

        (await Feedback.MarkInvoicedAsync(Invoice, functions, 35, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Feedback.ReleaseAsync(Invoice, [functions[0]], CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Feedback.ReleaseAsync(Invoice, null, CancellationToken.None)).IsSuccess.Should().BeTrue();

        var marked = _services.Sent<MarkReportedHoursInvoiced>();
        marked.Select(command => command.Functions!.Count).Should().Equal(200, 1);
        marked.Should().OnlyContain(command => command.InvoiceId == Invoice && command.Status == 35);
        marked[0].TaskIds.Should().BeEquivalentTo(functions.Take(200).Select(entry => entry.TaskId));
        marked[0].Functions![0].Should().Be(new ReportedFunctionRef(functions[0].TaskId, functions[0].FunctionId));
        var reset = _services.Sent<ResetReportedHoursInvoiced>();
        reset.Should().HaveCount(2);
        reset[0].Functions.Should().Equal(new ReportedFunctionRef(functions[0].TaskId, functions[0].FunctionId));
        reset[1].Should().Be(new ResetReportedHoursInvoiced(Invoice), "ohne Liste alle Ist-Zeilen der Rechnung (Löschen)");
        reset[1].Functions.Should().BeNull();
    }

    [Fact]
    public async Task Betraege_B1_Verrechnete_Funktionen_einer_Rechnung()
    {
        _services.Answer<ListInvoicedReportedFunctions, IReadOnlyList<ReportedFunctionRef>>(_ => [new ReportedFunctionRef(TaskA, Packer), new ReportedFunctionRef(TaskA, null)]);

        var functions = await Feedback.ListInvoicedFunctionsAsync(Invoice, CancellationToken.None);

        functions.Value.Should().Equal(new FeedbackFunction(TaskA, Packer), new FeedbackFunction(TaskA, null));
        _services.Sent<ListInvoicedReportedFunctions>().Should().Equal(new ListInvoicedReportedFunctions(Invoice));
    }

    // ---- Auftrag (P-R1) ----------------------------------------------------------------------

    [Fact]
    public async Task Ablauf_B6_Nachmeldung_ueberspringt_geloeschte_Positionen_B4_Storno_gibt_abgeschlossene_frei()
    {
        _services.Outcome<MarkInvoiced>(_ => Result.Ok());
        _services.Outcome<SyncInvoicePositions>(_ => Result.Ok());
        var positions = InvoiceAdapterTestServices.Ids(2);

        (await Gateway.MarkInvoicedAsync(positions, Invoice, 45, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Gateway.ReleaseCreditedAsync(Invoice, positions, CancellationToken.None)).IsSuccess.Should().BeTrue();

        _services.Sent<MarkInvoiced>().Should().ContainSingle().Which.SkipMissing.Should().BeTrue();
        var released = _services.Sent<SyncInvoicePositions>().Should().ContainSingle().Subject;
        released.ReleaseInvoiced.Should().BeTrue();
        released.ReservePositionIds.Should().BeEmpty();
        released.ReleasePositionIds.Should().Equal(positions);
        released.InvoiceId.Should().Be(Invoice);
    }

    [Fact]
    public async Task Ablauf_B5_Ein_Versionskonflikt_im_Auftrag_wird_zum_Fehler_statt_zur_Ausnahme()
    {
        _services.Sender.Send<Result>(Arg.Any<MarkInvoiced>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("OrderEntry", Guid.NewGuid()));
        _services.Sender.Send<Result>(Arg.Any<MarkReportedHoursInvoiced>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("OrderTaskReport", Guid.NewGuid()));

        var marked = await Gateway.MarkInvoicedAsync([Guid.NewGuid()], Invoice, 45, CancellationToken.None);
        var hours = await Feedback.MarkInvoicedAsync(Invoice, [new FeedbackFunction(TaskA, Packer)], 45, CancellationToken.None);

        marked.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        hours.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Ablauf_B2_Positionen_einer_Rechnung_B7_Schonfrist_und_Dossier_der_Etappen()
    {
        var position = Guid.NewGuid();
        var cutoff = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        _services.Answer<ListInvoicePositions, IReadOnlyList<InvoicePositionLinkDto>>(_ => [new InvoicePositionLinkDto(position, TaskA, 35)]);
        _services.Answer<ListDraftInvoiceReferences, IReadOnlyList<Guid>>(_ => [Invoice]);
        _services.Answer<CheckInvoicingScope, InvoicingScopeDto>(query => new InvoicingScopeDto([.. query.TaskIds.Take(1)], []));

        var links = await Gateway.ListInvoicePositionsAsync(Invoice, CancellationToken.None);
        var references = await Gateway.ListDraftInvoiceReferencesAsync(cutoff, CancellationToken.None);
        var scope = await Gateway.CheckScopeAsync(Dossier, InvoiceAdapterTestServices.Ids(201), [position], CancellationToken.None);

        links.Value.Should().Equal(new InvoicePositionLink(position, 35));
        references.Should().Equal(Invoice);
        _services.Sent<ListDraftInvoiceReferences>().Should().ContainSingle().Which.ModifiedBefore.Should().Be(cutoff);
        var checks = _services.Sent<CheckInvoicingScope>();
        checks.Select(query => query.TaskIds.Count).Should().Equal(200, 1);
        checks.Select(query => query.PositionIds.Count).Should().Equal(1, 0);
        checks.Should().OnlyContain(query => query.DossierId == Dossier);
        scope.Value.ForeignTaskIds.Should().HaveCount(2, "je Paket die erste Etappe");
    }

    [Fact]
    public async Task Ein_Fehler_der_neuen_Abfragen_geht_unveraendert_an_die_Rechnung()
    {
        var error = new UnauthorizedError();
        _services.Fails<ListInvoicePositions, IReadOnlyList<InvoicePositionLinkDto>>(error);
        _services.Fails<ListInvoicedReportedFunctions, IReadOnlyList<ReportedFunctionRef>>(error);
        _services.Fails<CheckInvoicingScope, InvoicingScopeDto>(error);

        (await Gateway.ListInvoicePositionsAsync(Invoice, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
        (await Feedback.ListInvoicedFunctionsAsync(Invoice, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
        (await Gateway.CheckScopeAsync(Dossier, [TaskA], [], CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
