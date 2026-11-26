using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Printing;

public sealed class InvoicePrintQueriesTests
{
    private static readonly TimeZoneInfo _zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceTemplateSource _templates = Substitute.For<IInvoiceTemplateSource>();
    private readonly IInvoicePaymentSlipSource _slips = Substitute.For<IInvoicePaymentSlipSource>();
    private readonly IInvoiceDocumentArchive _archive = Substitute.For<IInvoiceDocumentArchive>();
    private readonly IInvoicePdfArchive _pdfs = Substitute.For<IInvoicePdfArchive>();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();
    private readonly InvoiceDocument _final = InvoicePrintTestData.Final();
    private readonly InvoiceDocument _draft = InvoicePrintTestData.Draft();

    public InvoicePrintQueriesTests()
    {
        _user.HasPermission(InvoicePermissions.View).Returns(true);
        _user.Id.Returns(new UserId(InvoicePrintTestData.UserId));
        _clock.SwissTimeZone.Returns(_zurich);
        _clock.UtcNow.Returns(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero));
        _invoices.GetByIdAsync(_final.Id, Arg.Any<CancellationToken>()).Returns(_final);
        _invoices.GetByIdAsync(_draft.Id, Arg.Any<CancellationToken>()).Returns(_draft);
        _invoices.ListJournalAsync(Arg.Any<InvoiceDocumentId>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceJournalEntry>)(call.Arg<InvoiceDocumentId>() == _final.Id ? _final.Journal.ToList() : []));
    }

    // ---- Vorlagen --------------------------------------------------------------------------

    [Fact]
    public async Task Vorlagen_des_Bereichs_der_Rechnung_mit_Verwendung_Rechnung_oder_alle_Dokumente()
    {
        var own = Guid.NewGuid();
        var general = Guid.NewGuid();
        _templates.IsAvailable.Returns(true);
        _slips.IsAvailable.Returns(false);
        _archive.IsAvailable.Returns(true);
        _templates.ListAsync(InvoicePrintTestData.DepartmentId, Arg.Any<CancellationToken>()).Returns(Result.Ok<IReadOnlyList<InvoiceTemplateOption>>(
        [
            new InvoiceTemplateOption(own, "Rechnung PU", InvoicePrintTestData.DepartmentId, "invoice"),
            new InvoiceTemplateOption(general, "Brief allgemein", null, "general"),
            new InvoiceTemplateOption(Guid.NewGuid(), "Offerte", null, "quotation"),
        ]));
        var handler = new ListInvoicePrintTemplatesHandler(_invoices, _templates, _slips, _archive, _user);

        var result = await handler.Handle(new ListInvoicePrintTemplates(_draft.Id.Value), CancellationToken.None);

        result.Value.IsAvailable.Should().BeTrue();
        result.Value.HasPaymentSlip.Should().BeFalse();
        result.Value.HasArchive.Should().BeTrue();
        result.Value.Templates.Should().Equal(
            new InvoicePrintTemplateDto(own, "Rechnung PU", "invoice", true),
            new InvoicePrintTemplateDto(general, "Brief allgemein", "general", false));
    }

    [Fact]
    public async Task Vorlagen_verlangen_das_Leserecht_und_die_Rechnung()
    {
        var handler = new ListInvoicePrintTemplatesHandler(_invoices, _templates, _slips, _archive, _user);

        (await handler.Handle(new ListInvoicePrintTemplates(Guid.NewGuid()), CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();

        _user.HasPermission(InvoicePermissions.View).Returns(false);
        (await handler.Handle(new ListInvoicePrintTemplates(_draft.Id.Value), CancellationToken.None)).Errors[0].Should().BeOfType<ForbiddenError>();
    }

    // ---- PDF -------------------------------------------------------------------------------

    [Fact]
    public async Task Pdf_verlangt_das_Leserecht_und_kommt_aus_der_Ablage()
    {
        var pdf = new InvoicePdf([1], "Rechnung-1256965.pdf", 2, []);
        var templateId = Guid.NewGuid();
        _pdfs.GetAsync(_final.Id.Value, templateId, true, Arg.Any<CancellationToken>()).Returns(Result.Ok(pdf));
        var handler = new GetInvoicePdfHandler(_pdfs, _user);

        (await handler.Handle(new GetInvoicePdf(_final.Id.Value, templateId, true), CancellationToken.None)).Value.Should().BeSameAs(pdf);

        _user.HasPermission(InvoicePermissions.View).Returns(false);
        (await handler.Handle(new GetInvoicePdf(_final.Id.Value, templateId, true), CancellationToken.None)).Errors[0].Should().BeOfType<ForbiddenError>();
        await _pdfs.Received(1).GetAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ---- Journal «gedruckt» ----------------------------------------------------------------

    private RecordInvoicePrintedHandler Recorder() => new(_invoices, _user, _clock);

    [Fact]
    public async Task Druck_einer_definitiven_Rechnung_steht_im_Journal_je_Benutzer_einmal_am_Tag()
    {
        var first = await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, false), CancellationToken.None);
        var second = await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, true), CancellationToken.None);

        first.Value.Should().BeTrue();
        second.Value.Should().BeFalse("derselbe Benutzer hat heute schon gedruckt");
        var printed = _final.Journal.Where(entry => entry.Kind == InvoiceJournalKind.Printed).ToList();
        printed.Should().ContainSingle();
        printed[0].UserId.Should().Be(InvoicePrintTestData.UserId);
        printed[0].Text.Should().Be(RecordInvoicePrintedHandler.PrintedText);
    }

    [Fact]
    public async Task Am_nächsten_Tag_und_für_einen_anderen_Benutzer_gibt_es_einen_neuen_Eintrag()
    {
        await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, false), CancellationToken.None);

        // 23:30 Schweizer Zeit desselben Tages (UTC 22:30): kein neuer Eintrag.
        _clock.UtcNow.Returns(new DateTimeOffset(2026, 11, 26, 22, 30, 0, TimeSpan.Zero));
        (await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, false), CancellationToken.None)).Value.Should().BeFalse();

        // 00:30 Schweizer Zeit des nächsten Tages (UTC 23:30 des Vortags): neuer Eintrag.
        _clock.UtcNow.Returns(new DateTimeOffset(2026, 11, 26, 23, 30, 0, TimeSpan.Zero));
        (await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, true), CancellationToken.None)).Value.Should().BeTrue();

        _user.Id.Returns(new UserId(Guid.NewGuid()));
        (await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, false), CancellationToken.None)).Value.Should().BeTrue();

        _final.Journal.Where(entry => entry.Kind == InvoiceJournalKind.Printed).Select(entry => entry.Text)
            .Should().Equal(RecordInvoicePrintedHandler.PrintedText, RecordInvoicePrintedHandler.CopyPrintedText, RecordInvoicePrintedHandler.PrintedText);
    }

    [Fact]
    public async Task Vorschau_eines_Entwurfs_hat_keine_Wirkung()
    {
        var before = _draft.Journal.Count;

        var result = await Recorder().Handle(new RecordInvoicePrinted(_draft.Id.Value, false), CancellationToken.None);

        result.Value.Should().BeFalse();
        _draft.Journal.Should().HaveCount(before);
    }

    [Fact]
    public async Task Journal_verlangt_das_Leserecht_und_die_Rechnung()
    {
        (await Recorder().Handle(new RecordInvoicePrinted(Guid.NewGuid(), false), CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();

        _user.HasPermission(InvoicePermissions.View).Returns(false);
        (await Recorder().Handle(new RecordInvoicePrinted(_final.Id.Value, false), CancellationToken.None)).Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Druck_einer_übernommenen_Rechnung_steht_als_Kopie_im_Journal()
    {
        // Eine übernommene Rechnung ist im neuen System kein Beleg: Jedes PDF davon ist eine Kopie.
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 4711,
            Number = 1_100_001,
            Status = InvoiceStatus.Final,
            Header = InvoicePrintTestData.Header(),
            NetAmount = 100m,
            VatAmount = 8.1m,
            GrossAmount = 108.1m,
        });
        _invoices.GetByIdAsync(legacy.Id, Arg.Any<CancellationToken>()).Returns(legacy);

        var result = await Recorder().Handle(new RecordInvoicePrinted(legacy.Id.Value, false), CancellationToken.None);

        result.Value.Should().BeTrue();
        legacy.Journal.Where(entry => entry.Kind == InvoiceJournalKind.Printed).Select(entry => entry.Text)
            .Should().Equal(RecordInvoicePrintedHandler.CopyPrintedText);
    }

    // ---- Prüfung der Anfragen --------------------------------------------------------------

    [Fact]
    public void Anfragen_ohne_Rechnung_werden_abgelehnt()
    {
        new ListInvoicePrintTemplatesValidator().Validate(new ListInvoicePrintTemplates(Guid.Empty)).IsValid.Should().BeFalse();
        new ListInvoicePrintTemplatesValidator().Validate(new ListInvoicePrintTemplates(Guid.NewGuid())).IsValid.Should().BeTrue();
        new GetInvoicePdfValidator().Validate(new GetInvoicePdf(Guid.Empty, null, false)).IsValid.Should().BeFalse();
        new GetInvoicePdfValidator().Validate(new GetInvoicePdf(Guid.NewGuid(), null, true)).IsValid.Should().BeTrue();
        new RecordInvoicePrintedValidator().Validate(new RecordInvoicePrinted(Guid.Empty, false)).IsValid.Should().BeFalse();
        new RecordInvoicePrintedValidator().Validate(new RecordInvoicePrinted(Guid.NewGuid(), false)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Das_PDF_nennt_im_Protokoll_nur_Grösse_und_Seiten()
    {
        var pdf = new InvoicePdf([0x25, 0x50, 0x44, 0x46], "Rechnung-1256965.pdf", 2, []);

        pdf.ToString().Should().Be("InvoicePdf { Bytes = 4, Seiten = 2 }");
    }
}
