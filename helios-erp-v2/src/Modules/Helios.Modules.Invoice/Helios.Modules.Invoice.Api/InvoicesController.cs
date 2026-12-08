using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Invoice.Api;

/// <summary>Anfrage «Neue Rechnung erstellen (ohne Auftrag)» (Entwurf 2.1, W-6).</summary>
public sealed record InvoiceProposalWithoutOrderRequest(
    Guid DepartmentId,
    Guid BranchId,
    Guid CustomerId,
    InvoiceKind Kind = InvoiceKind.Invoice,
    DateOnly? ValueDate = null);

/// <summary>Anfrage «Speichern»: Kopf, angekreuzte Positionen, gewählte Akontorechnungen.</summary>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Entwurfs; Pflicht bei <c>PUT</c>.</param>
/// <param name="Version">Andere Schreibweise von <paramref name="ExpectedVersion"/>.</param>
public sealed record SaveInvoiceRequest(
    uint? ExpectedVersion,
    InvoiceHeaderInput? Header,
    IReadOnlyList<InvoiceLineInput>? Lines,
    IReadOnlyList<InvoiceAdvanceInput>? Advances,
    uint? Version = null,
    bool ConfirmAdvanceBilling = false);

/// <summary>Anfrage «Abschliessen» mit der Versionsmarke des gelesenen Entwurfs.</summary>
public sealed record FinalizeInvoiceRequest(uint? ExpectedVersion, uint? Version = null);

/// <summary>Anfrage «Aufträge schliessen» (W-9): die angekreuzten Etappen.</summary>
public sealed record CloseTasksRequest(IReadOnlyList<Guid>? TaskIds);

/// <summary>Anfrage der Kurzangaben: höchstens 200 Ids.</summary>
public sealed record InvoiceSummariesRequest(IReadOnlyList<Guid>? Ids);

/// <summary>
/// Maske «Rechnung» (Entwurf «Rechnung» 8.4, Paket R2): Suchen, Öffnen, Vorschlag, Rechnen,
/// Speichern, Abschliessen, Gutschrift, Löschen, «Aufträge schliessen», Abgleich. Die Rechte prüfen
/// die Handler (<c>invoice.invoices.view</c>, <c>.edit</c>, <c>.delete</c>, <c>system.administrator</c>).
/// </summary>
[Route("api/v1/invoice/invoices")]
public sealed class InvoicesController(ISender sender) : ApiController(sender)
{
    /// <summary>Was die Maske anbieten kann.</summary>
    [HttpGet("capabilities", Name = "Invoices.Capabilities")]
    [ProducesResponseType<InvoiceCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInvoiceCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Suchen»: auf dem Server, geblättert.</summary>
    [HttpGet(Name = "Invoices.Search")]
    [ProducesResponseType<PagedResult<InvoiceListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] long? numberFrom,
        [FromQuery] long? numberTo,
        [FromQuery] DateOnly? invoiceDateFrom,
        [FromQuery] DateOnly? invoiceDateTo,
        [FromQuery] int? status,
        [FromQuery] InvoiceKind? kind,
        [FromQuery] Guid? responsibleUserId,
        [FromQuery] decimal? amountFrom,
        [FromQuery] decimal? amountTo,
        [FromQuery] Guid[]? customerIds,
        [FromQuery] Guid? dossierId,
        [FromQuery] string? text,
        [FromQuery] string? customerReference,
        [FromQuery] decimal? volumeM3,
        [FromQuery] int? carrierType,
        [FromQuery] string? etsCity,
        [FromQuery] string? etaCity,
        [FromQuery] string? loadingCity,
        [FromQuery] string? unloadingCity,
        [FromQuery] bool? isSeries,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var criteria = new InvoiceSearchCriteria
        {
            DepartmentId = departmentId,
            BranchId = branchId,
            NumberFrom = numberFrom,
            NumberTo = numberTo,
            InvoiceDateFrom = invoiceDateFrom,
            InvoiceDateTo = invoiceDateTo,
            Status = status,
            Kind = kind,
            ResponsibleUserId = responsibleUserId,
            AmountFrom = amountFrom,
            AmountTo = amountTo,
            CustomerIds = customerIds,
            DossierId = dossierId,
            Text = text,
            CustomerReference = customerReference,
            VolumeM3 = volumeM3,
            CarrierType = carrierType,
            EtsCity = etsCity,
            EtaCity = etaCity,
            LoadingCity = loadingCity,
            UnloadingCity = unloadingCity,
            IsSeries = isSeries,
        };
        var result = await Sender.Send(new SearchInvoices(criteria, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Rechnung mit Positionen, Summen, Liste «Auftrag» und Sperrgründen.</summary>
    [HttpGet("{id:guid}", Name = "Invoices.Get")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInvoice(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorschlag aus dem Dossier (W-1, W-2); nichts wird gespeichert.</summary>
    [HttpGet("proposal", Name = "Invoices.Proposal")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Proposal([FromQuery] Guid dossierId, [FromQuery] Guid? orderId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInvoiceProposal(dossierId, orderId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorschlag ohne Auftrag (W-6); nichts wird gespeichert.</summary>
    [HttpPost("proposal-without-order", Name = "Invoices.ProposalWithoutOrder")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ProposalWithoutOrder([FromBody] InvoiceProposalWithoutOrderRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new GetInvoiceProposalWithoutOrder(body.DepartmentId, body.BranchId, body.CustomerId, body.Kind, body.ValueDate),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Neue Kopie anlegen»: Vorschlag einer Gutschrift; gespeichert wird erst mit «Speichern».</summary>
    [HttpGet("{id:guid}/credit-note-proposal", Name = "Invoices.CreditNoteProposal")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreditNoteProposal(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCreditNoteProposal(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Liste «Auftrag»: die fakturierbaren Etappen eines Dossiers.</summary>
    [HttpGet("billable-tasks", Name = "Invoices.BillableTasks")]
    [ProducesResponseType<IReadOnlyList<InvoiceTaskDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BillableTasks(
        [FromQuery] Guid dossierId,
        [FromQuery] Guid? orderId,
        [FromQuery] Guid? invoiceId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListBillableTasksForInvoice(dossierId, orderId, invoiceId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// «Etappe ankreuzen»: Vorschlag der Positionen. Mit Mietperioden und einem Periodenende mehr als
    /// 12 Monate voraus nur mit <paramref name="confirmAdvanceBilling"/>, sonst 400 mit dem Code
    /// <c>invoice.rent.advance_beyond_limit</c> (Reg. C-093); die Bestätigung gilt nur für diesen Aufruf.
    /// </summary>
    [HttpPost("billable-lines", Name = "Invoices.BillableLines")]
    [ProducesResponseType<BillableLinesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BillableLines(
        [FromBody] BillableLinesRequest body,
        [FromQuery] bool confirmAdvanceBilling = false,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetBillableLines(body, confirmAdvanceBilling), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Rechnen» ohne Speichern.</summary>
    [HttpPost("calculate", Name = "Invoices.Calculate")]
    [ProducesResponseType<InvoiceCalculationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Calculate([FromBody] InvoiceCalculationInput body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CalculateInvoice(body), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Speichern» eines neuen Entwurfs.</summary>
    [HttpPost(Name = "Invoices.Create")]
    [ProducesResponseType<InvoiceSavedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] SaveInvoiceRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SaveInvoiceDraft(null, null, body.Header ?? new InvoiceHeaderInput(), body.Lines ?? [], body.Advances ?? [], body.ConfirmAdvanceBilling),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Speichern» eines bestehenden Entwurfs; eine definitive Rechnung wird abgelehnt.</summary>
    [HttpPut("{id:guid}", Name = "Invoices.Update")]
    [ProducesResponseType<InvoiceSavedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] SaveInvoiceRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SaveInvoiceDraft(id, body.ExpectedVersion ?? body.Version, body.Header ?? new InvoiceHeaderInput(), body.Lines ?? [], body.Advances ?? [], body.ConfirmAdvanceBilling),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Abschliessen»: Nummer, Momentaufnahmen, Status 45.</summary>
    [HttpPost("{id:guid}/finalize", Name = "Invoices.Finalize")]
    [ProducesResponseType<InvoiceFinalizedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FinalizeDraft(Guid id, [FromBody] FinalizeInvoiceRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new FinalizeInvoice(id, body.ExpectedVersion ?? body.Version ?? 0), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Löschen» eines Entwurfs.</summary>
    [HttpDelete("{id:guid}", Name = "Invoices.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DeleteInvoice(id, version), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Aufträge schliessen» (W-9).</summary>
    [HttpPost("{id:guid}/close-tasks", Name = "Invoices.CloseTasks")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CloseTasks(Guid id, [FromBody] CloseTasksRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CloseTasksWithoutInvoice(id, body.TaskIds ?? []), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Dialog «Akonto»: Akontorechnungen desselben Dossiers und Kunden mit Rest.</summary>
    [HttpGet("advances", Name = "Invoices.Advances")]
    [ProducesResponseType<IReadOnlyList<AdvanceInvoiceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Advances(
        [FromQuery] Guid dossierId,
        [FromQuery] Guid customerId,
        [FromQuery] Guid? exceptInvoiceId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAdvanceInvoices(dossierId, customerId, exceptInvoiceId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Rechnungen eines Dossiers.</summary>
    [HttpGet("by-dossier/{id:guid}", Name = "Invoices.ByDossier")]
    [ProducesResponseType<IReadOnlyList<InvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByDossier(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListInvoicesOfDossier(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Rechnungen eines Auftrags.</summary>
    [HttpGet("by-order/{id:guid}", Name = "Invoices.ByOrder")]
    [ProducesResponseType<IReadOnlyList<InvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ByOrder(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListInvoicesOfOrder(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kurzangaben zu höchstens 200 Rechnungen.</summary>
    [HttpPost("summaries", Name = "Invoices.Summaries")]
    [ProducesResponseType<IReadOnlyList<InvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summaries([FromBody] InvoiceSummariesRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInvoiceSummaries(body.Ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Abgleich zwischen Rechnung und Auftrag auf Verlangen (nur Administratoren).</summary>
    [HttpPost("reconcile", Name = "Invoices.Reconcile")]
    [ProducesResponseType<ReconcileInvoiceLinksResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reconcile(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ReconcileInvoiceLinks(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>
/// Hintergrunddienst des täglichen Abgleichs (Entwurf 5.10). Er liegt hier, weil das
/// Anwendungsprojekt den Host nicht kennt; die Arbeit tut <see cref="InvoiceReconcileWorker"/>.
/// Eintrag im Host: <c>services.AddHostedService&lt;InvoiceReconcileHostedService&gt;();</c>
/// </summary>
public sealed class InvoiceReconcileHostedService(InvoiceReconcileWorker worker) : BackgroundService
{
    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => worker.RunAsync(stoppingToken);
}
