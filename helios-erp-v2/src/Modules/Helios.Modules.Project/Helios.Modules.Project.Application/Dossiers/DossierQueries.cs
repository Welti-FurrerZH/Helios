using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.Dossiers;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Dossier» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>Ein Dossier, auch ein inaktives (Entwurf F-08, A-Dos-10); ein gelöschtes gilt als nicht vorhanden.</summary>
public sealed record GetDossier(Guid Id) : IQuery<DossierDto>;

public sealed class GetDossierHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetDossier, DossierDto>
{
    public async Task<Result<DossierDto>> Handle(GetDossier query, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await repository.GetByIdAsync(DossierId.From(query.Id), cancellationToken);
        return dossier is null
            ? Result.Fail<DossierDto>(DossierSupport.DossierNotFound(query.Id))
            : Result.Ok(dossier.ToDto(clock.Today));
    }
}

/// <summary>
/// Suche der Maske (Dialog «Dossier», F3; Altsystem <c>usp_PROJ_GetProjectList</c>) mit Blättern
/// auf dem Server, sortiert nach Nummer absteigend.
/// </summary>
/// <remarks>
/// <para>
/// Gesucht wird über die Felder des Dossiers, nicht über die Aufträge (Entwurf F-09, A-Dos-11):
/// Ein Dossier ohne Auftrag oder ohne Kunde wird gefunden, und die Treffer tragen den Kundennamen.
/// Wer nicht Administrator ist, sucht nur im eigenen Bereich; der Server setzt ihn (im Original
/// ist das Feld gesperrt, <c>Project.resolved.xml:115</c>, <c>:567</c>).
/// </para>
/// <para>
/// Angaben zu Auftrag und Rechnung (<see cref="Related"/>) gehen über den Port
/// <see cref="IDossierRelatedSearch"/>; ohne dessen Adapter sind sie ein Eingabefehler (Vertrag P-4).
/// </para>
/// </remarks>
public sealed record SearchDossiers : IQuery<PagedResult<DossierListItemDto>>
{
    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    /// <summary>Dossier-Nr. von (einschliesslich).</summary>
    public long? NumberFrom { get; init; }

    /// <summary>Dossier-Nr. bis (einschliesslich).</summary>
    public long? NumberTo { get; init; }

    /// <summary>Teiltext der Bezeichnung (Zeile 1), ohne Rücksicht auf Gross- und Kleinschreibung.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// Freie Suche der Suchzeile: jedes Wort als Teiltext einer Bezeichnung oder des Kundennamens; ein
    /// Wort aus Ziffern – mit oder ohne Punkte, auch nur der Anfang («226.11», «22611») – trifft
    /// zusätzlich die Dossier-Nr. und die Kundennummer.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>Nur Dossiers dieser Kunden (Mehrfachwahl); leer = alle.</summary>
    public IReadOnlyList<Guid>? CustomerIds { get; init; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ConsultantUserId { get; init; }

    /// <summary>Kästchen «Aktiv»: gesetzt = nur aktive, nicht gesetzt = nur inaktive (wie das Original).</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>«nur offene Dossiers anzeigen»: Abschlussdatum leer oder nicht vor heute.</summary>
    public bool OnlyOpen { get; init; } = true;

    /// <summary>Angaben zu Auftrag und Rechnung; nur mit <see cref="IDossierRelatedSearch.IsAvailable"/>.</summary>
    public DossierRelatedCriteria? Related { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DossierSupport.DefaultPageSize;
}

public sealed class SearchDossiersValidator : AbstractValidator<SearchDossiers>
{
    public SearchDossiersValidator()
    {
        RuleFor(query => query.NumberTo)
            .Must((query, to) => query.NumberFrom is null || to is null || query.NumberFrom <= to)
            .WithMessage("«Dossier-Nr. bis» darf nicht kleiner sein als «Dossier-Nr. von».");
        RuleFor(query => query.CustomerIds)
            .Must(ids => ids is null || ids.Count <= 200)
            .WithMessage("Es sind höchstens 200 Kunden je Suche möglich.");
        RuleFor(query => query.Search)
            .MaximumLength(200)
            .WithMessage("Der Suchtext darf höchstens 200 Zeichen lang sein.");
    }
}

public sealed class SearchDossiersHandler(
    IDossierRepository repository,
    IDossierUserReader users,
    IDossierRelatedSearch relatedSearch,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<SearchDossiers, PagedResult<DossierListItemDto>>
{
    public async Task<Result<PagedResult<DossierListItemDto>>> Handle(SearchDossiers query, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var (page, pageSize) = DossierSupport.Paging(query.Page, query.PageSize);
        var today = clock.Today;

        var departmentId = query.DepartmentId;
        if (!DossierSupport.IsAdministrator(currentUser))
        {
            if (!users.IsAvailable)
            {
                return Result.Fail<PagedResult<DossierListItemDto>>(DossierSupport.Unavailable(DossierSupport.UserReaderPort));
            }

            var self = currentUser.Id is { IsEmpty: false } ownId
                ? await DossierSupport.LoadUsersAsync(users, [ownId.Value], cancellationToken)
                : new Dictionary<Guid, DossierUserInfo>();
            departmentId = DossierSupport.OwnDepartment(currentUser, self);
            if (departmentId is null)
            {
                return Result.Fail<PagedResult<DossierListItemDto>>(new ForbiddenError(
                    "Ihrem Benutzer ist in dieser Firma kein Bereich zugeordnet; gesucht wird nur im eigenen Bereich."));
            }
        }

        IReadOnlyCollection<DossierId>? ids = null;
        if (query.Related is { IsEmpty: false } related)
        {
            if (!relatedSearch.IsAvailable)
            {
                return Result.Fail<PagedResult<DossierListItemDto>>(new ValidationError(
                    nameof(SearchDossiers.Related),
                    "Die Suche nach Angaben zu Auftrag und Rechnung steht noch nicht zur Verfügung."));
            }

            var found = await relatedSearch.FindDossierIdsAsync(related, DossierSupport.RelatedSearchLimit, cancellationToken);
            if (found.Count > DossierSupport.RelatedSearchLimit)
            {
                return Result.Fail<PagedResult<DossierListItemDto>>(new ValidationError(
                    nameof(SearchDossiers.Related),
                    $"Die Angaben zu Auftrag und Rechnung treffen auf mehr als {DossierSupport.RelatedSearchLimit} Dossiers zu. Bitte die Suche weiter einschränken."));
            }

            if (found.Count == 0)
            {
                return Result.Ok(PagedResult<DossierListItemDto>.Empty(page, pageSize));
            }

            ids = found.Distinct().Select(DossierId.From).ToList();
        }

        var criteria = new DossierSearchCriteria
        {
            DepartmentId = departmentId,
            BranchId = query.BranchId,
            NumberFrom = query.NumberFrom,
            NumberTo = query.NumberTo,
            Name = query.Name,
            Text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            CustomerIds = query.CustomerIds is { Count: > 0 } customerIds ? customerIds.Distinct().ToList() : null,
            ResponsibleUserId = query.ResponsibleUserId,
            ConsultantUserId = query.ConsultantUserId,
            IsActive = query.IsActive,
            OpenOn = query.OnlyOpen ? today : null,
            Ids = ids,
        };

        var (items, totalCount) = await repository.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);

        return Result.Ok(PagedResult<DossierListItemDto>.Create(
            items.Select(dossier => dossier.ToListItem(today)).ToList(),
            page,
            pageSize,
            totalCount));
    }
}

// ---------------------------------------------------------------------------
// Dossiers für andere Masken (verlangen nur eine Anmeldung; Vertrag 2.3)
// ---------------------------------------------------------------------------

/// <summary>
/// Auswahl für andere Masken (Auftrag, Rechnung, Serienrechnung, Mietkonto, Zieldossier beim
/// Transfer): eine Seite einer Suche, nach Nummer absteigend. Gelöschte Dossiers erscheinen nie.
/// </summary>
/// <param name="Search">
/// Freie Suche: Jedes Wort muss in einer Bezeichnung oder im Kundennamen vorkommen, oder es ist der
/// Anfang der Dossiernummer (mit oder ohne Punkte) oder die Kundennummer.
/// </param>
/// <param name="DepartmentId">Nur Dossiers dieses Bereichs; ohne Angabe alle.</param>
/// <param name="OnlyOpen">Nur offene Dossiers (Abschlussdatum leer oder nicht vor heute).</param>
/// <param name="CustomerId">
/// Nur Dossiers dieses Kunden (Schnellerfassung des WMS, WR-M31: Dossiers des Kunden des Lagerkunden); ohne Angabe
/// alle. Läuft über den Index <c>(tenant_id, customer_id)</c>.
/// </param>
/// <param name="BranchId">
/// Nur Dossiers dieser Sparte und Dossiers ohne Sparte (Schnellerfassung des WMS, WR-M31: ein Dossier ohne Sparte
/// bleibt wählbar); ohne Angabe alle. Grenzt vor der Seite ein, damit Dossiers anderer Sparten keine Plätze belegen.
/// </param>
public sealed record SearchDossierOptions(
    string? Search,
    Guid? DepartmentId,
    bool OnlyOpen,
    int Page,
    int PageSize,
    Guid? CustomerId = null,
    Guid? BranchId = null)
    : IQuery<PagedResult<DossierOptionDto>>;

public sealed class SearchDossierOptionsHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<SearchDossierOptions, PagedResult<DossierOptionDto>>
{
    public async Task<Result<PagedResult<DossierOptionDto>>> Handle(SearchDossierOptions query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var (page, pageSize) = DossierSupport.Paging(query.Page, query.PageSize);
        var today = clock.Today;
        var criteria = new DossierSearchCriteria
        {
            Text = query.Search,
            DepartmentId = query.DepartmentId,
            OpenOn = query.OnlyOpen ? today : null,
            CustomerIds = query.CustomerId is { } customerId ? [customerId] : null,
            BranchId = query.BranchId,
            IncludeWithoutBranch = query.BranchId is not null,
        };

        var (items, totalCount) = await repository.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);

        return Result.Ok(PagedResult<DossierOptionDto>.Create(
            items.Select(dossier => dossier.ToOption(today)).ToList(),
            page,
            pageSize,
            totalCount));
    }
}

/// <summary>Ein Dossier für die Anzeige in anderen Masken, auch ein inaktives oder gelöschtes.</summary>
public sealed record GetDossierOption(Guid Id) : IQuery<DossierOptionDto>;

public sealed class GetDossierOptionHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetDossierOption, DossierOptionDto>
{
    public async Task<Result<DossierOptionDto>> Handle(GetDossierOption query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var dossier = await repository.FindIncludingDeletedAsync(DossierId.From(query.Id), cancellationToken);
        return dossier is null
            ? Result.Fail<DossierOptionDto>(DossierSupport.DossierNotFound(query.Id))
            : Result.Ok(dossier.ToOption(clock.Today));
    }
}
