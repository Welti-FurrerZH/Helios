using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Api;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Paket VF, Nachprüfung offen 5 (Reg. C-093): Die Bestätigung «confirmAdvanceBilling» kommt bei GET proposal,
/// GET proposal/pdf und POST billable-lines als Abfrageparameter, bei calculate und beim Speichern im Körper an,
/// unter genau dem Namen, den die Oberfläche sendet (seriesApi.ts, invoiceApi.ts), und erreicht die Anfrage an
/// den Handler. Die Ablehnung kommt als 400 mit dem Code, auf den die Oberfläche nachfragt. Ersetzt ist nur
/// <see cref="ISender"/>; alle Werte sind erfunden.
/// </summary>
public sealed class VfVorausfakturierungControllerTests
{
    private const string WireName = "confirmAdvanceBilling";

    private static readonly Guid DossierId = Guid.Parse("7b0c1d2e-3f40-4a51-8c62-0d1e2f3a4b01");
    private static readonly Guid VatCodeId = Guid.Parse("7b0c1d2e-3f40-4a51-8c62-0d1e2f3a4b02");
    private static readonly DateOnly Beyond = new(2027, 11, 27);

    /// <summary>Die Optionen des Hosts für JSON-Körper (<c>AddControllers()</c> ohne Anpassung).</summary>
    private static readonly JsonSerializerOptions HostJson = new JsonOptions().JsonSerializerOptions;

    private readonly ISender _sender = Substitute.For<ISender>();

    public VfVorausfakturierungControllerTests()
    {
        var refused = Refused();
        _sender.Send(Arg.Any<GetSeriesProposal>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<SeriesProposalDto>(refused));
        _sender.Send(Arg.Any<GetSeriesProposalPdf>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<InvoicePdf>(refused));
        _sender.Send(Arg.Any<CalculateSeriesInvoice>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<SeriesInvoiceDto>(refused));
        _sender.Send(Arg.Any<SaveSeriesRun>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<SeriesRunResultDto>(refused));
        _sender.Send(Arg.Any<GetBillableLines>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<BillableLinesDto>(refused));
    }

    public static TheoryData<Type, string> QueryActions { get; } = new()
    {
        { typeof(InvoiceSeriesController), nameof(InvoiceSeriesController.Proposal) },
        { typeof(InvoiceSeriesController), nameof(InvoiceSeriesController.ProposalPdf) },
        { typeof(InvoicesController), nameof(InvoicesController.BillableLines) },
    };

    [Theory]
    [MemberData(nameof(QueryActions))]
    public void Abfrageparameter_heisst_wie_in_der_Oberflaeche(Type controller, string action)
    {
        var parameter = controller.GetMethod(action)!.GetParameters().Should().ContainSingle(entry => entry.Name == WireName).Which;

        parameter.ParameterType.Should().Be<bool>();
        parameter.HasDefaultValue.Should().BeTrue();
        parameter.DefaultValue.Should().Be(false, "ohne Angabe gilt keine Bestätigung");
        var fromQuery = parameter.GetCustomAttribute<FromQueryAttribute>();
        fromQuery.Should().NotBeNull();
        fromQuery!.Name.Should().BeNull("der Name des Parameters ist der Name in der Adresse");
    }

    [Fact]
    public async Task Vorschlag_reicht_die_Bestaetigung_weiter_und_lehnt_mit_400_und_Code_ab()
    {
        var controller = Series();

        var response = await controller.Proposal(DossierId, Beyond, VatCodeId, null, confirmAdvanceBilling: true);

        await _sender.Received(1).Send(Arg.Is<GetSeriesProposal>(query => query.ConfirmAdvanceBilling && query.PeriodEndDate == Beyond), Arg.Any<CancellationToken>());
        ExpectRefused(response);

        await controller.Proposal(DossierId, Beyond, VatCodeId, null);
        await _sender.Received(1).Send(Arg.Is<GetSeriesProposal>(query => !query.ConfirmAdvanceBilling), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PDF_des_Vorschlags_reicht_die_Bestaetigung_weiter()
    {
        var response = await Series().ProposalPdf(DossierId, Beyond, VatCodeId, null, confirmAdvanceBilling: true);

        await _sender.Received(1).Send(Arg.Is<GetSeriesProposalPdf>(query => query.ConfirmAdvanceBilling), Arg.Any<CancellationToken>());
        ExpectRefused(response);
    }

    [Fact]
    public async Task Rechnen_liest_die_Bestaetigung_aus_dem_Koerper_der_Oberflaeche()
    {
        // Wie seriesApi.calculate: { ...params, confirmAdvanceBilling, invoice }.
        var body = Body<CalculateSeriesInvoiceRequest>(
            $$"""{"dossierId":"{{DossierId}}","periodEndDate":"2027-11-27","vatCodeId":"{{VatCodeId}}","responsibleUserId":null,"confirmAdvanceBilling":true,"invoice":null}""");

        body.ConfirmAdvanceBilling.Should().BeTrue();
        var response = await Series().Calculate(body, CancellationToken.None);

        await _sender.Received(1).Send(Arg.Is<CalculateSeriesInvoice>(query => query.ConfirmAdvanceBilling && query.PeriodEndDate == Beyond), Arg.Any<CancellationToken>());
        ExpectRefused(response);
        Body<CalculateSeriesInvoiceRequest>($$"""{"dossierId":"{{DossierId}}","periodEndDate":"2027-11-27","vatCodeId":"{{VatCodeId}}"}""")
            .ConfirmAdvanceBilling.Should().BeFalse("ohne Angabe gilt keine Bestätigung");
    }

    [Fact]
    public async Task Speichern_liest_die_Bestaetigung_aus_dem_Koerper_neu_und_im_bestehenden_Lauf()
    {
        // Wie seriesApi.save: { expectedVersion, ...params, confirmAdvanceBilling, invoices }.
        var body = Body<SaveSeriesRunRequest>(
            $$"""{"expectedVersion":null,"dossierId":"{{DossierId}}","periodEndDate":"2027-11-27","vatCodeId":"{{VatCodeId}}","responsibleUserId":null,"confirmAdvanceBilling":true,"invoices":[]}""");
        var runId = Guid.Parse("7b0c1d2e-3f40-4a51-8c62-0d1e2f3a4b09");

        body.ConfirmAdvanceBilling.Should().BeTrue();
        var created = await Series().Create(body, CancellationToken.None);
        var updated = await Series().Update(runId, body with { ExpectedVersion = 3 }, CancellationToken.None);

        await _sender.Received(1).Send(Arg.Is<SaveSeriesRun>(command => command.RunId == null && command.ConfirmAdvanceBilling), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<SaveSeriesRun>(command => command.RunId == runId && command.ConfirmAdvanceBilling), Arg.Any<CancellationToken>());
        ExpectRefused(created);
        ExpectRefused(updated);
    }

    [Fact]
    public async Task Etappe_ankreuzen_reicht_die_Bestaetigung_weiter()
    {
        var controller = new InvoicesController(_sender) { ControllerContext = Context() };
        var body = new BillableLinesRequest { DossierId = DossierId, PeriodEndDate = Beyond };

        var response = await controller.BillableLines(body, confirmAdvanceBilling: true);

        await _sender.Received(1).Send(Arg.Is<GetBillableLines>(query => query.ConfirmAdvanceBilling && query.Request == body), Arg.Any<CancellationToken>());
        ExpectRefused(response);
    }

    private InvoiceSeriesController Series() => new(_sender) { ControllerContext = Context() };

    private static ControllerContext Context() => new() { HttpContext = new DefaultHttpContext() };

    private static T Body<T>(string json) => JsonSerializer.Deserialize<T>(json, HostJson)!;

    private static Helios.Shared.Application.Errors.ValidationError Refused() =>
        InvoiceErrors.AdvanceBeyondLimit(Beyond, new DateOnly(2027, 11, 26), AdvanceBilling.MaxMonthsAhead);

    /// <summary>Die Oberfläche fragt nach, wenn die Antwort den Code trägt (advanceBilling.ts).</summary>
    private static void ExpectRefused(IActionResult response)
    {
        var result = response.Should().BeOfType<ObjectResult>().Which;
        result.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        var problem = result.Value.Should().BeOfType<ProblemDetails>().Which;
        problem.Extensions["code"].Should().Be("invoice.rent.advance_beyond_limit");
    }
}
