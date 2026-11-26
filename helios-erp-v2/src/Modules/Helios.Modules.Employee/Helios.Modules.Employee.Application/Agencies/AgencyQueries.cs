using FluentResults;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Agencies;

/// <summary>
/// Die Agenturen des Mandanten, auch die nicht aktiven, sortiert nach Name
/// (Altsystem: <c>usp_EMPL_GetTempResourceGroup</c>).
/// </summary>
/// <param name="DepartmentId">
/// Nur Agenturen dieses Bereichs. Das Altsystem zeigte immer nur die des Bereichs des Benutzers;
/// ohne Angabe kommen hier die Agenturen aller Bereiche, auch solche ohne Bereich.
/// </param>
public sealed record ListAgencies(Guid? DepartmentId = null) : IQuery<IReadOnlyList<AgencyDto>>;

public sealed class ListAgenciesHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencies, IReadOnlyList<AgencyDto>>
{
    public async Task<Result<IReadOnlyList<AgencyDto>>> Handle(ListAgencies query, CancellationToken cancellationToken)
    {
        var permission = AgencySupport.EnsurePermission(currentUser, AgencyPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var agencies = await repository.ListAsync(cancellationToken);

        IReadOnlyList<AgencyDto> result = agencies
            .Where(agency => query.DepartmentId is null || agency.DepartmentId == query.DepartmentId)
            .InDisplayOrder()
            .Select(agency => agency.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Agentur.</summary>
public sealed record GetAgency(Guid Id) : IQuery<AgencyDto>;

public sealed class GetAgencyHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetAgency, AgencyDto>
{
    public async Task<Result<AgencyDto>> Handle(GetAgency query, CancellationToken cancellationToken)
    {
        var permission = AgencySupport.EnsurePermission(currentUser, AgencyPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var agency = await repository.GetByIdAsync(AgencyId.From(query.Id), cancellationToken);
        return agency is null
            ? Result.Fail<AgencyDto>(AgencySupport.AgencyNotFound(query.Id))
            : Result.Ok(agency.ToDto());
    }
}

// Lesezugriff für andere Masken (Agenturmitarbeiter, Agenturfahrzeug, Agentur Bestellung,
// Einsatzplanung):
//
//   var options = await sender.Send(new ListAgencyOptions(departmentId), cancellationToken);
//   var contact = await sender.Send(new GetAgencyContact(agencyId), cancellationToken);
//
// Im Altsystem laden die Masken «Agenturmitarbeiter» und «Agenturfahrzeug» die Agenturen über
// usp_EMPL_GetTempResourceGroup, ohne eigenes Recht auf die Maske «Agentur Kontakt». Die Abfragen
// hier verlangen deshalb nur eine Anmeldung.

/// <summary>Auswahlliste der Agenturen für andere Masken, sortiert nach Name.</summary>
/// <param name="DepartmentId">
/// Nur Agenturen dieses Bereichs (Altsystem: immer der Bereich des Benutzers bzw. der in
/// «Agentur Bestellung» gewählte). Ohne Angabe die aller Bereiche.
/// </param>
/// <param name="IncludeInactive">
/// Auch nicht aktive Agenturen liefern, um eine bestehende Zuordnung zu beschriften. Für neue
/// Zuordnungen werden nur aktive angeboten.
/// </param>
public sealed record ListAgencyOptions(Guid? DepartmentId = null, bool IncludeInactive = false)
    : IQuery<IReadOnlyList<AgencyOptionDto>>;

public sealed class ListAgencyOptionsHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyOptions, IReadOnlyList<AgencyOptionDto>>
{
    public async Task<Result<IReadOnlyList<AgencyOptionDto>>> Handle(ListAgencyOptions query, CancellationToken cancellationToken)
    {
        var signedIn = AgencySupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var agencies = await repository.ListAsync(cancellationToken);

        IReadOnlyList<AgencyOptionDto> result = agencies
            .Where(agency => query.IncludeInactive || agency.IsActive)
            .Where(agency => query.DepartmentId is null || agency.DepartmentId == query.DepartmentId)
            .InDisplayOrder()
            .Select(agency => agency.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Kontakt einer Agentur für das Bestellpapier und die Bestell-Mail der Maske «Agentur Bestellung»:
/// Anschrift, Telefon, Telefax, Empfänger, Mail-Text und Versandzeit. Liefert auch nicht aktive
/// Agenturen, aber keine gelöschten (wie <c>usp_ORDE_LL_InitTempResourceGroupPerDay</c>).
/// </summary>
public sealed record GetAgencyContact(Guid Id) : IQuery<AgencyContactDto>;

public sealed class GetAgencyContactHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetAgencyContact, AgencyContactDto>
{
    public async Task<Result<AgencyContactDto>> Handle(GetAgencyContact query, CancellationToken cancellationToken)
    {
        var signedIn = AgencySupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var agency = await repository.GetByIdAsync(AgencyId.From(query.Id), cancellationToken);
        return agency is null
            ? Result.Fail<AgencyContactDto>(AgencySupport.AgencyNotFound(query.Id))
            : Result.Ok(agency.ToContact());
    }
}
