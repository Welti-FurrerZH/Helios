using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Project.Api;

/// <summary>Angaben eines neuen Dossiers («Dossier aktivieren»).</summary>
/// <param name="QuotationId">Offerte, falls gewählt; nur mit angeschlossenem Modul Offerten.</param>
public sealed record CreateDossierRequest(
    Guid DepartmentId,
    Guid BranchId,
    Guid CustomerId,
    string Name1,
    string? Name2,
    string? Name3,
    DateOnly OrderDate,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId,
    Guid? QuotationId);

/// <summary>«Zuständigkeit ändern», mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record ChangeDossierResponsibilityRequest(uint Version, Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId);

/// <summary>«Aktiv» setzen oder löschen, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record SetDossierActiveRequest(uint Version, bool IsActive);

/// <summary>Kriterien der Dossiersuche (Abfrage-Parameter; Dialog «Dossier», Entwurf 2.2).</summary>
public sealed record DossierSearchRequest
{
    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    public long? NumberFrom { get; init; }

    public long? NumberTo { get; init; }

    /// <summary>Teiltext der Bezeichnung.</summary>
    public string? Name { get; init; }

    /// <summary>Freie Suche der Suchzeile: Dossier-Nr. (mit oder ohne Punkte, auch der Anfang), Bezeichnung, Kunde.</summary>
    public string? Search { get; init; }

    /// <summary>Kunden (Mehrfachwahl), als wiederholter Parameter <c>customerIds</c>.</summary>
    public List<Guid>? CustomerIds { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public Guid? ConsultantUserId { get; init; }

    /// <summary>Kästchen «Aktiv»; ohne Angabe gesetzt.</summary>
    public bool? IsActive { get; init; }

    /// <summary>«nur offene Dossiers anzeigen»; ohne Angabe gesetzt.</summary>
    public bool? OnlyOpen { get; init; }

    /// <summary>
    /// Angaben zu Auftrag und Rechnung (nur mit <c>GetDossierCapabilities.RelatedSearch</c>), als
    /// Parameter mit Präfix, zum Beispiel <c>related.orderNumberFrom</c>.
    /// </summary>
    public DossierRelatedRequest? Related { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

/// <summary>Suchangaben zu Auftrag und Rechnung (Abfrage-Parameter mit Präfix <c>related.</c>).</summary>
public sealed record DossierRelatedRequest
{
    public int? OrderNumberFrom { get; init; }

    public int? OrderNumberTo { get; init; }

    public long? InvoiceNumberFrom { get; init; }

    public long? InvoiceNumberTo { get; init; }

    public string? OrderTitle { get; init; }

    public DateOnly? TaskDateFrom { get; init; }

    public DateOnly? TaskDateTo { get; init; }

    public string? CustomerReference { get; init; }

    public decimal? VolumeM3 { get; init; }

    public int? CarrierType { get; init; }

    public string? EtsCity { get; init; }

    public string? EtaCity { get; init; }

    public string? LoadingCity { get; init; }

    public string? UnloadingCity { get; init; }

    /// <summary>Die Angaben für die Abfrage; <c>null</c>, wenn keine gesetzt ist.</summary>
    public DossierRelatedCriteria? ToCriteria()
    {
        var related = new DossierRelatedCriteria(
            OrderNumberFrom,
            OrderNumberTo,
            InvoiceNumberFrom,
            InvoiceNumberTo,
            OrderTitle,
            TaskDateFrom,
            TaskDateTo,
            CustomerReference,
            VolumeM3,
            CarrierType,
            EtsCity,
            EtaCity,
            LoadingCity,
            UnloadingCity);
        return related.IsEmpty ? null : related;
    }
}

/// <summary>Einschränkungen der Dossierauswahl anderer Masken (Abfrage-Parameter).</summary>
public sealed record DossierOptionRequest
{
    /// <summary>Wörter der Bezeichnung oder des Kundennamens, Anfang der Dossiernummer, Kundennummer.</summary>
    public string? Search { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary>Nur offene Dossiers; ohne Angabe gesetzt.</summary>
    public bool? OnlyOpen { get; init; }

    /// <summary>Nur Dossiers dieses Kunden (Schnellerfassung des WMS, WR-M31); ohne Angabe alle.</summary>
    public Guid? CustomerId { get; init; }

    /// <summary>Nur Dossiers dieser Sparte und Dossiers ohne Sparte (Schnellerfassung des WMS, WR-M31); ohne Angabe alle.</summary>
    public Guid? BranchId { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

/// <summary>
/// Maske «Dossier» (Paket «Dossier-Kern»). Schreibende Aufrufe liefern das Dossier im Stand nach
/// dem Speichern zurück.
/// </summary>
[Route("api/v1/project/dossiers")]
public sealed class DossiersController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string DossierByIdRoute = "Dossiers.GetById";

    /// <summary>Suche mit Blättern auf dem Server, nach Nummer absteigend.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<DossierListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] DossierSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new SearchDossiers
            {
                DepartmentId = request.DepartmentId,
                BranchId = request.BranchId,
                NumberFrom = request.NumberFrom,
                NumberTo = request.NumberTo,
                Name = request.Name,
                Search = request.Search,
                CustomerIds = request.CustomerIds,
                ResponsibleUserId = request.ResponsibleUserId,
                ConsultantUserId = request.ConsultantUserId,
                IsActive = request.IsActive ?? true,
                OnlyOpen = request.OnlyOpen ?? true,
                Related = request.Related?.ToCriteria(),
                Page = request.Page ?? 1,
                PageSize = request.PageSize ?? PagedQuery.DefaultPageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Dossier, auch ein inaktives.</summary>
    [HttpGet("{id:guid}", Name = DossierByIdRoute)]
    [ProducesResponseType<DossierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    /// <summary>«Dossier aktivieren»: legt das Dossier an und vergibt die Nummer.</summary>
    [HttpPost]
    [ProducesResponseType<DossierDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateDossierRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var created = await Sender.Send(
            new CreateDossier(
                body.DepartmentId,
                body.BranchId,
                body.CustomerId,
                body.Name1,
                body.Name2,
                body.Name3,
                body.OrderDate,
                body.ResponsibleUserId,
                body.ConsultantUserId,
                body.SalesUserId,
                body.QuotationId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetDossier(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(DossierByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>«Zuständigkeit ändern» (nur Administrator).</summary>
    [HttpPut("{id:guid}/responsibility")]
    [ProducesResponseType<DossierDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeResponsibility(
        Guid id,
        [FromBody] ChangeDossierResponsibilityRequest body,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var changed = await Sender.Send(
            new ChangeDossierResponsibility(id, body.Version, body.ResponsibleUserId, body.ConsultantUserId, body.SalesUserId),
            cancellationToken);
        return changed.IsSuccess ? await Current(id, cancellationToken) : Failure(changed);
    }

    /// <summary>«Aktiv» setzen oder löschen (nur Administrator).</summary>
    [HttpPut("{id:guid}/active")]
    [ProducesResponseType<DossierDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetActive(Guid id, [FromBody] SetDossierActiveRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var changed = await Sender.Send(new SetDossierActive(id, body.Version, body.IsActive), cancellationToken);
        return changed.IsSuccess ? await Current(id, cancellationToken) : Failure(changed);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetDossier(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>
/// Dossiers für die Auswahl in anderen Masken (Auftrag, Rechnung, Serienrechnung, Mietkonto,
/// Zieldossier beim Transfer). Eigener Controller für den festen Pfadteil <c>options</c>
/// (Entwurf 8.3). Verlangt nur eine Anmeldung.
/// </summary>
[Route("api/v1/project/dossiers/options")]
public sealed class DossierOptionsController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Eine Seite der Auswahl, nach Nummer absteigend; gelöschte Dossiers erscheinen nie. Mit <c>customerId</c> nur
    /// die Dossiers dieses Kunden (Index <c>(tenant_id, customer_id)</c>), mit <c>branchId</c> nur die dieser Sparte
    /// und die ohne Sparte.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<DossierOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] DossierOptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new SearchDossierOptions(
                request.Search,
                request.DepartmentId,
                request.OnlyOpen ?? true,
                request.Page ?? 1,
                request.PageSize ?? PagedQuery.DefaultPageSize,
                request.CustomerId,
                request.BranchId),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Dossier für die Anzeige, auch ein inaktives oder gelöschtes.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<DossierOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetDossierOption(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
