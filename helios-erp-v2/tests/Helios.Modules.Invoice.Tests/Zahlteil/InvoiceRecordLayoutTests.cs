using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Modules.Invoice.Tests.Printing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Zahlteil;

/// <summary>
/// Prüfung zahlteil/B5: Ein PDF ohne lesbares Drucklayout wird nicht dauerhaft als Beleg abgelegt; eine
/// fehlende MwSt.-Nr. der Firma wird beim Beleg gemeldet.
/// </summary>
public sealed class InvoiceRecordLayoutTests
{
    private static readonly Guid _invoiceId = Guid.NewGuid();
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IInvoicePrintModelLoader _loader = Substitute.For<IInvoicePrintModelLoader>();
    private readonly IInvoiceTemplateSource _templates = Substitute.For<IInvoiceTemplateSource>();
    private readonly IInvoicePrintLayoutSource _layouts = Substitute.For<IInvoicePrintLayoutSource>();
    private readonly IInvoicePaymentSlipSource _slips = Substitute.For<IInvoicePaymentSlipSource>();
    private readonly IPdfRenderer _renderer = Substitute.For<IPdfRenderer>();

    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoicePdfBuilder _builder = Substitute.For<IInvoicePdfBuilder>();
    private readonly IInvoiceDocumentArchive _archive = Substitute.For<IInvoiceDocumentArchive>();
    private readonly InvoiceDocument _final = InvoicePrintTestData.Final();
    private readonly InvoicePdf _withoutLayout = new([1, 2, 3], "Rechnung-1256965.pdf", 2, ["Das Drucklayout konnte nicht gelesen werden"]) { IsWithoutLayout = true };
    private readonly InvoicePdf _complete = new([4, 5, 6], "Rechnung-1256965.pdf", 2, []);

    public InvoiceRecordLayoutTests()
    {
        _loader.LoadAsync(_invoiceId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new InvoicePrintSource(InvoicePrintTestData.Model(), InvoicePrintTestData.DepartmentId, true, InvoicePrintTestData.ClerkId, [])));
        _layouts.IsAvailable.Returns(true);
        _slips.IsAvailable.Returns(true);
        _slips.Create(Arg.Any<InvoicePrintPaymentSlip>()).Returns(InvoicePaymentSlipBlock.Of(new InvoicePrintTestData.FakePaymentSlip("slip")));
        _renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>()).Returns(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2));

        _invoices.GetByIdAsync(_final.Id, Arg.Any<CancellationToken>()).Returns(_final);
        _archive.IsAvailable.Returns(true);
        _archive.StoreAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(Guid.NewGuid()));
    }

    private InvoicePdfBuilder Builder() => new(_loader, _templates, _layouts, _slips, _renderer);

    private InvoicePdfArchive Archive() => new(_invoices, _builder, _archive);

    private static InvoicePrintLayout Layout(string source) =>
        new(Guid.NewGuid(), "Briefkopf", source, PrintPageSetup.A4Portrait, InvoicePrintTestData.Letterhead());

    // ---- Druck: Kennzeichen ohne Drucklayout ---------------------------------------------

    [Fact]
    public async Task Nicht_lesbares_Drucklayout_kennzeichnet_das_PDF()
    {
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoicePrintLayout?>(new NotFoundError("Drucklayout", Guid.Empty)));

        var result = await Builder().BuildAsync(_invoiceId, null, false, None);

        result.Value.IsWithoutLayout.Should().BeTrue();
    }

    [Fact]
    public async Task Nicht_angeschlossene_Drucklayouts_kennzeichnen_das_PDF()
    {
        _layouts.IsAvailable.Returns(false);
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<InvoicePrintLayout?>(null));
        var source = new InvoicePrintSource(InvoicePrintTestData.Model(), InvoicePrintTestData.DepartmentId, true, InvoicePrintTestData.ClerkId, []);
        _loader.LoadManyAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<InvoicePrintSource>>([source]));

        (await Builder().BuildAsync(_invoiceId, null, false, None)).Value.IsWithoutLayout.Should().BeTrue();
        (await Builder().BuildManyAsync([_invoiceId], false, None)).Value.IsWithoutLayout.Should().BeTrue();
    }

    [Theory]
    [InlineData("department")]
    [InlineData("builtIn")]
    public async Task Mit_Drucklayout_auch_der_eingebauten_Vorgabe_ist_das_PDF_ein_Beleg(string source)
    {
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<InvoicePrintLayout?>(Layout(source)));

        (await Builder().BuildAsync(_invoiceId, null, false, None)).Value.IsWithoutLayout.Should().BeFalse();
    }

    // ---- Ablage --------------------------------------------------------------------------

    [Fact]
    public async Task Abschliessen_legt_ohne_Drucklayout_keinen_Beleg_ab_und_meldet_es()
    {
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(_withoutLayout));

        var result = await Archive().EnsureArchivedAsync(_final.Id.Value, None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Equal("Das Drucklayout konnte nicht gelesen werden", InvoicePdfArchive.NotArchivedWithoutLayoutWarning);
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Der_naechste_Druck_holt_die_Ablage_nach_sobald_das_Drucklayout_lesbar_ist()
    {
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(_withoutLayout), Result.Ok(_complete));

        var first = await Archive().GetAsync(_final.Id.Value, null, false, None);
        first.Value.Content.Should().Equal(1, 2, 3);
        first.Value.Warnings.Should().Contain(InvoicePdfArchive.NotArchivedWithoutLayoutWarning);
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);

        var second = await Archive().GetAsync(_final.Id.Value, null, false, None);
        second.Value.Should().BeSameAs(_complete);
        await _archive.Received(1).StoreAsync(_final.Id.Value, "Rechnung-1256965.pdf", Arg.Is<byte[]>(content => content.SequenceEqual(new byte[] { 4, 5, 6 })), Arg.Any<CancellationToken>());
    }

    // Nachprüfung zahlteil/B5: Seit B5 ist GetAsync der gewollte Weg, die Ablage nachzuholen; der Beleg entsteht
    // dabei wie beim Abschliessen ohne Druckvorlage, die gewählte Vorlage gilt nur für eine Kopie.
    [Fact]
    public async Task Das_Nachholen_der_Ablage_legt_den_Beleg_ohne_die_gewaehlte_Vorlage_ab()
    {
        var templateId = Guid.NewGuid();
        var withTemplate = new InvoicePdf([7, 7, 7], "Rechnung-1256965.pdf", 2, []);
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Is<Guid?>(value => value == templateId), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(withTemplate));
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Is<Guid?>(value => value == null), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(_complete));

        var result = await Archive().GetAsync(_final.Id.Value, templateId, false, None);

        result.Value.Content.Should().Equal(4, 5, 6);
        result.Value.Warnings.Should().Equal(InvoicePdfArchive.RecordTemplateWarning);
        await _archive.Received(1).StoreAsync(_final.Id.Value, "Rechnung-1256965.pdf", Arg.Is<byte[]>(content => content.SequenceEqual(new byte[] { 4, 5, 6 })), Arg.Any<CancellationToken>());
        await _builder.DidNotReceive().BuildAsync(Arg.Any<Guid>(), Arg.Is<Guid?>(value => value == templateId), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Ablage_kommt_das_Original_mit_gewaehlter_Vorlage_ebenfalls_ohne_Vorlage()
    {
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(_complete));
        var archive = new InvoicePdfArchive(_invoices, _builder, new UnavailableInvoiceDocumentArchive());

        var result = await archive.GetAsync(_final.Id.Value, Guid.NewGuid(), false, None);

        result.Value.Warnings.Should().Equal(InvoicePdfArchive.ArchiveUnavailableWarning, InvoicePdfArchive.RecordTemplateWarning);
        await _builder.Received(1).BuildAsync(Arg.Is(_final.Id.Value), Arg.Is<Guid?>(value => value == null), Arg.Is(false), Arg.Any<CancellationToken>());
    }

    // ---- MwSt.-Nr. -----------------------------------------------------------------------

    [Fact]
    public async Task Fehlende_MwSt_Nr_der_Firma_wird_beim_Beleg_gemeldet()
    {
        var world = new InvoiceWorld();
        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 2m, 10m));
        var loader = new InvoicePrintModelLoader(world.Repository, world.Organisation, world.Dossiers, world.Customers, world.Addresses, world.Finance);

        (await loader.LoadAsync(invoice.Id.Value, false, None)).Value.Warnings.Should().NotContain(InvoicePrintModelLoader.VatNumberMissingWarning);

        world.Organisation.Company = world.Organisation.Company! with { VatNumber = " " };
        var source = (await loader.LoadAsync(invoice.Id.Value, false, None)).Value;

        source.Warnings.Should().Contain(InvoicePrintModelLoader.VatNumberMissingWarning);
    }

    [Fact]
    public async Task Beim_Entwurf_meldet_die_fehlende_MwSt_Nr_nichts()
    {
        var world = new InvoiceWorld();
        world.Organisation.Company = world.Organisation.Company! with { VatNumber = string.Empty };
        var saved = await world.SaveAsync(null, world.ManualLine(world.SalesItemId, 2m, 10m));
        var loader = new InvoicePrintModelLoader(world.Repository, world.Organisation, world.Dossiers, world.Customers, world.Addresses, world.Finance);

        (await loader.LoadAsync(saved.Id, false, None)).Value.Warnings.Should().NotContain(InvoicePrintModelLoader.VatNumberMissingWarning);
    }
}
