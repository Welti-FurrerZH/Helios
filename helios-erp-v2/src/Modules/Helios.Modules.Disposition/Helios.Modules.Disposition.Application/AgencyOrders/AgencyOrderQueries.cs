using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

// ---------------------------------------------------------------------------
// Maske «Agentur Bestellung», Abfragen (Entwurf Disposition 5.5 und 8.5)
// ---------------------------------------------------------------------------

/// <summary>
/// Liste links (R-40): je Agentur, deren Ressourcen an diesem Tag auf disponierten Etappen des
/// Bereichs stehen, eine Zeile; dazu jede gespeicherte Bestellung des Tages und Bereichs. Lesen ohne
/// Nebenwirkung (das Original verbrauchte dabei Ids, F-07). Verlangt
/// <c>disposition.agencyorders.view</c>; wer nicht Administrator ist, sieht nur seinen Bereich.
/// </summary>
public sealed record ListAgencyOrders(DateOnly Date, Guid DepartmentId) : IQuery<IReadOnlyList<AgencyOrderRowDto>>;

public sealed class ListAgencyOrdersValidator : AbstractValidator<ListAgencyOrders>
{
    public ListAgencyOrdersValidator()
    {
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
    }
}

public sealed class ListAgencyOrdersHandler(
    AgencyOrderDayLoader loader,
    IAgencyOrderRepository orders,
    IDispositionResourceDirectory directory,
    IDispositionNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyOrders, IReadOnlyList<AgencyOrderRowDto>>
{
    public async Task<Result<IReadOnlyList<AgencyOrderRowDto>>> Handle(ListAgencyOrders query, CancellationToken cancellationToken)
    {
        var access = await AgencyOrderSupport.EnsureAccessAsync(currentUser, names, DispositionPermissions.AgencyOrdersView, query.DepartmentId, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var day = await loader.LoadAsync(query.Date, query.DepartmentId, cancellationToken);
        if (day.IsFailed)
        {
            return Result.Fail<IReadOnlyList<AgencyOrderRowDto>>(day.Errors);
        }

        var saved = await orders.ListByDayAsync(query.Date, query.DepartmentId, cancellationToken);
        var agencies = await directory.ListAgenciesAsync(null, cancellationToken);
        return Result.Ok(AgencyOrderMapping.ToRows(day.Value, saved, agencies));
    }
}

/// <summary>
/// Rechte Seite zur gewählten Agentur: Bemerkungen, Versandvermerk, die bestellten Ressourcen und je
/// Etappe ein Arbeitspapier. Fehlende Arbeitspapiere entstehen nicht beim Lesen (Original: ja, F-07),
/// sie werden nur angezeigt und beim Speichern angelegt.
/// </summary>
public sealed record GetAgencyOrderDetail(Guid AgencyId, DateOnly Date, Guid DepartmentId) : IQuery<AgencyOrderDetailDto>;

public sealed class GetAgencyOrderDetailValidator : AbstractValidator<GetAgencyOrderDetail>
{
    public GetAgencyOrderDetailValidator()
    {
        RuleFor(query => query.AgencyId).NotEmpty();
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
    }
}

public sealed class GetAgencyOrderDetailHandler(
    AgencyOrderDayLoader loader,
    IAgencyOrderRepository orders,
    IDispositionResourceDirectory directory,
    IDispositionNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetAgencyOrderDetail, AgencyOrderDetailDto>
{
    public async Task<Result<AgencyOrderDetailDto>> Handle(GetAgencyOrderDetail query, CancellationToken cancellationToken)
    {
        var access = await AgencyOrderSupport.EnsureAccessAsync(currentUser, names, DispositionPermissions.AgencyOrdersView, query.DepartmentId, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var day = await loader.LoadAsync(query.Date, query.DepartmentId, cancellationToken);
        if (day.IsFailed)
        {
            return Result.Fail<AgencyOrderDetailDto>(day.Errors);
        }

        var lines = day.Value.LinesOf(query.AgencyId);
        var saved = (await orders.ListByDayAsync(query.Date, query.DepartmentId, cancellationToken))
            .FirstOrDefault(order => order.AgencyId == query.AgencyId);
        var agency = (await directory.ListAgenciesAsync(null, cancellationToken)).FirstOrDefault(entry => entry.Id == query.AgencyId);
        if (agency is null && saved is null && lines.Count == 0)
        {
            return Result.Fail<AgencyOrderDetailDto>(AgencyOrderSupport.AgencyNotFound(query.AgencyId));
        }

        var dossierIds = lines.Select(line => line.Entry.DossierId).OfType<Guid>().Distinct().ToList();
        IReadOnlyList<DispoDossier> dossiers = dossierIds.Count == 0 ? [] : await names.GetDossiersAsync(dossierIds, cancellationToken);
        return Result.Ok(AgencyOrderMapping.ToDetail(query.AgencyId, query.Date, query.DepartmentId, lines, saved, agency, dossiers));
    }
}

/// <summary>Bildet die Antworten der Maske aus den gelesenen Teilen (reine Funktionen).</summary>
public static class AgencyOrderMapping
{
    /// <summary>Name einer Agentur, die es nicht (mehr) gibt.</summary>
    public const string UnknownAgencyName = "(unbekannte Agentur)";

    /// <summary>Die Zeilen der Liste, nach Name der Agentur.</summary>
    public static IReadOnlyList<AgencyOrderRowDto> ToRows(
        AgencyOrderDay day,
        IEnumerable<AgencyOrder> saved,
        IEnumerable<DispoAgency> agencies)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(agencies);

        var savedByAgency = new Dictionary<Guid, AgencyOrder>();
        foreach (var order in saved)
        {
            savedByAgency.TryAdd(order.AgencyId, order);
        }

        var agencyById = new Dictionary<Guid, DispoAgency>();
        foreach (var agency in agencies)
        {
            agencyById.TryAdd(agency.Id, agency);
        }

        return day.AgencyIds
            .Union(savedByAgency.Keys)
            .Select(agencyId =>
            {
                var lines = day.LinesOf(agencyId);
                savedByAgency.TryGetValue(agencyId, out var order);
                agencyById.TryGetValue(agencyId, out var agency);
                return new AgencyOrderRowDto(
                    order?.Id.Value,
                    agencyId,
                    AgencyName(agency, lines),
                    agency?.SendTime,
                    order?.Status ?? AgencyOrderRules.Ready,
                    SendNote(order),
                    agency?.CanReceiveOrders ?? false,
                    order?.Version,
                    lines.Count);
            })
            .OrderBy(row => row.AgencyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.AgencyId)
            .ToList();
    }

    /// <summary>Die rechte Seite zur gewählten Agentur.</summary>
    public static AgencyOrderDetailDto ToDetail(
        Guid agencyId,
        DateOnly date,
        Guid departmentId,
        IReadOnlyList<AgencyOrderLine> lines,
        AgencyOrder? saved,
        DispoAgency? agency,
        IEnumerable<DispoDossier> dossiers)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(dossiers);

        var dossierNumbers = new Dictionary<Guid, long?>();
        foreach (var dossier in dossiers)
        {
            dossierNumbers.TryAdd(dossier.Id, dossier.Number);
        }

        var resources = lines
            .Select(line => new AgencyOrderResourceDto(
                line.Resource.Number,
                line.Resource.Name,
                line.Entry.Assignment.DepotTimeFrom,
                AgencyOrderFormat.Duration(line.Entry.Assignment.DepotTimeFrom, line.Entry.Assignment.DepotTimeTo),
                line.Entry.DossierId is { } dossierId && dossierNumbers.TryGetValue(dossierId, out var number)
                    ? AgencyOrderFormat.DossierNumber(number)
                    : string.Empty,
                AgencyOrderFormat.TaskLabel(line.Entry.OrderNumber, line.Entry.TaskNumber),
                line.Entry.Assignment.SmsRemarks,
                line.Entry.Assignment.ResourceKind,
                line.Entry.Assignment.Id,
                line.Entry.OrderId,
                line.Entry.TaskId))
            .ToList();

        return new AgencyOrderDetailDto(
            saved?.Id.Value,
            agencyId,
            AgencyName(agency, lines),
            date,
            departmentId,
            saved?.Status ?? AgencyOrderRules.Ready,
            SendNote(saved),
            agency?.CanReceiveOrders ?? false,
            saved?.Version,
            saved?.Remarks ?? string.Empty,
            resources,
            ToPapers(lines, saved));
    }

    /// <summary>
    /// Je Etappe der bestellten Ressourcen ein Arbeitspapier; «mitsenden» aus der gespeicherten
    /// Bestellung, sonst nicht gesetzt (Original: Vorgabe 0). Gespeicherte Papiere von Etappen, auf
    /// denen keine Ressource der Agentur mehr steht, erscheinen nicht mehr.
    /// </summary>
    public static IReadOnlyList<AgencyOrderPaperDto> ToPapers(IReadOnlyList<AgencyOrderLine> lines, AgencyOrder? saved)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var included = saved is null
            ? []
            : saved.Papers.Where(paper => paper.IsIncluded).Select(paper => paper.TaskId).ToHashSet();
        return AgencyOrderDay.TasksOf(lines)
            .Select(task => new AgencyOrderPaperDto(task.TaskId, task.OrderId, task.Label, included.Contains(task.TaskId)))
            .ToList();
    }

    /// <summary>Versandvermerk der Anzeige: der gespeicherte, sonst «noch nicht gesendet» (R-40).</summary>
    public static string SendNote(AgencyOrder? order) =>
        order is null || order.SendNote.Length == 0 ? AgencyOrderRules.NotSentNote : order.SendNote;

    private static string AgencyName(DispoAgency? agency, IReadOnlyList<AgencyOrderLine> lines)
    {
        if (agency is { Name.Length: > 0 })
        {
            return agency.Name;
        }

        var fromResource = lines.Select(line => line.Resource.AgencyName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
        return fromResource ?? UnknownAgencyName;
    }
}
