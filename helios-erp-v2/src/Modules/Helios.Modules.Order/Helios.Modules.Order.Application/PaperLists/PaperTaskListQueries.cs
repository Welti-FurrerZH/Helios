using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Liste der Maske «Materialschein drucken» (Entwurf Materialschein L-07, L-08, L-11, L-13): die
/// Etappen des Tages (Pflicht, berichtigt F-Ms-10) mit mindestens einer Materialposition im Status ab
/// 15, mit «Kopie» ab 22. Kein Filter auf Status der Etappe, Dossier oder «In Disposition anzeigen».
/// </summary>
/// <param name="Date">«Datum (Von)», Pflicht.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe; leer = alle.</param>
/// <param name="Copy">Kästchen «Kopie».</param>
public sealed record ListDeliveryNoteTasks(DateOnly Date, Guid? SchedulingDepartmentId, bool Copy) : IQuery<PaperTaskListDto>;

/// <summary>
/// Liste der Maske «Auftragsscheine drucken» (L-09 bis L-13): die Etappen des Tages mit «In
/// Disposition anzeigen» und aktivem Dossier, Status und Zuteilung nach
/// <see cref="OrderSlipSelection.StatusRange"/>. Für Nicht-Administratoren gilt der eigene Bereich
/// (L-12), auch wenn die Abfrage einen anderen nennt.
/// </summary>
/// <param name="Date">«Datum (Von)», Pflicht.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe; leer = alle.</param>
/// <param name="Copy">Kästchen «Kopie».</param>
/// <param name="NotScheduled">Kästchen «nicht disponierte Auftragsscheine».</param>
public sealed record ListOrderSlipTasks(DateOnly Date, Guid? SchedulingDepartmentId, bool Copy, bool NotScheduled) : IQuery<PaperTaskListDto>;

/// <summary>Eine Zeile der beiden Druckmasken.</summary>
/// <param name="TaskId">Id der Etappe.</param>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe («Arbeitsschrittnr.»).</param>
/// <param name="DossierNumber">Dossiernummer; leer ohne Dossier oder ohne angeschlossenes Dossier.</param>
/// <param name="DateFrom">«Datum (Von)».</param>
/// <param name="DepotTimeFrom">«Zeit (Start)».</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="CustomerAddressId">Auftragsadresse des Kunden.</param>
/// <param name="Status">Status der Etappe.</param>
/// <param name="IsPrinted">
/// «Materialschein drucken»: mindestens eine Materialposition ab 22 (L-08); «Auftragsscheine
/// drucken»: Status der Etappe ab 26.
/// </param>
public sealed record PaperTaskRowDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    long? DossierNumber,
    DateOnly DateFrom,
    TimeOnly? DepotTimeFrom,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    int Status,
    bool IsPrinted);

/// <summary>Eine Tagesliste.</summary>
/// <param name="Rows">Höchstens 500 Zeilen (L-13).</param>
/// <param name="IsTruncated">Es gab mehr als 500 Treffer.</param>
/// <param name="Warnings">Hinweise, z. B. zum Abschneiden oder zu einem nicht angeschlossenen Modul.</param>
public sealed record PaperTaskListDto(IReadOnlyList<PaperTaskRowDto> Rows, bool IsTruncated, IReadOnlyList<string> Warnings);

public sealed class ListDeliveryNoteTasksValidator : AbstractValidator<ListDeliveryNoteTasks>
{
    public ListDeliveryNoteTasksValidator()
    {
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage(PaperListSupport.DateRequired);
    }
}

public sealed class ListOrderSlipTasksValidator : AbstractValidator<ListOrderSlipTasks>
{
    public ListOrderSlipTasksValidator()
    {
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage(PaperListSupport.DateRequired);
    }
}

public sealed class ListDeliveryNoteTasksHandler(
    IOrderPaperListReader reader,
    IDossierDirectory dossiers,
    ICurrentUser currentUser)
    : IQueryHandler<ListDeliveryNoteTasks, PaperTaskListDto>
{
    public async Task<Result<PaperTaskListDto>> Handle(ListDeliveryNoteTasks query, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(currentUser, PaperListPermissions.DeliveryNotesView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var criteria = new DeliveryNoteTaskCriteria(query.Date, PaperListSupport.Id(query.SchedulingDepartmentId), query.Copy);
        var found = await reader.ListDeliveryNoteTasksAsync(criteria, PaperListLimits.MaxDayRows + 1, cancellationToken).ConfigureAwait(false);

        var warnings = new List<string>();
        var records = PaperTaskLists.Cut(found, warnings, out var isTruncated);
        var numbers = await PaperTaskLists.LoadDossiersAsync(dossiers, records, cancellationToken).ConfigureAwait(false);
        if (numbers is null && records.Any(record => record.DossierId is not null))
        {
            warnings.Add(PaperListSupport.DossierNumbersMissing);
        }

        var rows = records
            .Select(record => PaperTaskLists.Row(record, numbers, record.HasPrintedMaterial))
            .ToList();
        return Result.Ok(new PaperTaskListDto(rows, isTruncated, warnings));
    }
}

public sealed class ListOrderSlipTasksHandler(
    IOrderPaperListReader reader,
    IDossierDirectory dossiers,
    IPaperListUsers users,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderSlipTasks, PaperTaskListDto>
{
    public async Task<Result<PaperTaskListDto>> Handle(ListOrderSlipTasks query, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(currentUser, PaperListPermissions.OrderSlipsView);
        if (permission.IsFailed)
        {
            return permission;
        }

        // L-12: Für Nicht-Administratoren gilt immer der eigene Bereich.
        var departmentId = await PaperListSupport.FixedDepartmentAsync(users, currentUser, cancellationToken).ConfigureAwait(false)
            ?? PaperListSupport.Id(query.SchedulingDepartmentId);
        var (statusFrom, statusTo, requiresAssignment) = OrderSlipSelection.StatusRange(query.Copy, query.NotScheduled);
        var criteria = new OrderSlipTaskCriteria(query.Date, departmentId, statusFrom, statusTo, requiresAssignment);
        var found = await reader.ListOrderSlipTasksAsync(criteria, PaperListLimits.MaxDayRows + 1, cancellationToken).ConfigureAwait(false);

        var warnings = new List<string>();
        var records = PaperTaskLists.Cut(found, warnings, out var isTruncated);
        var numbers = await PaperTaskLists.LoadDossiersAsync(dossiers, records, cancellationToken).ConfigureAwait(false);
        if (numbers is null)
        {
            // L-13: Ohne P-2 entfällt der Filter «Dossier aktiv».
            warnings.Add(PaperListSupport.DossierFilterDropped);
        }
        else
        {
            // L-09: nur Aufträge mit aktivem Dossier; Aufträge ohne Dossier erscheinen nicht.
            IReadOnlyDictionary<Guid, DossierReference> known = numbers;
            records = records
                .Where(record => record.DossierId is { } dossierId && known.TryGetValue(dossierId, out var dossier) && dossier.IsActive && !dossier.IsDeleted)
                .ToList();
        }

        var rows = records
            .Select(record => PaperTaskLists.Row(record, numbers, record.TaskStatus >= OrderStatusRules.PaperPrinted))
            .ToList();
        return Result.Ok(new PaperTaskListDto(rows, isTruncated, warnings));
    }
}

/// <summary>Gemeinsames der beiden Tageslisten.</summary>
internal static class PaperTaskLists
{
    /// <summary>L-13: schneidet nach 500 Zeilen ab und meldet es.</summary>
    public static IReadOnlyList<PaperTaskRecord> Cut(IReadOnlyList<PaperTaskRecord> found, List<string> warnings, out bool isTruncated)
    {
        isTruncated = found.Count > PaperListLimits.MaxDayRows;
        if (!isTruncated)
        {
            return found;
        }

        warnings.Add(PaperListSupport.Truncated);
        return found.Take(PaperListLimits.MaxDayRows).ToList();
    }

    /// <summary>
    /// Die Dossiers der Zeilen in einem Aufruf (K-2; der Adapter teilt über 200 Ids auf, K-6);
    /// <c>null</c>, wenn P-2 nicht angeschlossen ist.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, DossierReference>?> LoadDossiersAsync(
        IDossierDirectory dossiers,
        IReadOnlyList<PaperTaskRecord> records,
        CancellationToken cancellationToken)
    {
        if (!dossiers.IsAvailable)
        {
            return null;
        }

        var ids = records.Where(record => record.DossierId is not null).Select(record => record.DossierId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, DossierReference>();
        }

        var references = await dossiers.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
        return references.GroupBy(reference => reference.Id).ToDictionary(group => group.Key, group => group.First());
    }

    public static PaperTaskRowDto Row(PaperTaskRecord record, IReadOnlyDictionary<Guid, DossierReference>? dossiers, bool isPrinted) =>
        new(
            record.TaskId,
            record.OrderId,
            record.OrderNumber,
            record.TaskNumber,
            record.DossierId is { } dossierId && dossiers is not null && dossiers.TryGetValue(dossierId, out var dossier) ? dossier.Number : null,
            record.DateFrom,
            record.DepotTimeFrom,
            record.CustomerId,
            record.CustomerAddressId,
            record.TaskStatus,
            isPrinted);
}
